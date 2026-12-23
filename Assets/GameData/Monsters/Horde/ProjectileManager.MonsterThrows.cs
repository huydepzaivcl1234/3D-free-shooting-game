using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class ProjectileManager
    {
        private const int ThrowCapacity = 1024;
        private NativeList<ThrownShot> throws;
        private NativeArray<HordeGpuInstance> throwGpu;
        private HordeIndirectBatch throwRenderer, throwWarnings;
        private readonly RaycastHit[] boltObstacles = new RaycastHit[32];

        private struct ThrownShot
        {
            public float3 origin, lastPoint, direction;
            public EnemyHandle target;
            public MonsterThrowLanding landing;
            public float age, duration, arc, radius, damage, speed, remainingDistance;
            public int species, level, potion, visual;
            public bool playerTarget;
        }

        private void InitializeThrows()
        {
            throws = new NativeList<ThrownShot>(ThrowCapacity, Allocator.Persistent);
            throwGpu = new NativeArray<HordeGpuInstance>(ThrowCapacity, Allocator.Persistent);
            throwRenderer = new HordeIndirectBatch(HordeEffectMesh.Octahedron("Horde throw"), ThrowCapacity, null,
                new Color(.84f, .64f, .33f), ownMesh: true);
            throwWarnings = HordeDataWorld.CreateContactWarningBatch(ThrowCapacity, "Horde Throw Warning");
        }

        public bool SpawnThrow(HordeDataWorld world, int attacker, EnemyHandle target, bool playerTarget,
            MonsterRewardData data, int level, CharacterHealth player)
        {
            if (throws.Length == ThrowCapacity) return false;
            var point = world.HitCenter(attacker);
            var shot = new ThrownShot
            {
                origin = point, lastPoint = point, target = target, playerTarget = playerTarget,
                damage = world.AttackDamage(attacker), level = level, species = world.speciesIds[attacker], potion = -1
            };
            if (data is PotionMonsterData potion)
            {
                shot.duration = potion.flightSeconds;
                shot.arc = potion.arcHeight;
                shot.radius = potion.potionSize * .5f;
                if (world.affiliations[attacker] == 0)
                {
                    shot.potion = UnityEngine.Random.Range(0, 3);
                    if (shot.potion == 0)
                    {
                        int ally = world.FindHealTarget(attacker, potion.healingRange);
                        shot.target = world.handles[ally];
                        shot.playerTarget = false;
                    }
                }
                shot.visual = visuals.Register(shot.potion == 0 ? potion.greenPotion : shot.potion == 1 ? potion.redPotion : potion.yellowPotion);
            }
            else if (data is BreadMonsterData bread)
            {
                shot.duration = bread.flightSeconds;
                shot.arc = bread.arcHeight;
                shot.radius = bread.combat.projectileRadius;
                shot.visual = visuals.Register(bread.sliceProjectile ? bread.sliceProjectile.gameObject : null);
            }
            else if (data.combat.projectile)
            {
                var combat = data.combat;
                shot.origin = shot.lastPoint = world.ProjectileOrigin(attacker);
                float3 aim = playerTarget ? HomingMonsterProjectile.AimPoint(player.transform) : world.HitCenter(world.Resolve(target));
                shot.direction = math.normalizesafe(aim - shot.origin, new float3(0, 0, 1));
                shot.speed = math.max(.1f, combat.projectileSpeed);
                shot.duration = combat.projectileLifetime;
                shot.radius = combat.projectileRadius;
                shot.remainingDistance = data is MushranonData cannon ? cannon.projectileTravelDistance : shot.speed * shot.duration;
                shot.visual = visuals.Register(combat.projectile.gameObject);
                if (Physics.Linecast(shot.origin, aim, LayerMask.GetMask("Ground", "Wall"), QueryTriggerInteraction.Ignore))
                    return false;
            }
            else return false;

            if (shot.playerTarget && (data is PotionMonsterData or BreadMonsterData) &&
                (throwWarnings == null || !MonsterThrowLanding.TryLock(player, out shot.landing))) return false;

            if (shot.playerTarget && world.IsElite(attacker))
            {
                shot.duration *= 1.35f;
                shot.speed /= 1.35f;
            }
            if (shot.visual == 0) throwGpu[throws.Length] = BoltPose(shot.origin, shot.direction, shot.radius, 0);
            throws.AddNoResize(shot);
            return true;
        }

        public void StepThrows(float dt, HordeDataWorld world, CharacterHealth player)
        {
            for (int i = 0; i < throws.Length;)
            {
                var shot = throws[i];
                int target = shot.playerTarget ? -1 : world.Resolve(shot.target);
                if (shot.speed > 0f)
                {
                    if (StepMonsterBolt(ref shot, dt, world, player, target))
                        RemoveThrow(i);
                    else
                    {
                        if (shot.visual == 0) throwGpu[i] = BoltPose(shot.lastPoint, shot.direction, shot.radius, 0);
                        throws[i++] = shot;
                    }
                    continue;
                }
                if (shot.playerTarget ? !player || !player.IsTargetable : target < 0)
                {
                    RemoveThrow(i);
                    continue;
                }

                float3 end = shot.landing.IsSet ? (float3)shot.landing.End : world.HitCenter(target);
                shot.age += dt;
                float fraction = math.saturate(shot.age / math.max(.1f, shot.duration));
                float3 point = math.lerp(shot.origin, end, fraction) + new float3(0f, 4f * shot.arc * fraction * (1f - fraction), 0f);
                if (shot.landing.IsSet && MonsterThrowLanding.Blocked(shot.lastPoint, point))
                {
                    RemoveThrow(i);
                    continue;
                }
                if (fraction >= 1f)
                {
                    if (!shot.landing.IsSet || shot.landing.Contains(player))
                        ResolveThrow(shot, world, player, target);
                    RemoveThrow(i);
                    continue;
                }
                shot.direction = math.normalizesafe(point - shot.lastPoint, math.up());
                if (shot.visual == 0) throwGpu[i] = BoltPose(point, shot.direction, shot.radius, 0);
                shot.lastPoint = point;
                throws[i++] = shot;
            }
        }

        private void DrawThrowWarnings(Camera camera, Bounds bounds)
        {
            if (throwWarnings == null || !camera) return;
            int count = 0;
            for (int i = 0; i < throws.Length; i++)
            {
                var shot = throws[i];
                if (!shot.landing.IsSet) continue;
                float radius = MonsterThrowLanding.Radius;
                var rotation = Quaternion.FromToRotation(Vector3.up, shot.landing.Normal);
                fallbackGpu[count++] = new HordeGpuInstance
                {
                    matrix = float4x4.TRS(shot.landing.Center + shot.landing.Normal * .045f, rotation,
                        new float3(radius, 1f, radius)),
                    pose = new float4(math.saturate(shot.age / math.max(.1f, shot.duration)), 1f, 0f, 0f)
                };
            }
            throwWarnings.Draw(fallbackGpu, count, camera, bounds);
        }

        private void RemoveThrow(int index)
        {
            throwGpu[index] = throwGpu[throws.Length - 1];
            throws.RemoveAtSwapBack(index);
        }

        private bool StepMonsterBolt(ref ThrownShot shot, float dt, HordeDataWorld world, CharacterHealth player, int target)
        {
            var reward = world.RewardAt(shot.species);
            var combat = reward.combat;
            float distance = math.min(shot.remainingDistance, shot.speed * math.min(dt, shot.duration - shot.age));
            if (distance <= 0f) return true;
            shot.age += dt;

            bool validTarget = shot.playerTarget ? player && player.IsTargetable : target >= 0;
            if (validTarget && reward is not MushranonData)
            {
                Vector3 aim = shot.playerTarget ? HomingMonsterProjectile.AimPoint(player.transform) : (Vector3)world.HitCenter(target);
                Vector3 direction = aim - (Vector3)shot.lastPoint;
                if (direction.sqrMagnitude > .0001f)
                    shot.direction = Vector3.RotateTowards(shot.direction, direction.normalized,
                        combat.projectileTurnDegreesPerSecond * Mathf.Deg2Rad * dt, 0f);
            }

            int count = Physics.SphereCastNonAlloc(shot.lastPoint, shot.radius, shot.direction, boltObstacles,
                distance, combat.projectileCollisionLayers, QueryTriggerInteraction.Ignore);
            float obstacle = float.PositiveInfinity;
            float impact = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = boltObstacles[i];
                var health = hit.collider.GetComponentInParent<CharacterHealth>();
                if (health && health.IsMonster) continue;
                if (validTarget && shot.playerTarget && health == player) impact = math.min(impact, hit.distance);
                else obstacle = math.min(obstacle, hit.distance);
            }
            if (validTarget && !shot.playerTarget)
            {
                float3 toTarget = world.HitCenter(target) - shot.lastPoint;
                float along = math.clamp(math.dot(toTarget, shot.direction), 0f, distance);
                float radius = shot.radius + world.HitRadius(target);
                if (math.lengthsq(toTarget - shot.direction * along) <= radius * radius)
                    impact = along;
            }
            if (impact <= distance && impact <= obstacle)
            {
                ResolveThrow(shot, world, player, target);
                return true;
            }
            if (obstacle <= distance || count == boltObstacles.Length) return true;

            shot.lastPoint += shot.direction * distance;
            shot.remainingDistance -= distance;
            return shot.age >= shot.duration || shot.remainingDistance <= 0f;
        }

        private static void ResolveThrow(ThrownShot shot, HordeDataWorld world, CharacterHealth player, int target)
        {
            var data = world.RewardAt(shot.species);
            if (shot.potion == 0 && data is PotionMonsterData heal)
            {
                float max = world.maxHPs[target];
                world.Heal(target, heal.healingFlat + max * heal.healingMaxHealthPercent * .01f);
                return;
            }
            if (!shot.playerTarget)
            {
                world.Damage(shot.target, shot.damage, data.attackDamageType, null, float3.zero);
                return;
            }
            if (data is PotionMonsterData potion)
            {
                if (!player.TryGetComponent<PotionPlayerEffect>(out var effect))
                    effect = player.gameObject.AddComponent<PotionPlayerEffect>();
                if (shot.potion == 1) effect.ApplyRed(potion, null);
                else effect.ApplyYellow(potion, shot.level, null);
                return;
            }
            if (player.DealDamage(shot.damage, data.attackDamageType) > 0f && data is BreadMonsterData bread)
            {
                if (!player.TryGetComponent<BreadSugarEffect>(out var effect))
                    effect = player.gameObject.AddComponent<BreadSugarEffect>();
                effect.Apply(bread.SugarDamage(player.MaxHealth, shot.level), bread.sugarTickSeconds, bread.sugarDuration, null);
            }
        }
    }
}

