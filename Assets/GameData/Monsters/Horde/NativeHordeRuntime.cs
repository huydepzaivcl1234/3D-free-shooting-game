using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [Unity.Burst.BurstCompile]
    [DefaultExecutionOrder(10002), DisallowMultipleComponent]
    public sealed class NativeHordeRuntime : MonoBehaviour
    {
        public const int DefaultCapacity = 16384;
        private readonly List<EnemyHandle> areaTargets = new(DefaultCapacity);
        private float nextRecycle;
        internal int RecycledSlotsAvailable { get; private set; }
        internal float DespawnRadius { get; set; } = 65f;
        internal float MaxRenderDistance { get; set; } = 120f;
        private HordeDataWorld enemies;
        private ProjectileManager projectiles;
        private PickupManager benchmarkPickups;
        private HordeEnvironmentGrid environment;
        private TerrainGenerator terrain;
        private MapFeaturePopulator forest;
        private GameData.Player.Script.SurvivorDailyLoot forestLoot;
        private readonly HordeObstacle[] forestCircles = new HordeObstacle[HordeEnvironmentGrid.MaximumCircleObstacles];
        private float nextForestRefresh;
        private int forestCircleCount = -1;
        private float forestLargestBody;
        private Bounds bounds;
        private Camera view;
        private MonsterSpawnZone owner;
        private CharacterHealth player;
        internal CharacterHealth RoomPlayer => player;
        internal MonsterSpawnZone Zone => owner;
        private int benchmarkEnemies, benchmarkProjectiles, benchmarkPickupCount;
        private float3 benchmarkGoal;
        private Unity.Mathematics.Random random = new(20183u);

        internal static NativeHordeRuntime ActiveRun { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRun() => ActiveRun = null;

        public int EnemyCount => enemies?.Count ?? 0;
        public int VisibleCount => enemies?.VisibleCount ?? 0;
        public bool IsElite(EnemyHandle handle)
        {
            int index = enemies?.Resolve(handle) ?? -1;
            return index >= 0 && enemies.IsElite(index);
        }
        public int HostileCount => enemies?.HostileCount ?? 0;
        internal int SummonCount => enemies?.SummonCount ?? 0;
        public int ProjectileCount => projectiles?.Count ?? 0;
        public int BenchmarkPickupCount => benchmarkPickups?.Count ?? 0;
        public int HitsApplied => projectiles?.HitsApplied ?? 0;
        public bool IsBenchmark => benchmarkEnemies > 0;
        public HordeSpeciesData Species => enemies?.Species;
        internal HordeDataWorld Enemies => enemies;
        internal HordeEnvironmentGrid PickupTerrain => environment;
        internal float RocketGround(Vector3 point) => environment.Ground(point);
        internal Vector3 GroundNormal(Vector3 point) => environment.GroundNormal(point);
        internal Vector3 ClampRobotPosition(Vector3 point)
        {
            point.x = Mathf.Clamp(point.x, terrain.PlayableMinXZ.x, terrain.PlayableMaxXZ.x);
            point.z = Mathf.Clamp(point.z, terrain.PlayableMinXZ.y, terrain.PlayableMaxXZ.y);
            return point;
        }

        internal void Begin(HordeSpeciesData species, TerrainGenerator map, MonsterSpawnZone zone, CharacterHealth actor,
            int enemyCapacity = DefaultCapacity, HordeSpeciesData[] roster = null)
        {
            if (!species || !species.rewards || !species.vat || !species.vat.mesh || species.vat.moveFrames < 1)
                throw new ArgumentException("Native Horde requires a configured species and baked VAT.");
            if (!map || !map.HasLayout) throw new InvalidOperationException("Generate the terrain before the Horde grid.");
            if (!HordeIndirectBatch.SupportsDefaultShader())
                throw new NotSupportedException("Native Horde requires indirect rendering and its default shader.");
            DisposeRun();
            terrain = map;
            owner = zone;
            player = actor;
            try
            {
#if ENABLE_MONO && UNITY_STANDALONE_WIN && !UNITY_EDITOR
                HordeWarmup.Prepare();
#endif
                BakeTerrain();
                enemies = new HordeDataWorld(species, enemyCapacity, roster, zone ? zone.GhostTuning : MonsterSpawnZone.DefaultGhostSettings)
                {
                    EliteHealth = zone ? zone.EliteHealth : 4.5f,
                    EliteStats = zone ? zone.EliteStats : 1.35f,
                    EliteSize = zone ? zone.EliteSize : 1.35f
                };
                enemies.ConfigurePerimeter(environment, terrain.PlayableMinXZ, terrain.PlayableMaxXZ);
                if (actor && actor.TryGetComponent<GameData.Player.Script.SurvivorAutoCombat>(out var combat))
                    enemies.ImpactAudio = combat;
                projectiles = new ProjectileManager(2048);
                enemies.Defeated += OnDefeated;
                terrain.OnMapGenerated += BakeTerrain;
                if (owner) ActiveRun = this;
            }
            catch
            {
                DisposeRun();
                throw;
            }
        }

        public void BeginBenchmark(HordeSpeciesData species, TerrainGenerator map, Camera camera,
            int enemyCount, int projectileCount, int pickupCount)
        {
            if (enemyCount <= 0 || projectileCount < 0 || projectileCount > 2048 || pickupCount < 0 || pickupCount > 5000)
                throw new ArgumentOutOfRangeException(nameof(enemyCount));
            Begin(species, map, null, null, enemyCount);
            view = camera;
            benchmarkPickups = new PickupManager(5000);
            benchmarkEnemies = enemyCount;
            benchmarkProjectiles = projectileCount;
            benchmarkPickupCount = pickupCount;
            benchmarkGoal = new float3(0, 1, 46);
            int row = Mathf.CeilToInt(Mathf.Sqrt(enemyCount * 1.45f));
            int depth = Mathf.CeilToInt(enemyCount / (float)row);
            for (int i = 0; i < enemyCount; i++)
                SeedEnemy(new float3((i % row - (row - 1) * .5f) * .55f, 0,
                    (i / row - (depth - 1) * .5f) * .55f - 10f));
            RefillBenchmark();
        }

        public EnemyHandle SpawnHordeEnemy(HordeSpeciesData data, float3 point, float yaw, float hpMultiplier, float speedMultiplier)
        {
            if (enemies == null || !data || data.skullBoss || (owner && owner.SkullCutoffReached)) return default;
            if (AtFieldLimit) return default;
            RecycleAtCapacity();
            return enemies.Spawn(point, data: data, healthFactor: hpMultiplier, yRotation: yaw, speedMultiplier: speedMultiplier);
        }

        public void DespawnHordeEnemy(EnemyHandle handle) => enemies?.Despawn(handle);
        public void ClearAllHordeEnemies() => enemies?.Clear();
        internal int ActiveCountFor(HordeSpeciesData species) => enemies?.ActiveCountFor(species) ?? 0;

        internal void ResetEncounter()
        {
            var robot = OrbitalRobotSummon.Active;
            if (robot) robot.ResetEncounter();
            ClearAllHordeEnemies();
            projectiles?.Clear();
            nextRecycle = 0f;
            RecycledSlotsAvailable = 0;
        }

        private void RecycleAtCapacity()
        {
            if (enemies.Count < enemies.Capacity - 128 || !player || DespawnRadius <= 0f || RunCheckpoint.IsRestoring || Time.time < nextRecycle) return;
            nextRecycle = Time.time + .15f;
            RecycleOutOfRangeEnemies();
        }

        private void RecycleOutOfRangeEnemies()
        {
            if (owner && owner.SkullCutoffReached) return;
            RecycledSlotsAvailable = Mathf.Min(enemies.Capacity,
                RecycledSlotsAvailable + enemies.RecycleOutOfRange(player.transform.position, DespawnRadius));
        }

        private bool AtFieldLimit => owner && !IsBenchmark && owner.HudEnemyCount >= owner.LivingMonsterLimit;

        public EnemyHandle Spawn(Vector3 point) =>
            AtFieldLimit || (owner && owner.SkullCutoffReached) ? default : enemies?.Spawn(point) ?? default;

        internal EnemyHandle Spawn(Vector3 point, HordeSpeciesData data, float size, int level, float health, float damage, bool summon = false, StageEnemyVariant variant = StageEnemyVariant.Normal, byte ghostAppearance = 0, int challengeId = 0, float? baseHealth = null)
        {
            if (AtFieldLimit || (owner && owner.SkullCutoffReached && (!data || !data.skullBoss))) return default;
            RecycleAtCapacity();
            var result = enemies.Spawn(point, data: data, size: size, level: level, healthFactor: health, damageFactor: damage,
                summon: summon, variant: variant, ghostAppearance: ghostAppearance, challengeId: challengeId,
                ordinaryDefense: owner ? owner.OrdinaryEnemyDefense : null, baseHealth: baseHealth);
            if (!summon && result.generation != 0 && RecycledSlotsAvailable > 0) RecycledSlotsAvailable--;
            return result;
        }
        public EnemyHandle GetNearestEnemy(Vector3 origin, float range) => enemies?.GetNearestEnemy(origin, range) ?? default;
        public bool TryPosition(EnemyHandle target, out Vector3 point)
        {
            int index = enemies?.Resolve(target) ?? -1;
            point = index < 0 ? Vector3.zero : (Vector3)enemies.positions[index];
            return index >= 0;
        }

        public bool TryHitCenter(EnemyHandle target, out Vector3 point)
        {
            int index = enemies?.Resolve(target) ?? -1;
            if (index < 0)
            {
                point = default;
                return false;
            }
            var stats = enemies.tuning[enemies.speciesIds[index]];
            point = (Vector3)enemies.positions[index] + Vector3.up * (stats.height * enemies.scales[index] * .5f);
            return true;
        }

        public void QuerySphere(Vector3 center, float radius, List<EnemyHandle> results)
        {
            if (enemies != null) enemies.QuerySphere(center, radius, results);
            else results.Clear();
        }

        internal void DamageArea(Vector3 center, float radius, float amount, CombatDamageType type, GameObject source,
            bool planar = false, bool rollCrit = false, bool abilityProc = false, float targetMaxHealthFraction = 0f,
            bool weaponHit = false, float radialKnockback = 0f, bool deferBarDamage = false)
        {
            if (enemies == null) return;
            enemies.QuerySphere(center, radius, areaTargets, planar);
            int skull = weaponHit && planar ? enemies.ActiveSkullIndex : -1;
            if (skull >= 0 && enemies.SkullBodyDistanceSquared(skull, center, planar: true) <= radius * radius &&
                !areaTargets.Contains(enemies.handles[skull]))
                areaTargets.Add(enemies.handles[skull]);
            if (areaTargets.Count == 0) return;
            var stats = CombatDamage.AttackerStats(source);
            var area = new HordeDataWorld.AreaDamageContext(stats, source, weaponHit, abilityProc);
            float chance = rollCrit && stats ? stats.CriticalChance : 0f;
            float multiplier = rollCrit && stats ? stats.CriticalMultiplier : 2f;
            // Large queries return dense order. Remove from the tail to avoid moving survivors on each kill.
            bool reverse = radius > 32f;
            // Grid order at <=32 m is observable through loot rolls and ally spawns.
            using var rewards = areaTargets.Count >= 512 && owner ? owner.BatchHordeRewards() : default;
            // Snapshot once for a pulse, then refresh after any kill can change stats.
            float? armorStrike = weaponHit && stats && (rollCrit || area.attacker) ? HordeDataWorld.ArmorStrikeBonus(stats) : null;
            for (int i = 0; i < areaTargets.Count; i++)
            {
                var handle = areaTargets[reverse ? areaTargets.Count - 1 - i : i];
                int tier = chance > 0f ? CombatCritical.RollTier(chance, UnityEngine.Random.value) : 0;
                int index = enemies.Resolve(handle);
                if (index < 0) continue;
                float damage = amount + targetMaxHealthFraction * enemies.maxHPs[index];
                float3 impulse = float3.zero;
                if (radialKnockback > 0f)
                {
                    float2 away = enemies.positions[index].xz - ((float3)center).xz;
                    impulse.xz = math.normalizesafe(away) * radialKnockback;
                }
                enemies.DamageResolved(area, index, handle, CombatCritical.Scale(damage, multiplier, tier), type, source, impulse, tier, abilityProc, weaponHit, armorStrike: armorStrike, deferBarDamage: deferBarDamage);
                if (armorStrike.HasValue && (index >= enemies.Count || enemies.handles[index] != handle) && enemies.Resolve(handle) < 0)
                    armorStrike = HordeDataWorld.ArmorStrikeBonus(stats);
            }
            areaTargets.Clear();
        }

        internal void Capture(List<MonsterSpawnZone.SavedMonster> records) => enemies?.Capture(records);
        internal bool Restore(MonsterSpawnZone.SavedMonster record, HordeSpeciesData data = null) =>
            enemies?.Restore(record, data, owner ? owner.OrdinaryEnemyDefense : null) == true;

        public float Damage(EnemyHandle target, float amount, CombatDamageType type, GameObject source, int critTier = 0)
        {
            float result = enemies?.Damage(target, amount, type, source, float3.zero, critTier) ?? 0f;
            return result;
        }

        internal bool Fire(Vector3 start, Vector3 direction, float speed, float radius, float damage, float lifetime,
            GameObject source, CombatDamageType type = CombatDamageType.Physical, float critChance = 0f,
            float critMult = 2f, float knockback = 0f, int pierce = 0, int meshType = 0, int bounces = 0, ProjectileManager.Impact impact = default, GameObject visual = null,
            bool energyOrb = false, float swirlDuration = 0f, float swirlAngularSpeed = 0f) =>
            projectiles?.Spawn(start, direction, speed, radius, damage, lifetime, source, type, critChance, critMult,
                knockback, pierce, meshType, bounces, impact, visual, energyOrb, swirlDuration, swirlAngularSpeed) == true;

        internal bool ClearShot(Vector3 from, Vector3 to, float radius)
        {
            float3 delta = (float3)to - (float3)from;
            int steps = math.max(1, (int)math.ceil(math.length(delta) / HordeEnvironmentGrid.CellSize));
            for (int i = 1; i <= steps; i++)
            {
                float3 p = (float3)from + delta * ((float)i / steps);
                float y = environment.Ground(p);
                if (!math.isfinite(y) || p.y - radius < y) return false;
            }
            return true;
        }

        // Lift only enough to clear a walkable crest. A ledge or wall still blocks the shot.
        internal bool TryOrbPath(Vector3 from, Vector3 to, float radius, out float lift) =>
            ProbeArc(ref environment, (float3)from, (float3)to, radius, out lift) != 0;

        [Unity.Burst.BurstCompile]
        private static int ProbeArc(ref HordeEnvironmentGrid environment, in float3 from, in float3 to, float radius, out float lift)
        {
            lift = 0f;
            float3 delta = to - from;
            int steps = math.max(1, (int)math.ceil(math.length(delta) / (HordeEnvironmentGrid.CellSize * .5f)));
            float previous = environment.Ground(from);
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                float3 p = from + delta * t;
                float floor = environment.Ground(p);
                if (!math.isfinite(floor)) return 0;
                float overlap = floor + radius + .025f - p.y;
                if (overlap > 0)
                {
                    if (i == steps || floor - previous > .32f ||
                        environment.GroundNormal(p).y <= MonsterTerrainRules.WallNormalY) return 0;
                    lift = math.max(lift, (overlap + .06f) / (4f * t * (1f - t)));
                    if (lift > 2.5f) return 0;
                }
                previous = floor;
            }
            return 1;
        }

        private void BakeTerrain()
        {
            bounds = terrain.HordeBakeBounds;
            var next = HordeEnvironmentGrid.Bake(bounds, LayerMask.GetMask("Ground", "Terrain", "Wall", "MapObstacle"));
            environment.Dispose();
            environment = next;
            forestCircleCount = -1;
            enemies?.ConfigurePerimeter(environment, terrain.PlayableMinXZ, terrain.PlayableMaxXZ);
            bounds.Expand(10f);
        }

        private void RefreshForestObstacles()
        {
            if (Time.time < nextForestRefresh || !terrain || IsBenchmark) return;
            nextForestRefresh = Time.time + .5f;
            if (!forest) forest = terrain.GetComponent<MapFeaturePopulator>();
            if (!forest) return;
            if (!forestLoot) forestLoot = FindAnyObjectByType<GameData.Player.Script.SurvivorDailyLoot>();
            int count = forest.CopyShrineObstacles(forestCircles);
            if (owner)
            {
                for (int i = 0; i < owner.TotalShrines && count < forestCircles.Length; i++)
                {
                    var shrine = owner.ShrineMarker(i);
                    if (shrine && shrine.TryGetComponent<Collider>(out var body) && body.enabled && !body.isTrigger)
                        forestCircles[count++] = MapFeaturePopulator.ShrineObstacle(body);
                }
            }
            if (forestLoot)
            {
                var chests = forestLoot.CurrentBoxes;
                for (int i=0; i<chests.Count && count<forestCircles.Length; i++)
                    if (chests[i] && chests[i].isActiveAndEnabled && chests[i].ReadyToOpen)
                    {
                        Vector3 p = chests[i].transform.position;
                        forestCircles[count++] = new HordeObstacle { circle = new float4(p.x,p.y-.5f,p.z,.65f), top = p.y + 1.1f };
                    }
            }
            float largest = enemies.MaximumRadius;
            bool changed = count != forestCircleCount || largest != forestLargestBody;
            for (int i=0; !changed && i<count; i++)
            {
                var old = environment.circleObstacles[i];
                changed = old.top != forestCircles[i].top || math.any(old.circle != forestCircles[i].circle);
            }
            if (!changed) return;
            environment.SetCircleObstacles(forestCircles,count,largest);
            forestCircleCount = count;
            forestLargestBody = largest;
        }

        private void Update()
        {
            if (enemies == null || Time.deltaTime <= 0f || RunCheckpoint.IsRestoring || RuneStation.PlayerUsesRuneTime) return;
            if (!CoopRoom.Guest && !IsBenchmark && player && player.IsTargetable && DespawnRadius > 0f && Time.time >= nextRecycle)
            {
                nextRecycle = Time.time + .5f;
                RecycleOutOfRangeEnemies();
            }
            RefreshForestObstacles();
            float dt = Mathf.Min(Time.deltaTime, .05f);
            float3 goal = IsBenchmark ? benchmarkGoal : player ? (float3)player.transform.position : float3.zero;
            bool liveCombat = !IsBenchmark && owner && !owner.IsRestoringWorld;
            if (liveCombat && player && player.IsTargetable)
                enemies.ApplyPlayerContact(player, owner.SpawnElapsedSeconds);
            var robot = OrbitalRobotSummon.Active;
            bool taunt = liveCombat && robot && robot.IsFighting;
            enemies.Step(dt, environment, player, goal, liveCombat,
                owner ? owner.AllyTuning.allySearchRange : 0f, owner ? owner.AllyTuning.enemyAggroRange : 0f, projectiles,
                taunt ? robot.Position : default, taunt ? robot.HurtRadius : 0f, taunt ? robot.AggroRadius : 0f);
            projectiles.Step(dt, enemies, environment);
            projectiles.StepThrows(dt, enemies, player);
            if (IsBenchmark)
            {
                benchmarkPickups.Step(dt, benchmarkGoal, 5.5f, out _, out _, out _, out _, terrain: environment);
                RefillBenchmark();
            }
        }

        private void LateUpdate()
        {
            if (enemies == null) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            enemies.Draw(view, bounds, MaxRenderDistance);
            if (!RunCheckpoint.IsRestoring && (!owner || owner.ShowsEnemyWorldBars))
                enemies.DrawHealthBars(view, bounds, owner ? owner.gameObject.scene : default);
            enemies.DrawContactWarnings(view, bounds, environment);
            projectiles.Draw(view, bounds);
            benchmarkPickups?.Draw(view, bounds, Time.time);
        }

        private static readonly Unity.Profiling.ProfilerMarker HandleNativeHordeDefeatMarker = new("Horde.HandleNativeHordeDefeat");

        private void OnDefeated(EnemyHandle handle, Vector3 point, float angle, GameObject killer, HordeSpeciesData data,
            int level, StageEnemyVariant variant, int challengeId, byte ghostAppearance)
        {
            using var sample = HandleNativeHordeDefeatMarker.Auto();
            if (CoopRoom.Playing && !CoopRoom.Guest && !variant.IsPersonalEncounter()) CoopRoom.Current.Death(handle);
            if (owner) owner.HandleNativeHordeDefeat(point, angle, killer, data, level, variant, challengeId, ghostAppearance);
        }

        internal void SpawnCompanion(Vector3 point, int level, MonsterSpawnSettings.AllySettings settings, HordeSpeciesData data = null)
        {
            if (owner && owner.SkullCutoffReached) return;
            float inherit = Mathf.Clamp01(settings.inheritedCombatPercent * .01f);
            enemies.Spawn(point, true, inherit, level * Mathf.Max(0f, settings.flatPointsPerLevel), data);
        }

        private void SeedEnemy(float3 point)
        {
            float height = environment.Ground(point);
            if (!math.isfinite(height)) height = environment.Ground(float3.zero);
            point.y = math.isfinite(height) ? height + .04f : 0f;
            enemies.Spawn(point);
        }

        private void RefillBenchmark()
        {
            while (EnemyCount < benchmarkEnemies)
                SeedEnemy(new float3(random.NextFloat(-46f, 46f), 0, random.NextFloat(-43f, 38f)));
            while (ProjectileCount < benchmarkProjectiles)
            {
                float3 point = enemies.positions[random.NextInt(EnemyCount)];
                float2 horizontal = math.normalizesafe(random.NextFloat2(-1f, 1f), new float2(0, 1));
                float3 direction = new(horizontal.x, 0, horizontal.y);
                point -= direction * 3;
                point.y += .65f;
                if (!projectiles.Spawn(point, direction, 20f, .1f, .04f, 2f, null, pierce: 2)) break;
            }
            while (BenchmarkPickupCount < benchmarkPickupCount)
            {
                float3 point = new(random.NextFloat(-45f, 45f), 0, random.NextFloat(-40f, 40f));
                float ground = environment.Ground(point);
                point.y = math.isfinite(ground) ? ground + .42f : .42f;
                var type = BenchmarkPickupCount % 2 == 0 ? PickupType.XP : PickupType.Gold;
                if (!benchmarkPickups.Spawn(type, point, 1f, point.y, false)) break;
            }
        }

        internal void DisposeRun()
        {
            if (ActiveRun == this) ActiveRun = null;
            if (terrain) terrain.OnMapGenerated -= BakeTerrain;
            enemies?.Dispose(); enemies = null;
            projectiles?.Dispose(); projectiles = null;
            benchmarkPickups?.Dispose(); benchmarkPickups = null;
            environment.Dispose();
            environment = default;
            benchmarkEnemies = benchmarkProjectiles = benchmarkPickupCount = 0;
            terrain = null;
        }

        private void OnDestroy() => DisposeRun();
    }

    public sealed partial class EnemyManager
    {
        /// <summary>Spawns a registered Horde species with its facing in radians.</summary>
        public EnemyHandle SpawnHordeEnemy(HordeSpeciesData species, float3 position, float yRotation,
            float hpMultiplier = 1f, float speedMultiplier = 1f) => NativeHordeRuntime.ActiveRun
            ? NativeHordeRuntime.ActiveRun.SpawnHordeEnemy(species, position, yRotation, hpMultiplier, speedMultiplier) : default;

        public void DespawnHordeEnemy(EnemyHandle handle) => NativeHordeRuntime.ActiveRun?.DespawnHordeEnemy(handle);
        public void ClearAllHordeEnemies() => NativeHordeRuntime.ActiveRun?.ClearAllHordeEnemies();
        public int NativeActiveCount => NativeHordeRuntime.ActiveRun ? NativeHordeRuntime.ActiveRun.EnemyCount : 0;
        public bool IsElite(EnemyHandle handle) => NativeHordeRuntime.ActiveRun && NativeHordeRuntime.ActiveRun.IsElite(handle);
        public int NativeVisibleCount => NativeHordeRuntime.ActiveRun ? NativeHordeRuntime.ActiveRun.VisibleCount : 0;
        public int GetHordeSpeciesCount(HordeSpeciesData species) => NativeHordeRuntime.ActiveRun
            ? NativeHordeRuntime.ActiveRun.ActiveCountFor(species) : 0;

        public EnemyHandle GetNearestEnemy(float3 origin, float range) => NativeHordeRuntime.ActiveRun
            ? NativeHordeRuntime.ActiveRun.GetNearestEnemy(origin, range) : default;

        public void QuerySphere(Vector3 center, float radius, List<EnemyHandle> results)
        {
            if (NativeHordeRuntime.ActiveRun) NativeHordeRuntime.ActiveRun.QuerySphere(center, radius, results);
            else results.Clear();
        }
    }
}
