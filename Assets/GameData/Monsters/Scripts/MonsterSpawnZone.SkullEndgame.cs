using System;
using GameData.Player.Script;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        [SerializeField] private SkullBossData skullBoss;
        private float skullRunSeconds, skullClearSeconds;
        private bool skullDefeated, skullVictoryPending;
        private EnemyHandle skullHandle;
        private SkullFightState skullFight;
        private Mesh skullWarningMesh, skullMeteorMesh;
        internal bool SkullCutoffReached => skullBoss && skullBoss.species && skullRunSeconds >= skullBoss.triggerSeconds;

        [Serializable] private sealed class SkullFightState
        {
            public Vector3 position, meteorTarget;
            public double health;
            public float elapsed, biteCharge, healTimer, meteorTimer, meteorRemaining;
            public int bites;
        }

        private void TickSkullEndgame(float dt)
        {
            if (dt <= 0f || skullDefeated || !PrepareNativeHorde()) return;
            var world = nativeHorde.Enemies;
            if (!nativeHorde.TryPosition(skullHandle, out var point))
            {
                if (skullFight != null)
                {
                    skullHandle = SpawnSkull(skullFight.position);
                    world.RestoreSkullHealth(skullHandle, skullFight.health);
                    return;
                }
                if (LivingCountOnField() > 0) { skullClearSeconds = 0f; return; }
                skullClearSeconds += dt;
                if (skullClearSeconds >= skullBoss.clearDelay && TryGetSkullSpawnCenter(out point))
                    BeginSkullFight(point);
                return;
            }

            var fight = skullFight;
            fight.elapsed += dt;
            float controlResistance = Mathf.Clamp01(fight.elapsed / Mathf.Max(1f, skullBoss.controlRampSeconds));
            float playerSpeed = playerStats ? playerStats.RunSpeed : 6f;
            if (playerStats) playerSpeed /= Mathf.Max(.01f, playerStats.SkullSpeedMultiplier);
            float speed = Mathf.Min(skullBoss.initialSpeed + Mathf.Floor(fight.elapsed) * skullBoss.speedPerSecond,
                Mathf.Max(skullBoss.initialSpeed, playerSpeed * skullBoss.chaseSpeedOverPlayer));
            world.SetSkullProgress(skullHandle, speed, controlResistance);

            fight.healTimer -= dt;
            if (fight.healTimer <= 0f)
            {
                fight.healTimer += Mathf.Max(.1f, skullBoss.healInterval);
                world.HealSkull(skullHandle, skullBoss.health * CoopRoom.HostileHealthScale * skullBoss.healMaxHealthPercent * .01f);
            }

            var robot = OrbitalRobotSummon.Active;
            bool targetsRobot = robot && robot.DrawsAggro(point);
            Vector3 offset = (targetsRobot ? robot.Position : player.transform.position) - point;
            float biteRange = skullBoss.attackRange + (targetsRobot ? robot.HurtRadius : 0f);
            bool canBite = world.CanSkullAttack(skullHandle) &&
                offset.x * offset.x + offset.z * offset.z <= biteRange * biteRange && Mathf.Abs(offset.y) <= 2f;
            if (TickSkullBiteCharge(ref fight.biteCharge, dt, skullBoss.attackSpeed, canBite))
            {
                float biteDamage = world.SkullBiteDamage(skullHandle, skullBoss.physicalDamage);
                float dealt = targetsRobot ? robot.ReceiveEnemyHit(biteDamage, CombatDamageType.Physical) :
                    ApplySkullPlayerBite(player, biteDamage);
                world.HealSkull(skullHandle, dealt * skullBoss.lifeStealPercent * .01f);
                if (!targetsRobot && dealt > 0f && ++fight.bites >= Mathf.Max(1, skullBoss.bitesPerWeaken))
                {
                    fight.bites = 0;
                    playerStats?.ApplySkullWeakness(skullBoss);
                }
            }

            // A reactive hit can kill Skull during the bite's damage callback.
            if (skullDefeated || !player || player.Health <= 0f) return;
            if (fight.meteorRemaining > 0f)
            {
                fight.meteorRemaining = Mathf.Max(0f, fight.meteorRemaining - dt);
                if (fight.meteorRemaining == 0f) ImpactSkullMeteor();
            }
            fight.meteorTimer -= dt;
            if (fight.meteorTimer <= 0f && fight.meteorRemaining <= 0f && world.CanSkullAttack(skullHandle))
            {
                fight.meteorTimer = Mathf.Max(.1f, skullBoss.meteorInterval);
                fight.meteorRemaining = Mathf.Max(.1f, skullBoss.meteorTravel);
                fight.meteorTarget = player.transform.position;
                if (TryFindGround(fight.meteorTarget, out var ground)) fight.meteorTarget = ground.point;
            }
        }

        private EnemyHandle SpawnSkull(Vector3 point) =>
            nativeHorde.Spawn(point, skullBoss.species, 1f, 1, 1f, 0f, variant: StageEnemyVariant.PortalBoss);

        internal static bool DebugSpawnFinalBoss(PlayerStats target)
        {
            foreach (var zone in activeZones)
            {
                if (zone && zone.playerStats == target && zone.skullBoss && zone.skullBoss.species)
                    return zone.StartDebugSkullFight();
            }
            return false;
        }

        private bool StartDebugSkullFight()
        {
            if (!started || restoringWorld || RunCheckpoint.IsRestoring || !player || player.Health <= 0f ||
                skullDefeated || skullFight != null || !TryGetSkullSpawnCenter(out var point) || !PrepareNativeHorde())
                return false;

            skullRunSeconds = Mathf.Max(skullRunSeconds, skullBoss.triggerSeconds);
            skullClearSeconds = skullBoss.clearDelay;
            pendingStageSpawns = surgeRemaining = 0;
            ClearHordeTrial(dispose: false);
            ResetGodEncounter();
            ResetForestShrines();
            ReturnLegacyEnemies();
            return BeginSkullFight(point);
        }

        private bool BeginSkullFight(Vector3 point)
        {
            skullHandle = SpawnSkull(point);
            if (skullHandle.generation == 0) return false;
            skullDefeated = false;
            skullFight = new SkullFightState
            {
                position = point, health = skullBoss.health * CoopRoom.HostileHealthScale,
                healTimer = skullBoss.healInterval, meteorTimer = skullBoss.meteorInterval
            };
            GameSaveHost.RequestCheckpoint();
            return true;
        }

        private bool TryGetSkullSpawnCenter(out Vector3 point)
        {
            var terrain = FindAnyObjectByType<TerrainGenerator>();
            bool ready = terrain && terrain.HasLayout;
            point = ready ? terrain.Center : default;
            return ready;
        }

        private float ApplySkullPlayerBite(CharacterHealth victim, float physical) =>
            victim.DealDamageWithTrueBonus(physical, CombatDamageType.Physical, gameObject,
                victim.MaxHealth * skullBoss.biteTrueMaxHealthPercent * .01f);

        private static bool TickSkullBiteCharge(ref float charge, float dt, float speed, bool canBite)
        {
            charge += dt * speed;
            if (canBite && charge >= 1f - .00001f)
            {
                charge = Mathf.Clamp01(charge - 1f);
                return true;
            }

            // Skull may wind up out of range, but never banks a burst.
            charge = Mathf.Min(1f, charge);
            return false;
        }

        private void ImpactSkullMeteor()
        {
            Vector3 offset = player.transform.position - skullFight.meteorTarget;
            if (Mathf.Abs(offset.y) > 2f ||
                offset.x * offset.x + offset.z * offset.z > skullBoss.meteorRadius * skullBoss.meteorRadius) return;
            float dealt = player.DealDamage(skullBoss.physicalDamage * skullBoss.meteorPhysicalPercent * .01f, CombatDamageType.Physical, gameObject);
            if (skullDefeated) return;
            dealt += player.DealDamage(skullBoss.magicDamage * skullBoss.meteorMagicPercent * .01f, CombatDamageType.Magic, gameObject);
            nativeHorde.Enemies.HealSkull(skullHandle, dealt * skullBoss.lifeStealPercent * .01f);
        }

        private void OnSkullDefeated(GameObject killer, Vector3 point, MonsterRewardData data)
        {
            if (skullDefeated) return;
            skullDefeated = true;
            skullFight = null;
            skullHandle = default;
            NotifyDefeated(point);
            MonsterKillCredit.Notify(killer, data, true, MonsterLootSettings.RewardsFor(data).experience);
            if (playerStats) playerStats.RecordBossKill();
            GameSaveHost.RequestCheckpoint();
            if (Application.isPlaying && player)
            {
                // Native damage and retaliation can be nested. Present on the next stage tick,
                // after combat has unwound, rather than disabling the attack that caused the kill.
                skullVictoryPending = true;
                player.SetDamageEnabled(false);
            }
        }

        private SkullFightState CaptureSkullFight()
        {
            if (skullFight == null) return null;
            if (nativeHorde && nativeHorde.TryPosition(skullHandle, out var point))
            {
                skullFight.position = point;
                skullFight.health = nativeHorde.Enemies.SkullHealth(skullHandle);
            }
            return new SkullFightState
            {
                position = skullFight.position, health = skullFight.health, elapsed = skullFight.elapsed,
                biteCharge = skullFight.biteCharge, healTimer = skullFight.healTimer, bites = skullFight.bites,
                meteorTimer = skullFight.meteorTimer, meteorRemaining = skullFight.meteorRemaining, meteorTarget = skullFight.meteorTarget
            };
        }

        private bool IsSkullRecord(SavedMonster record) =>
            skullBoss.species && record.prefab == skullBoss.species.prefabName;

        private void ResetSkullEndgame()
        {
            SkullVictoryPresentation.Dismiss(player);
            skullRunSeconds = skullClearSeconds = 0f;
            skullDefeated = skullVictoryPending = false;
            skullHandle = default;
            skullFight = null;
            playerStats?.ResetSkullWeakness();
        }

        private void PrepareSkullVisuals()
        {
            if (!skullBoss || skullWarningMesh) return;
            const int segments = 48;
            var vertices = new Vector3[segments * 2];
            var indices = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                int a = i * 2, b = ((i + 1) % segments) * 2;
                vertices[a] = direction * .94f;
                vertices[a + 1] = direction;
                int t = i * 6;
                indices[t] = a; indices[t+1] = b; indices[t+2] = a+1;
                indices[t+3] = a+1; indices[t+4] = b; indices[t+5] = b+1;
            }
            skullWarningMesh = new Mesh { name = "Skull meteor warning", vertices = vertices, triangles = indices };
            skullWarningMesh.RecalculateBounds();
            skullMeteorMesh = new Mesh
            {
                name = "Skull meteor",
                vertices = new[] { Vector3.up * 1.5f, Vector3.down, Vector3.left, Vector3.forward, Vector3.right, Vector3.back },
                triangles = new[] { 0,2,3, 0,3,4, 0,4,5, 0,5,2, 1,3,2, 1,4,3, 1,5,4, 1,2,5 }
            };
            skullMeteorMesh.RecalculateBounds();
        }

        private void DrawSkullMeteor()
        {
            if (!skullWarningMesh || !stageCamera) return;
            float t = 1f - Mathf.Clamp01(skullFight.meteorRemaining / Mathf.Max(.1f, skullBoss.meteorTravel));
            var target = skullFight.meteorTarget;
            Draw(skullWarningMesh, skullBoss.warningMaterial, target + Vector3.up * .11f, Quaternion.identity, skullBoss.meteorRadius);
            Draw(skullMeteorMesh, skullBoss.meteorMaterial, target + Vector3.up * (1f + 22f * (1f - t * t)),
                Quaternion.Euler(t * 380f, t * 450f, t * 140f), .85f);
        }

        private void Draw(Mesh mesh, Material material, Vector3 position, Quaternion rotation, float scale)
        {
            if (!material) return;
            var parameters = new RenderParams(material) { camera = stageCamera, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, worldBounds = new Bounds(position, Vector3.one * (scale * 3f)) };
            Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.TRS(position, rotation, Vector3.one * scale));
        }

        private void ReleaseSkullVisuals()
        {
            if (skullWarningMesh) Destroy(skullWarningMesh);
            if (skullMeteorMesh) Destroy(skullMeteorMesh);
        }
    }
}
