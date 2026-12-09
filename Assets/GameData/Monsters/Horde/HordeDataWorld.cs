using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld : IDisposable
    {
        private const float GridSize = 1f;
        private const int MaxSeparationNeighbors = 10;
        private int gridStart;
        private static readonly ProfilerMarker GridMarker = new("Horde.NativeGrid");
        private static readonly ProfilerMarker MotionMarker = new("Horde.NativeSimulation");
        public readonly HordeSpeciesData Species;
        private struct Status
        {
            public BurnState burn;
            public float slowTime, slowMultiplier, damageTaken, shockTime, hitFlash, stunTime;
            public float weakenTime, weakenDamage;
            public float airDuration, airElapsed, airHeight, airBaseY, airCooldown, airCooldownOnLanding, airDamage;
            public int airComboCount, airComboHead;
        }

        private NativeArray<Status> statuses;
        // One event per target per step, even when several ticks are due.
        private NativeList<BurnTicks> burnTicks;
        private struct BurnTicks { public EnemyHandle target; public int count; public float damage; }

        internal struct BurnState
        {
            public float damage, interval, remaining, elapsed;
            public bool IsActive => remaining > 0f;

            // True when this application also owns damage attribution.
            public bool Apply(float amount, float tickSeconds, float duration)
            {
                if (!math.isfinite(amount) || !math.isfinite(tickSeconds) || !math.isfinite(duration) ||
                    amount <= 0f || tickSeconds <= 0f || duration <= 0f) return false;
                tickSeconds = math.max(.1f, tickSeconds);
                bool replace = !IsActive || amount / tickSeconds >= damage / interval;
                if (replace)
                {
                    elapsed = IsActive ? elapsed / interval * tickSeconds : 0f;
                    damage = amount;
                    interval = tickSeconds;
                }
                remaining = math.max(remaining, duration);
                return replace;
            }

            public int Advance(float deltaTime)
            {
                if (!IsActive || deltaTime <= 0f || !math.isfinite(deltaTime)) return 0;
                float activeTime = math.min(deltaTime, remaining);
                remaining -= activeTime;
                elapsed += activeTime;
                int ticks = (int)math.floor(elapsed / interval);
                elapsed = remaining > 0f ? math.max(0f, elapsed - ticks * interval) : 0f;
                return ticks;
            }
        }
        private readonly GameObject[] burnSources;
        internal NativeArray<float3> positions;
        internal NativeArray<float3> nextPositions;
        internal NativeArray<float3> knockback;
        internal NativeArray<float> verticalVelocities;
        internal NativeArray<float> yaw;
        internal NativeArray<float> currentHPs;
        internal NativeArray<float> maxHPs;
        internal NativeArray<float> damages;
        internal NativeArray<float> armor;
        internal NativeArray<float> resistance;
        internal NativeArray<float> attackCooldowns;
        internal NativeArray<float> animTimers;
        internal NativeArray<byte> animStates;
        internal NativeArray<byte> affiliations;
        internal NativeArray<EnemyHandle> handles;
        private NativeArray<EnemyHandle> attackTargets;
        internal NativeArray<HordeGpuInstance> gpu;
        internal NativeParallelMultiHashMap<int2, int> cells;
        private NativeArray<int> generations, denseByHandle, freeHandles;
        private readonly NativeList<int> allies;
        private NativeList<AttackEvent> attackEvents;
        private readonly HordeIndirectBatch[] renderers;
        private readonly HordeSpeciesData[] species;
        private readonly Dictionary<MonsterRewardData, int> speciesIndices = new();
        internal NativeArray<SpeciesParams> tuning;
        internal NativeArray<int> speciesIds;
        private NativeArray<int> levels;
        private NativeArray<byte> summons;
        private NativeArray<StageEnemyVariant> variants;
        private NativeArray<byte> isEliteFlags, ghostAppearances;
        private NativeArray<int> challengeIds;
        public int SummonCount { get; private set; }
        internal NativeArray<float> scales;
        private NativeArray<HordeGpuInstance> renderScratch;
        private bool disposed;
        private NativeArray<int> speciesActiveCounts;
        private NativeArray<float> speedMultipliers, movementDebt;
        private NativeArray<byte> climbing, holdsRangedPosition;
        private int nextUnused;
        private static int spawnGeneration;
        internal float MaximumRadius { get; private set; }
        internal float EliteHealth { get; set; } = 4.5f;
        internal float EliteStats { get; set; } = 1.35f;
        internal float EliteSize { get; set; } = 1.35f;

        internal struct SpeciesParams
        {
            public float speed, climb, height, radius, maxStackHeight, separationStrength, modelScale, range, hitHeight, hitMoment,
                attackDuration, attackDelay, moveDuration;
            public int moveFrames, attackFrames;
            public float3 cullCenter;
            public float cullRadius;
            public bool flies, golem, ranged, skull;
            public float barHeight;
        }
        private float2 playableMin = new(float.NegativeInfinity), playableMax = new(float.PositiveInfinity);
        private HordeEnvironmentGrid spawnEnvironment;

        internal void ConfigurePerimeter(HordeEnvironmentGrid environment, Vector2 min, Vector2 max)
        {
            spawnEnvironment = environment;
            playableMin = new float2(min.x, min.y);
            playableMax = new float2(max.x, max.y);
        }

        private int freeCount;
        private bool dirty = true;
        public int Count { get; private set; }
        public int HostileCount { get; private set; }
        public int Capacity => positions.Length;
        internal GameData.Player.Script.SurvivorAutoCombat ImpactAudio { get; set; }
        public event Action<EnemyHandle, Vector3, float, GameObject, HordeSpeciesData, int, StageEnemyVariant, int> Defeated;
        internal static event Action<Vector3, float, GameObject, bool> HostileDamaged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDamageObservers() => HostileDamaged = null;

        public HordeDataWorld(HordeSpeciesData defaultSpecies, int capacity, HordeSpeciesData[] roster, MonsterSpawnSettings.GhostSettings ghostSettings)
        {
            Species = defaultSpecies;
            var lineup = new List<HordeSpeciesData> { defaultSpecies };
            speciesIndices.Add(defaultSpecies.rewards, 0);
            if (roster != null)
                foreach (var entry in roster)
                    if (entry && entry.rewards && entry.vat && speciesIndices.TryAdd(entry.rewards, lineup.Count))
                        lineup.Add(entry);
            species = lineup.ToArray();
            renderers = new HordeIndirectBatch[species.Length];
            try
            {
                speciesActiveCounts = new NativeArray<int>(species.Length, Allocator.Persistent);
                speedMultipliers = new NativeArray<float>(capacity, Allocator.Persistent);
                climbing = new NativeArray<byte>(capacity, Allocator.Persistent);
                holdsRangedPosition = new NativeArray<byte>(capacity, Allocator.Persistent);
                InitializeVisibility(capacity, species.Length);
                InitializeContactWarnings(capacity);
                tuning = new NativeArray<SpeciesParams>(species.Length, Allocator.Persistent);
                speciesIds = new NativeArray<int>(capacity, Allocator.Persistent);
                scales = new NativeArray<float>(capacity, Allocator.Persistent);
                levels = new NativeArray<int>(capacity, Allocator.Persistent);
                summons = new NativeArray<byte>(capacity, Allocator.Persistent);
                variants = new NativeArray<StageEnemyVariant>(capacity, Allocator.Persistent);
                isEliteFlags = new NativeArray<byte>(capacity, Allocator.Persistent);
                ghostAppearances = new NativeArray<byte>(capacity, Allocator.Persistent);
                challengeIds = new NativeArray<int>(capacity, Allocator.Persistent);
                renderScratch = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
                skullDeathPose = new NativeArray<HordeGpuInstance>(1, Allocator.Persistent);
                for (int id = 0; id < species.Length; id++)
                {
                    var data = species[id];
                    var combat = data.rewards.combat;
                    var vat = data.vat;
                    bool ranged = combat.projectile || data.rewards is PotionMonsterData or BreadMonsterData;
                    renderers[id] = new HordeIndirectBatch(vat.mesh, capacity, vat.albedo, Color.white, vat, cutoff: data.flies ? .15f : 0f,
                        ghostSettings: data.flies && !data.skullBoss ? ghostSettings : null, skull: data.skullBoss);
                    tuning[id] = new SpeciesParams
                    {
                        speed = data.skullBoss ? 1f : combat.moveSpeed, climb = data.climbSpeed, height = data.height, radius = data.radius,
                        maxStackHeight = data.maxStackHeight, separationStrength = data.separationStrength, modelScale = data.modelScale, flies = data.flies,
                        golem = data.rewards is GolemData or ForestGolemData, skull = data.skullBoss,
                        ranged = ranged,
                        barHeight = math.max(data.height, vat.mesh.bounds.max.y * data.modelScale),
                        range = data.skullBoss ? data.skullBoss.attackRange : ranged ? combat.rangedRange : combat.attackRange,
                        hitHeight = ranged ? combat.rangedRange : combat.hitHeight,
                        hitMoment = data.flies ? 0f : math.saturate(ranged ? combat.releaseMoment : combat.hitMoment),
                        attackDuration = data.flies ? .05f : math.max(.05f, vat.attackDuration / combat.SafeAttackSpeed),
                        attackDelay = combat.attackCooldown / combat.SafeAttackSpeed, moveDuration = vat.moveDuration,
                        moveFrames = vat.moveFrames, attackFrames = vat.attackFrames,
                        cullCenter = vat.mesh.bounds.center, cullRadius = math.length((float3)vat.mesh.bounds.extents)
                    };
                    MaximumRadius = math.max(MaximumRadius, data.radius);
                }
                statuses = new NativeArray<Status>(capacity, Allocator.Persistent);
                burnTicks = new NativeList<BurnTicks>(capacity, Allocator.Persistent);
                burnSources = new GameObject[capacity];
                airborneSources = new GameObject[capacity];
                airborneHits = new float[capacity * airborneStride];
                airborneLandings = new NativeList<EnemyHandle>(capacity, Allocator.Persistent);
                positions = new NativeArray<float3>(capacity, Allocator.Persistent);
                nextPositions = new NativeArray<float3>(capacity, Allocator.Persistent);
                knockback = new NativeArray<float3>(capacity, Allocator.Persistent);
                verticalVelocities = new NativeArray<float>(capacity, Allocator.Persistent);
                yaw = new NativeArray<float>(capacity, Allocator.Persistent);
                currentHPs = new NativeArray<float>(capacity, Allocator.Persistent);
                maxHPs = new NativeArray<float>(capacity, Allocator.Persistent);
                damages = new NativeArray<float>(capacity, Allocator.Persistent);
                armor = new NativeArray<float>(capacity, Allocator.Persistent);
                resistance = new NativeArray<float>(capacity, Allocator.Persistent);
                InitializeHealthBars(capacity);
                attackCooldowns = new NativeArray<float>(capacity, Allocator.Persistent);
                animTimers = new NativeArray<float>(capacity, Allocator.Persistent);
                animStates = new NativeArray<byte>(capacity, Allocator.Persistent);
                affiliations = new NativeArray<byte>(capacity, Allocator.Persistent);
                handles = new NativeArray<EnemyHandle>(capacity, Allocator.Persistent);
                attackTargets = new NativeArray<EnemyHandle>(capacity, Allocator.Persistent);
                gpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
                generations = new NativeArray<int>(capacity, Allocator.Persistent);
                denseByHandle = new NativeArray<int>(capacity, Allocator.Persistent);
                freeHandles = new NativeArray<int>(capacity, Allocator.Persistent);
                cells = new NativeParallelMultiHashMap<int2, int>(capacity, Allocator.Persistent);
                allies = new NativeList<int>(capacity, Allocator.Persistent);
                attackEvents = new NativeList<AttackEvent>(capacity, Allocator.Persistent);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public EnemyHandle Spawn(Vector3 point, bool ally = false, float inherit = 1f, float bonus = 0f,
            HordeSpeciesData data = null, float size = 1f, int level = 1, float healthFactor = 1f, float damageFactor = 1f, bool summon = false, float yRotation = 0f, float speedMultiplier = 1f, StageEnemyVariant variant = StageEnemyVariant.Normal, byte ghostAppearance = 0, int challengeId = 0)
        {
            int speciesId = 0;
            if (data && !speciesIndices.TryGetValue(data.rewards, out speciesId)) return default;
            if (Count >= Capacity) return default;
            int id = freeCount > 0 ? freeHandles[--freeCount] : nextUnused++;
            int version = unchecked(++spawnGeneration);
            if (version == 0) version = unchecked(++spawnGeneration);
            generations[id] = version;
            speciesActiveCounts[speciesId]++;
            int i = Count++;
            if (!ally) HostileCount++;
            summons[i] = summon ? (byte)1 : (byte)0;
            variants[i] = variant;
            challengeIds[i] = challengeId;
            ghostAppearances[i] = ghostAppearance;
            isEliteFlags[i] = variant != StageEnemyVariant.Normal && !ally ? (byte)1 : (byte)0;
            if (summon) SummonCount++;
            var rewards = species[speciesId].rewards;
            speciesIds[i] = speciesId;
            levels[i] = level;
            scales[i] = size;
            MaximumRadius = math.max(MaximumRadius, tuning[speciesId].radius * size);
            var handle = new EnemyHandle(id, version);
            handles[i] = handle;
            statuses[i] = default;
            burnSources[i] = null;
            attackTargets[i] = default;
            holdsRangedPosition[i] = 0;
            denseByHandle[id] = i;
            var spawnXZ = new float2(point.x, point.z);
            float2 clamped = math.clamp(spawnXZ, playableMin + 1.5f, playableMax - 1.5f);
            if (spawnEnvironment.groundHeights.IsCreated)
            {
                bool shifted = math.any(clamped != spawnXZ);
                point.x = clamped.x;
                point.z = clamped.y;
                float ground = spawnEnvironment.Ground(point);
                if (math.isfinite(ground) && (shifted || point.y < ground))
                    point.y = ground + (tuning[speciesId].flies ? .45f : .035f);
            }
            positions[i] = point;
            float elite = isEliteFlags[i] != 0 && !species[speciesId].skullBoss ? EliteStats : 1f;
            currentHPs[i] = maxHPs[i] = math.max(1f, rewards.combat.maxHealth * healthFactor * inherit * (variant is StageEnemyVariant.Elite or StageEnemyVariant.EliteBoss or StageEnemyVariant.Challenge ? EliteHealth : elite) + bonus);
            float baseDamage = rewards is BreadMonsterData bread ? bread.AttackDamageAtLevel(level) : rewards.combat.damage;
            damages[i] = baseDamage * damageFactor * inherit * elite + bonus;
            armor[i] = CombatDamage.NonNegative(species[speciesId].startingArmor) * inherit * elite + bonus;
            resistance[i] = CombatDamage.NonNegative(species[speciesId].startingMagicResistance) * inherit * elite + bonus;
            if (species[speciesId].skullBoss is { } skull && skull)
            {
                activeSkull = handle;
                skullHealth = skull.health;
                currentHPs[i] = maxHPs[i] = skull.health;
                armor[i] = skull.armor;
                resistance[i] = skull.magicResistance;
                damages[i] = 0f;
            }
            barSlots[id] = -1;
            if (isEliteFlags[i] != 0) TrackBarDamage(id, 1f);
            verticalVelocities[i] = attackCooldowns[i] = movementDebt[i] = 0f;
            yaw[i] = yRotation;
            animTimers[i] = (math.hash(new uint2((uint)id, (uint)version)) & 0xffffu) * (1f / 65536f);
            speedMultipliers[i] = math.max(0f, speedMultiplier);
            climbing[i] = 0;
            isVisible[i] = 1;
            knockback[i] = float3.zero;
            animStates[i] = 0;
            affiliations[i] = ally ? (byte)1 : (byte)0;
            gpu[i] = Pose(point, yRotation, (int)(animTimers[i] * tuning[speciesId].moveFrames), ally,
                size * tuning[speciesId].modelScale, isEliteFlags[i] != 0,
                tuning[speciesId].flies ? math.up() : spawnEnvironment.GroundNormal(point), ghostAppearance);
            dirty = true;
            return handle;
        }

        internal int Resolve(EnemyHandle handle)
        {
            if (handle.generation == 0 || (uint)handle.index >= (uint)nextUnused ||
                generations[handle.index] != handle.generation) return -1;
            int dense = denseByHandle[handle.index];
            return (uint)dense < (uint)Count && handles[dense] == handle ? dense : -1;
        }

        internal int ActiveCountFor(HordeSpeciesData data) =>
            data && speciesIndices.TryGetValue(data.rewards, out int id) ? speciesActiveCounts[id] : 0;

        internal bool Despawn(EnemyHandle handle)
        {
            int slot = Resolve(handle);
            if (slot < 0) return false;
            Remove(slot, handle);
            return true;
        }

        internal int RecycleOutOfRange(float3 playerPosition, float radius)
        {
            int removed = 0;
            float radiusSq = radius * radius;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (affiliations[i] != 0 || summons[i] != 0 ||
                    variants[i] is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss or StageEnemyVariant.Challenge ||
                    math.distancesq(playerPosition.xz, positions[i].xz) <= radiusSq) continue;
                Remove(i, handles[i]);
                removed++;
            }
            return removed;
        }

        internal void Clear()
        {
            Count = HostileCount = SummonCount = nextUnused = freeCount = 0;
            for (int i = 0; i < speciesActiveCounts.Length; i++) speciesActiveCounts[i] = 0;
            attackEvents.Clear();
            burnTicks.Clear();
            airborneLandings.Clear();
            skullDeathSpecies = skullRecycleSlot = -1;
            activeSkull = default;
            Array.Clear(airborneSources, 0, airborneSources.Length);
            damagedBars.Clear();
            VisibleCount = 0;
            dirty = true;
        }

        public float Damage(EnemyHandle target, float amount, CombatDamageType type, GameObject source, float3 impulse, int critTier = 0, bool abilityProc = false, bool weaponHit = false, bool countAirborne = true)
        {
            int dense = Resolve(target);
            if (dense < 0) return 0f;
            var def = species[speciesIds[dense]];
            int level = levels[dense];
            var attackerStats = affiliations[dense] == 0 ? CombatDamage.AttackerStats(source) : null;
            amount *= CombatDamage.OutgoingMultiplier(attackerStats, isEliteFlags[dense] != 0);
            var skull = species[speciesIds[dense]].skullBoss;
            if (skull && attackerStats) amount *= 1f - .01f * (type == CombatDamageType.True
                ? skull.reduceTruePercent : skull.reducePhysicalMagicPercent);
            double previous = skull ? skullHealth : currentHPs[dense];
            float vulnerability = 1f + (statuses[dense].slowTime > 0f ? statuses[dense].damageTaken : 0f);
            float resolved = CombatDamage.Resolve(amount * vulnerability, type, armor[dense], resistance[dense], 100f);
            if (weaponHit && attackerStats)
            {
                int armoredStrikeLevel = attackerStats.UpgradeLevel(GameData.Player.Script.SurvivorUpgradeId.ArmorStrike);
                if (armoredStrikeLevel > 0)
                {
                    var strike = attackerStats.AbilityData.common.armoredStrike;
                    float bonus = strike.flatDamage.At(armoredStrikeLevel) +
                        (strike.armorPercent * attackerStats.Armor + strike.magicResistancePercent * attackerStats.MagicResistance) * .01f;
                    resolved += CombatDamage.Resolve(bonus * vulnerability, CombatDamageType.Physical,
                        armor[dense], resistance[dense], 100f);
                }
            }
            double applied = math.min(previous, resolved);
            float dealt = (float)applied;
            if (dealt <= 0f) return 0f;
            CombatDamage.ApplyBlessingLeech(attackerStats, dealt);
            var popup = FloatingDamagePoolManager.Instance;
            if (popup && popup.CanPresent && affiliations[dense] == 0)
                popup.SpawnDamage(HitCenter(dense) + new float3(0f, tuning[speciesIds[dense]].height * .55f, 0f),
                    dealt, type, critTier);
            if (source && affiliations[dense] == 0 && ImpactAudio)
                ImpactAudio.PlayHordeImpact(HitCenter(dense));
            float impulseMultiplier = variants[dense] is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss ? 0f : IsElite(dense) ? .25f : 1f;
            knockback[dense] += new float3(impulse.x, 0f, impulse.z) * impulseMultiplier;
            var hitStatus = statuses[dense];
            hitStatus.hitFlash = skull ? .09f : .1f;
            if (attackerStats && !abilityProc && hitStatus.weakenTime <= 0f)
            {
                int weakenLevel = attackerStats.UpgradeLevel(GameData.Player.Script.SurvivorUpgradeId.Weaken);
                if (weakenLevel > 0)
                {
                    var weaken = attackerStats.AbilityData.rare.weaken;
                    hitStatus.weakenTime = weaken.duration * SkullControlMultiplier(dense);
                    hitStatus.weakenDamage = weaken.damageReduction.At(weakenLevel);
                }
            }
            statuses[dense] = hitStatus;
            double remaining = previous - applied;
            if (skull) skullHealth = remaining;
            currentHPs[dense] = (float)remaining;
            Vector3 point = positions[dense];
            bool hostile = affiliations[dense] == 0;
            float poison = 0f;
            if (remaining > 0d)
            {
                if (weaponHit) poison = CombatDamage.ToxicGasDamage(attackerStats, maxHPs[dense]);
                TrackBarDamage(target.index, (float)(previous / maxHPs[dense]));
                if (weaponHit && hostile && CombatDamage.TryGetIgnite(attackerStats, maxHPs[dense], out var ignite, out float burnDamage))
                    ApplyStatus(target, new ProjectileManager.Impact { burnDamage = burnDamage,
                        burnInterval = ignite.tickInterval, burnDuration = ignite.duration }, source);
                if (hostile && countAirborne && !abilityProc && attackerStats)
                    RecordAirborneHit(dense, target.index, attackerStats, source);
            }
            else
            {
                float facing = yaw[dense];
                var variant = variants[dense];
                int challengeId = challengeIds[dense];
                if (skull) RecordSkullDeath(dense, target.index);
                Remove(dense, target);
                if (hostile) Defeated?.Invoke(target, point, facing, source, def, level, variant, challengeId);
            }
            if (hostile && source)
            {
                if (weaponHit) OrbitalRobotSummon.RecordWeaponHit(source);
                HostileDamaged?.Invoke(point, dealt, source, abilityProc);
            }
            if (poison > 0f)
                Damage(target, poison, CombatDamageType.True, source, float3.zero, abilityProc: true, countAirborne: false);
            return dealt;
        }

        private void Remove(int dense, EnemyHandle target)
        {
            RemoveHealthBar(target.index);
            airborneSources[target.index] = null;
            if (affiliations[dense] == 0) HostileCount--;
            if (summons[dense] != 0) SummonCount--;
            speciesActiveCounts[speciesIds[dense]]--;
            int last = --Count;
            if (dense != last)
            {
                positions[dense] = positions[last];
                statuses[dense] = statuses[last];
                burnSources[dense] = burnSources[last];
                knockback[dense] = knockback[last];
                verticalVelocities[dense] = verticalVelocities[last];
                yaw[dense] = yaw[last];
                currentHPs[dense] = currentHPs[last];
                maxHPs[dense] = maxHPs[last];
                damages[dense] = damages[last];
                armor[dense] = armor[last];
                resistance[dense] = resistance[last];
                attackCooldowns[dense] = attackCooldowns[last];
                animTimers[dense] = animTimers[last];
                animStates[dense] = animStates[last];
                affiliations[dense] = affiliations[last];
                handles[dense] = handles[last];
                attackTargets[dense] = attackTargets[last];
                holdsRangedPosition[dense] = holdsRangedPosition[last];
                gpu[dense] = gpu[last];
                speciesIds[dense] = speciesIds[last];
                levels[dense] = levels[last];
                summons[dense] = summons[last];
                variants[dense] = variants[last];
                challengeIds[dense] = challengeIds[last];
                isEliteFlags[dense] = isEliteFlags[last];
                ghostAppearances[dense] = ghostAppearances[last];
                scales[dense] = scales[last];
                speedMultipliers[dense] = speedMultipliers[last];
                climbing[dense] = climbing[last];
                movementDebt[dense] = movementDebt[last];
                isVisible[dense] = isVisible[last];
                denseByHandle[handles[dense].index] = dense;
            }
            burnSources[last] = null;
            isEliteFlags[last] = 0;
            ghostAppearances[last] = 0;
            denseByHandle[target.index] = -1;
            generations[target.index] = unchecked(generations[target.index] + 1);
            if (target.index != skullRecycleSlot) freeHandles[freeCount++] = target.index;
            dirty = true;
        }

        internal void ApplyStatus(EnemyHandle target, ProjectileManager.Impact effect, GameObject source)
        {
            int i = Resolve(target);
            if (i < 0) return;
            var status = statuses[i];
            bool wasBurning = status.burn.IsActive;
            float control = SkullControlMultiplier(i);
            if (effect.burnDuration > 0f)
            {
                float damage = effect.burnDamage + effect.burnMaxHealth * maxHPs[i];
                if (status.burn.Apply(damage, effect.burnInterval, effect.burnDuration))
                    burnSources[i] = source;
            }
            bool ignited = !wasBurning && status.burn.IsActive && affiliations[i] == 0;
            if (effect.slowDuration > 0f && control > 0f)
            {
                status.slowTime = effect.slowDuration * control;
                status.slowMultiplier = math.saturate(effect.slowMultiplier);
                status.damageTaken = effect.damageTaken;
            }
            statuses[i] = status;
            if (ignited && ImpactAudio) ImpactAudio.PlayIgnite(HitCenter(i));
        }

        internal EnemyHandle FindBounceTarget(float3 point, float range, FixedList512Bytes<EnemyHandle> history, float3 origin = default, float attackRange = 0f)
        {
            if (range <= 0f) return default;
            EnsureGrid();
            float nearest = range * range;
            EnemyHandle best = default;
            var min = Cell(point - range);
            var max = Cell(point + range);
            if (range > 16f || (max.x - min.x + 1) * (max.y - min.y + 1) > Count)
            {
                for (int i = 0; i < Count; i++) Consider(i);
            }
            else
            {
                for (int z = min.y; z <= max.y; z++)
                    for (int x = min.x; x <= max.x; x++)
                        if (cells.TryGetFirstValue(new int2(x, z), out int i, out var iterator))
                            do { Consider(i); } while (cells.TryGetNextValue(out i, ref iterator));
            }
            return best;

            void Consider(int i)
            {
                if (affiliations[i] != 0 || (attackRange > 0f && math.distancesq(origin, positions[i]) > attackRange * attackRange)) return;
                float distance = math.distancesq(point, positions[i]);
                if (distance >= nearest || history.Contains(handles[i])) return;
                nearest = distance;
                best = handles[i];
            }
        }

        internal void EnsureGrid()
        {
            if (!dirty) return;
            using var measured = GridMarker.Auto();
            cells.Clear();
            allies.Clear();
            // Rotate the first entries in dense cells so the separation budget doesn't always sample the same enemies.
            gridStart = Count > 0 ? (gridStart + 17) % Count : 0;
            new BuildGrid { positions = positions, cells = cells, affiliations = affiliations, allies = allies,
                count = Count, start = gridStart }
                .Schedule().Complete();
            dirty = false;
        }

        public EnemyHandle GetNearestEnemy(Vector3 center, float range)
        {
            if (HostileCount == 0) return default;
            EnsureGrid();
            return Nearest(center, range, 0, positions, handles, affiliations, cells, Count);
        }

        public void QuerySphere(Vector3 center, float radius, List<EnemyHandle> results, bool planar = false)
        {
            results.Clear();
            QuerySphere(center, radius, planar, results, System.Span<EnemyHandle>.Empty);
        }

        internal int QuerySphere(Vector3 center, float radius, System.Span<EnemyHandle> buffer, bool planar = false) =>
            QuerySphere(center, radius, planar, null, buffer);

        private int QuerySphere(Vector3 center, float radius, bool planar, List<EnemyHandle> results,
            System.Span<EnemyHandle> buffer)
        {
            if (!float.IsFinite(radius) || radius < 0f) return 0;
            EnsureGrid();
            float3 point = center;
            float r2 = radius * radius;
            int count = 0;
            if (radius > 32f)
            {
                for (int i = 0; i < Count; i++)
                    if (affiliations[i] == 0 && DistanceSquared(point, positions[i], planar) <= r2)
                    {
                        if (results != null) results.Add(handles[i]);
                        else if (count < buffer.Length) buffer[count++] = handles[i];
                        else return count;
                    }
                return count;
            }
            int2 min = Cell(point - radius), max = Cell(point + radius);
            for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                    if (cells.TryGetFirstValue(new int2(x,z), out int i, out var iterator))
                        do
                        {
                            if (affiliations[i] != 0 || !(DistanceSquared(point, positions[i], planar) <= r2)) continue;
                            if (results != null) results.Add(handles[i]);
                            else if (count < buffer.Length) buffer[count++] = handles[i];
                            else return count;
                        } while (cells.TryGetNextValue(out i, ref iterator));
            return count;
        }

        private static float DistanceSquared(float3 a, float3 b, bool planar) =>
            planar ? math.distancesq(a.xz, b.xz) : math.distancesq(a, b);

        public void Step(float dt, HordeEnvironmentGrid environment, CharacterHealth player, float3 goal,
            bool attack, float allyRange, float aggroRange, ProjectileManager projectiles,
            float3 robotPosition = default, float robotRadius = 0f, float robotAggro = 0f)
        {
            if (Count == 0 || dt <= 0f) return;
            EnsureGrid();
            bool playerAlive = player && player.IsTargetable;
            airborneLandings.Clear();
            burnTicks.Clear();
            attackEvents.Clear();
            using (MotionMarker.Auto())
            {
                new HordeSimulationJob
                {
                    positions = positions, nextPositions = nextPositions, handles = handles, cells = cells, allies = allies.AsArray(),
                    height = environment.groundHeights, terrainNormals = environment.groundNormals, walls = environment.wallFlags, terrainOrigin = environment.origin,
                    obstacleCells = environment.obstacleCells, circleObstacles = environment.circleObstacles,
                    width = environment.width, depth = environment.depth, affiliations = affiliations, count = Count,
                    vertical = verticalVelocities, yaw = yaw, knockback = knockback, states = animStates,
                    timers = animTimers, cooldowns = attackCooldowns, attackTargets = attackTargets,
                    gpu = gpu, attackEvents = attackEvents.AsParallelWriter(),
                    statuses = statuses, burnTicks = burnTicks.AsParallelWriter(),
                    airborneLandings = airborneLandings.AsParallelWriter(),
                    goal = goal, playerAlive = playerAlive, doAttack = attack, dt = dt, maxRadius = MaximumRadius,
                    robotPosition = robotPosition, robotRadius = robotRadius, robotAggro = robotAggro,
                    playerHurtRadius = playerAlive ? player.ContactHurtRadius : 0f, playableMin = playableMin, playableMax = playableMax,
                    tuning = tuning, speciesIds = speciesIds, scales = scales, isEliteFlags = isEliteFlags, ghostAppearances = ghostAppearances, eliteStats = EliteStats,
                    allyRange = allyRange, aggroRange = aggroRange, speedMultipliers = speedMultipliers,
                    climbing = climbing, visibility = isVisible, movementDebt = movementDebt,
                    holdsRangedPosition = holdsRangedPosition,
                    clock = Time.time, canThrottle = visibilityReady && throttleOffscreen, simTick = simTick++
                }.Schedule(Count, 64).Complete();
            }
            (positions, nextPositions) = (nextPositions, positions);
            dirty = true;

            for (int eventIndex = 0; eventIndex < burnTicks.Length; eventIndex++)
            {
                var burn = burnTicks[eventIndex];
                int index = Resolve(burn.target);
                if (index < 0) continue;
                var source = burnSources[index];
                for (int tick = 0; tick < burn.count && Resolve(burn.target) >= 0; tick++)
                {
                    int tier = CombatCritical.RollAbility(source);
                    Damage(burn.target, CombatCritical.Scale(burn.damage, CombatCritical.AbilityMultiplier(source), tier),
                        CombatDamageType.Magic, source, float3.zero, tier, abilityProc: true, countAirborne: false);
                }
            }
            ResolveAirborneLandings();
            for (int eventIndex = 0; eventIndex < attackEvents.Length; eventIndex++)
            {
                var strike = attackEvents[eventIndex];
                int attacker = Resolve(strike.attacker);
                if (attacker < 0) continue;
                int speciesId = speciesIds[attacker];
                var stats = tuning[speciesId];
                var type = species[speciesId].rewards.attackDamageType;
                float reach = stats.range * scales[attacker], hitHeight = stats.hitHeight * scales[attacker];
                var reward = species[speciesId].rewards;
                if (strike.target.generation == 0 && !stats.ranged && !IsElite(attacker)) continue;
                if (stats.ranged)
                {
                    int victim = Resolve(strike.target);
                    bool playerTarget = strike.target.generation == 0 && playerAlive && affiliations[attacker] == 0;
                    if (!playerTarget && victim < 0) continue;
                    float3 targetPoint = playerTarget ? (float3)player.transform.position : positions[victim];
                    bool fired = InRange(targetPoint - positions[attacker], reach, hitHeight) &&
                        projectiles.SpawnThrow(this, attacker, strike.target, playerTarget, reward, levels[attacker], player);
                    holdsRangedPosition[attacker] = fired ? (byte)1 : (byte)0;
                    continue;
                }
                if (strike.target.generation != 0)
                {
                    int victim = Resolve(strike.target);
                    if (victim >= 0 && InRange(positions[victim] - positions[attacker], reach, hitHeight))
                        Damage(strike.target, AttackDamage(attacker), type, null, float3.zero);
                }
                else if (affiliations[attacker] == 0 && playerAlive && InRange((float3)player.transform.position - positions[attacker], reach, hitHeight))
                    player.DealDamage(AttackDamage(attacker), type);
            }
        }

        internal int FindHealTarget(int caster, float radius)
        {
            EnsureGrid();
            float3 center = positions[caster];
            float nearest = radius * radius;
            int target = caster;
            var min = Cell(center - radius);
            var max = Cell(center + radius);
            for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                    if (cells.TryGetFirstValue(new int2(x, z), out int i, out var iterator))
                        do
                        {
                            if (affiliations[i] != affiliations[caster] || currentHPs[i] >= maxHPs[i]) continue;
                            float distance = math.distancesq(center, positions[i]);
                            if (distance >= nearest) continue;
                            nearest = distance;
                            target = i;
                        } while (cells.TryGetNextValue(out i, ref iterator));
            return target;
        }

        internal float3 HitCenter(int index)
        {
            var stats = tuning[speciesIds[index]];
            return positions[index] + new float3(0f, stats.height * scales[index] * .5f, 0f);
        }

        internal float3 ProjectileOrigin(int index)
        {
            var data = species[speciesIds[index]];
            float3 local = data.projectileMuzzle;
            return math.lengthsq(local) > 0f
                ? positions[index] + math.rotate(quaternion.RotateY(yaw[index]), local * scales[index] * data.modelScale)
                : HitCenter(index);
        }

        internal float HitRadius(int index) => tuning[speciesIds[index]].radius * scales[index];

        internal float AttackDamage(int index)
        {
            var status = statuses[index];
            return math.max(0f, damages[index] - (status.weakenTime > 0f ? status.weakenDamage : 0f));
        }

        internal float SkullBiteDamage(EnemyHandle handle, float damage)
        {
            int i = Resolve(handle);
            if (i < 0) return 0f;
            var status = statuses[i];
            return math.max(0f, damage - (status.weakenTime > 0f ? status.weakenDamage : 0f));
        }

        internal int CopyChallengeMarkerTargets(MonsterSpawnZone.ChallengeMarker[] output)
        {
            int count = 0;
            for (int i = 0; i < Count && count < output.Length; i++)
                if (variants[i] == StageEnemyVariant.Challenge)
                    output[count++] = new MonsterSpawnZone.ChallengeMarker { native = handles[i] };
            return count;
        }

        internal bool TryGetChallengeMarkerPosition(EnemyHandle target, out Vector3 point)
        {
            int i = Resolve(target);
            if (i >= 0 && variants[i] == StageEnemyVariant.Challenge)
            {
                float height = tuning[speciesIds[i]].height * scales[i];
                point = positions[i] + math.normalizesafe(gpu[i].matrix.c1.xyz, math.up()) * height + new float3(0f, .42f, 0f);
                return true;
            }
            point = default;
            return false;
        }

        internal bool IsElite(int index) => isEliteFlags[index] != 0;

        internal MonsterRewardData RewardAt(int speciesId) => species[speciesId].rewards;

        internal void Capture(List<MonsterSpawnZone.SavedMonster> records)
        {
            for (int i = 0; i < Count; i++)
                records.Add(new MonsterSpawnZone.SavedMonster
                {
                    prefab = species[speciesIds[i]].prefabName, level = levels[i], summon = summons[i] != 0, kind = affiliations[i] == 0 ? 3 : 4, position = positions[i],
                    speciesId = MonsterSpawnZone.SavedSpeciesId(species[speciesIds[i]].rewards),
                    rotation = Quaternion.Euler(0, math.degrees(yaw[i]), 0), scale = Vector3.one * (scales[i] * tuning[speciesIds[i]].modelScale),
                    directorVariant = variants[i], challengeId = challengeIds[i], nativeGhostAppearance = ghostAppearances[i], isElite = isEliteFlags[i] != 0, unifiedEliteStats = true, health = currentHPs[i], maxHealth = maxHPs[i], hasNativeSpeedMultiplier = true, nativeSpeedMultiplier = speedMultipliers[i],
                    armor = armor[i], resistance = resistance[i], damage = damages[i], cooldown = attackCooldowns[i],
                    clip = animStates[i], phase = animTimers[i]
                });
        }

        internal bool Restore(MonsterSpawnZone.SavedMonster record, HordeSpeciesData data = null)
        {
            if (!data && !string.IsNullOrEmpty(record.speciesId))
            {
                HordeSpeciesData match = null;
                foreach (var entry in species)
                {
                    if (MonsterSpawnZone.SavedSpeciesId(entry.rewards) != record.speciesId) continue;
                    // Several configured variants may share a reward subtype. In this case
                    // the legacy prefab name remains the most specific discriminator.
                    if (match) { match = null; break; }
                    match = entry;
                }
                data = match;
            }
            if (!data)
                foreach (var entry in species)
                    if (entry.prefabName == record.prefab || entry.rewards.name == record.prefab) { data = entry; break; }
            if (!data && record.prefab == "Horde Mushroom") data = Species;
            if (!data) return false;
            float size = record.scale.x > 0 ? record.scale.x / math.max(.01f, data.modelScale) : 1f;
            var variant = record.boss && record.directorVariant == StageEnemyVariant.Normal
                ? StageEnemyVariant.EliteBoss : record.isElite && record.directorVariant == StageEnemyVariant.Normal
                    ? StageEnemyVariant.Elite : record.directorVariant;
            float healthFactor = 1f, damageFactor = 1f;
            if (!record.unifiedEliteStats && variant != StageEnemyVariant.Normal)
            {
                var oldBoss = data.rewards.boss;
                float oldHealth = variant switch
                {
                    StageEnemyVariant.Elite => 3f,
                    StageEnemyVariant.Miniboss => 5f,
                    StageEnemyVariant.PortalBoss => 12f,
                    _ => oldBoss != null ? oldBoss.healthMultiplier : 1f
                };
                float oldDamage = variant switch
                {
                    StageEnemyVariant.Miniboss => 1.25f,
                    StageEnemyVariant.PortalBoss => 1.6f,
                    StageEnemyVariant.EliteBoss => oldBoss != null ? oldBoss.damageMultiplier : 1f,
                    _ => 1f
                };
                size = EliteSize;
                healthFactor = EliteStats / math.max(.01f, oldHealth);
                damageFactor = EliteStats / math.max(.01f, oldDamage);
            }
            var handle = Spawn(record.position, record.kind == 4, data: data, size: size, level: math.max(1, record.level), summon: record.summon,
                speedMultiplier: record.hasNativeSpeedMultiplier ? record.nativeSpeedMultiplier : 1f, variant: variant,
                ghostAppearance: record.nativeGhostAppearance, challengeId: record.challengeId);
            int i = Resolve(handle);
            if (i < 0) return false;
            yaw[i] = math.radians(record.rotation.eulerAngles.y);
            maxHPs[i] = math.max(1f, record.maxHealth * healthFactor);
            currentHPs[i] = math.saturate(record.health / math.max(1f, record.maxHealth)) * maxHPs[i];
            if (currentHPs[i] > 0f && (currentHPs[i] < maxHPs[i] || IsElite(i)))
                TrackBarDamage(handle.index, currentHPs[i] / maxHPs[i]);
            armor[i] = record.armor;
            resistance[i] = record.resistance;
            damages[i] = record.damage * damageFactor;
            attackCooldowns[i] = record.cooldown;
            animStates[i] = record.kind is 3 or 4 ? (byte)record.clip : (byte)0;
            animTimers[i] = record.kind is 3 or 4 ? record.phase : 0f;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DisposeHealthBars();
            if (attackEvents.IsCreated) attackEvents.Dispose();
            if (allies.IsCreated) allies.Dispose();
            if (cells.IsCreated) cells.Dispose();
            if (statuses.IsCreated) statuses.Dispose();
            if (burnTicks.IsCreated) burnTicks.Dispose();
            if (airborneLandings.IsCreated) airborneLandings.Dispose();
            if (generations.IsCreated) generations.Dispose();
            if (denseByHandle.IsCreated) denseByHandle.Dispose();
            if (freeHandles.IsCreated) freeHandles.Dispose();
            if (positions.IsCreated) positions.Dispose();
            if (nextPositions.IsCreated) nextPositions.Dispose();
            if (knockback.IsCreated) knockback.Dispose();
            if (verticalVelocities.IsCreated) verticalVelocities.Dispose();
            if (yaw.IsCreated) yaw.Dispose();
            if (currentHPs.IsCreated) currentHPs.Dispose();
            if (maxHPs.IsCreated) maxHPs.Dispose();
            if (damages.IsCreated) damages.Dispose();
            if (armor.IsCreated) armor.Dispose();
            if (resistance.IsCreated) resistance.Dispose();
            if (attackCooldowns.IsCreated) attackCooldowns.Dispose();
            if (animTimers.IsCreated) animTimers.Dispose();
            if (animStates.IsCreated) animStates.Dispose();
            if (affiliations.IsCreated) affiliations.Dispose();
            if (handles.IsCreated) handles.Dispose();
            if (attackTargets.IsCreated) attackTargets.Dispose();
            if (gpu.IsCreated) gpu.Dispose();
            if (skullDeathPose.IsCreated) skullDeathPose.Dispose();
            contactWarnings?.Dispose();
            if (renderers != null)
                foreach (var batch in renderers) batch?.Dispose();
            if (renderScratch.IsCreated) renderScratch.Dispose();
            if (tuning.IsCreated) tuning.Dispose();
            if (speciesIds.IsCreated) speciesIds.Dispose();
            if (scales.IsCreated) scales.Dispose();
            if (levels.IsCreated) levels.Dispose();
            if (summons.IsCreated) summons.Dispose();
            if (variants.IsCreated) variants.Dispose();
            if (isEliteFlags.IsCreated) isEliteFlags.Dispose();
            if (ghostAppearances.IsCreated) ghostAppearances.Dispose();
            if (challengeIds.IsCreated) challengeIds.Dispose();
            if (speciesActiveCounts.IsCreated) speciesActiveCounts.Dispose();
            if (speedMultipliers.IsCreated) speedMultipliers.Dispose();
            if (climbing.IsCreated) climbing.Dispose();
            if (holdsRangedPosition.IsCreated) holdsRangedPosition.Dispose();
            DisposeVisibility();
        }

        internal static int2 Cell(float3 position) => (int2)math.floor(position.xz / GridSize);

        private struct AttackEvent { public EnemyHandle attacker, target; }

        [BurstCompile]
        private struct BuildGrid : IJob
        {
            [ReadOnly] public NativeArray<float3> positions;
            [ReadOnly] public NativeArray<byte> affiliations;
            public NativeParallelMultiHashMap<int2, int> cells;
            public NativeList<int> allies;
            public int count, start;

            public void Execute()
            {
                int i = start;
                for (int visited = 0; visited < count; visited++)
                {
                    cells.Add(Cell(positions[i]), i);
                    if (affiliations[i] != 0) allies.AddNoResize(i);
                    if (++i == count) i = 0;
                }
            }
        }

        private static EnemyHandle Nearest(float3 center, float range, byte side, NativeArray<float3> positions,
            NativeArray<EnemyHandle> handles, NativeArray<byte> affiliations, NativeParallelMultiHashMap<int2,int> cells, int count)
        {
            float best = range > 0f ? range * range : float.PositiveInfinity;
            int result = -1;
            if (range <= 0f || range > 64f)
            {
                // An unlimited search usually finds a nearby target without a full pass.
                if (range <= 0f)
                {
                    int local = FindInGrid(center, 4f, side, positions, affiliations, cells);
                    if (local >= 0) return handles[local];
                }
                for (int i = 0; i < count; i++)
                {
                    float distance = math.distancesq(positions[i], center);
                    if (affiliations[i] != side || distance >= best) continue;
                    best = distance;
                    result = i;
                }
            }
            else result = FindInGrid(center, range, side, positions, affiliations, cells);
            return result < 0 ? default : handles[result];
        }

        internal TargetSearch SearchTargets(float3 center, float range)
        {
            EnsureGrid();
            return new TargetSearch(center, range, 0, cells, affiliations);
        }

        // Visit only each newly exposed square perimeter. All later cells are at least
        // the distance to the nearest edge of the completed square.
        internal struct TargetSearch
        {
            private readonly float3 center;
            private readonly float rangeSquared;
            private readonly int2 origin;
            private readonly byte side;
            private readonly NativeParallelMultiHashMap<int2, int> cells;
            private readonly NativeArray<byte> affiliations;
            private NativeParallelMultiHashMapIterator<int2> iterator;
            private int ring, offset;
            private bool inCell;

            internal TargetSearch(float3 center, float range, byte side,
                NativeParallelMultiHashMap<int2, int> cells, NativeArray<byte> affiliations)
            {
                this = default;
                this.center = center;
                rangeSquared = range * range;
                origin = Cell(center);
                this.side = side;
                this.cells = cells;
                this.affiliations = affiliations;
            }

            internal bool Next(float bestSquared, out int index)
            {
                bestSquared = math.min(bestSquared, rangeSquared);
                while (true)
                {
                    while (inCell)
                    {
                        inCell = cells.TryGetNextValue(out index, ref iterator);
                        if (inCell && affiliations[index] == side) return true;
                    }

                    if (offset == (ring == 0 ? 1 : 8 * ring))
                    {
                        ring++;
                        offset = 0;
                    }
                    if (offset == 0 && ring != 0)
                    {
                        float2 lower = center.xz - (float2)(origin - ring + 1) * GridSize;
                        float2 upper = (float2)(origin + ring) * GridSize - center.xz;
                        float edge = math.cmin(math.min(lower, upper));
                        if (edge * edge > bestSquared) break;
                    }

                    int2 key = origin;
                    if (ring != 0)
                    {
                        int edge = offset / (2 * ring), along = offset % (2 * ring);
                        key += edge switch
                        {
                            0 => new int2(-ring + along, -ring),
                            1 => new int2(ring, -ring + along),
                            2 => new int2(ring - along, ring),
                            _ => new int2(-ring, ring - along)
                        };
                    }
                    offset++;
                    inCell = cells.TryGetFirstValue(key, out index, out iterator);
                    if (inCell && affiliations[index] == side) return true;
                }
                index = -1;
                return false;
            }
        }

        private static int FindInGrid(float3 center, float range, byte side, NativeArray<float3> positions,
            NativeArray<byte> affiliations, NativeParallelMultiHashMap<int2,int> cells)
        {
            int result = -1;
            float best = range * range;
            var search = new TargetSearch(center, range, side, cells, affiliations);
            while (search.Next(best, out int i))
            {
                float distance = math.distancesq(center, positions[i]);
                if (distance > best) continue;
                best = distance;
                result = i;
            }
            return result;
        }

        private static bool InRange(float3 offset, float range, float height) =>
            math.abs(offset.y) <= height && math.lengthsq(offset.xz) <= range * range;

        internal static HordeGpuInstance Pose(float3 p, float angle, float frame, bool ally, float scale = 1f,
            bool elite = false, float3 normal = default, byte ghostAppearance = 0)
        {
            quaternion rotation = quaternion.RotateY(angle);
            if (normal.y is >= .5f and < .9999f)
            {
                var tilt = math.normalize(new quaternion(normal.z, 0f, -normal.x, 1f + normal.y));
                rotation = math.mul(tilt, rotation);
            }
            return new HordeGpuInstance
            {
                matrix = float4x4.TRS(p, rotation, new float3(scale)),
                // The last lane stores 0 for normal, 1 for Elite, and 2–6 for ghost colors.
                pose = new float4(frame, ally ? 1f : 0f, 0f, ghostAppearance > 0 ? ghostAppearance + 1 : elite ? 1f : 0f)
            };
        }

        [BurstCompile]
        private struct HordeSimulationJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> positions;
            [ReadOnly] public NativeArray<EnemyHandle> handles;
            [ReadOnly] public NativeArray<float> height;
            [ReadOnly] public NativeArray<float3> terrainNormals;
            [ReadOnly] public NativeArray<byte> affiliations, walls;
            [ReadOnly] public NativeArray<int> allies;
            [ReadOnly] public NativeParallelMultiHashMap<int2,int> cells;
            [WriteOnly] public NativeArray<float3> nextPositions;
            [WriteOnly] public NativeArray<HordeGpuInstance> gpu;
            public NativeArray<float3> knockback;
            public NativeArray<float> vertical, yaw, timers, cooldowns;
            public NativeArray<byte> states;
            public NativeArray<EnemyHandle> attackTargets;
            public NativeList<AttackEvent>.ParallelWriter attackEvents;
            public NativeList<BurnTicks>.ParallelWriter burnTicks;
            public NativeList<EnemyHandle>.ParallelWriter airborneLandings;
            public NativeArray<Status> statuses;
            [ReadOnly] public NativeArray<SpeciesParams> tuning;
            [ReadOnly] public NativeArray<int> speciesIds;
            [ReadOnly] public NativeArray<float> scales;
            [ReadOnly] public NativeArray<float> speedMultipliers;
            [ReadOnly] public NativeArray<byte> isEliteFlags, ghostAppearances;
            [ReadOnly] public NativeArray<byte> visibility, holdsRangedPosition;
            public NativeArray<float> movementDebt;
            public NativeArray<byte> climbing;
            public int count, width, depth, simTick;
            public bool canThrottle;
            public float clock;
            public float2 terrainOrigin, playableMin, playableMax;
            public float3 goal, robotPosition;
            public float robotRadius, robotAggro;
            public bool playerAlive, doAttack;
            public float dt, allyRange, aggroRange, maxRadius, eliteStats, playerHurtRadius;

            private static void KeepOutsideTarget(ref float3 next, float3 previous, float bodyHeight, float radius, int id,
                float3 goal, float targetRadius, float targetHeight, float stopScale = .85f)
            {
                float stop = stopScale * (targetRadius + radius);
                float2 relative = next.xz - goal.xz;
                float distanceSq = math.lengthsq(relative);
                if (distanceSq >= stop * stop || next.y >= goal.y + targetHeight ||
                    next.y + bodyHeight <= goal.y) return;

                // Pick a stable outward direction even when the player spawns inside a pack.
                float2 away = math.normalizesafe(relative);
                if (distanceSq < .000001f)
                {
                    float angle = id * 2.39996323f;
                    away = math.normalizesafe(previous.xz - goal.xz, new float2(math.cos(angle), math.sin(angle)));
                }
                next.xz = goal.xz + away * stop;
            }

            [ReadOnly] public NativeArray<ushort> obstacleCells;
            [ReadOnly] public NativeArray<float4> circleObstacles;

            private float3 ModelNormal(float3 point, bool flies)
            {
                if (flies) return math.up();
                int cell = HordeEnvironmentGrid.Cell(point, terrainOrigin, width, depth);
                return cell >= 0 && math.abs(point.y - height[cell]) <= .45f ? terrainNormals[cell] : math.up();
            }

            public void Execute(int i)
            {
                float3 point = positions[i];
                var stats = tuning[speciesIds[i]];
                stats.speed *= speedMultipliers[i];
                bool elite = isEliteFlags[i] != 0;
                if (elite && !stats.skull)
                {
                    stats.speed *= eliteStats;
                    stats.climb *= eliteStats;
                    stats.attackDuration /= eliteStats;
                    stats.attackDelay /= eliteStats;
                }
                var status = statuses[i];
                if (status.slowTime > 0f)
                {
                    status.slowTime -= dt;
                    stats.speed *= status.slowMultiplier;
                }
                int ticks = status.burn.Advance(dt);
                if (ticks > 0)
                    burnTicks.AddNoResize(new BurnTicks { target = handles[i], count = ticks, damage = status.burn.damage });
                status.shockTime = math.max(0f, status.shockTime - dt);
                status.hitFlash = math.max(0f, status.hitFlash - dt);
                bool stunned = status.stunTime > 0f;
                status.stunTime = math.max(0f, status.stunTime - dt);
                status.weakenTime = math.max(0f, status.weakenTime - dt);
                float size = scales[i];
                if (status.airDuration > 0f)
                {
                    status.airElapsed = math.min(status.airDuration, status.airElapsed + dt);
                    float t = status.airElapsed / status.airDuration;
                    point.y = status.airBaseY + 4f * status.airHeight * t * (1f - t);
                    if (t >= 1f)
                    {
                        status.airDuration = 0f;
                        status.airCooldown = status.airCooldownOnLanding;
                        airborneLandings.AddNoResize(handles[i]);
                    }
                    statuses[i] = status;
                    states[i] = climbing[i] = 0;
                    movementDebt[i] = vertical[i] = 0f;
                    knockback[i] = float3.zero;
                    nextPositions[i] = point;
                    gpu[i] = Pose(point, yaw[i], 0f, affiliations[i] != 0, size * stats.modelScale, elite,
                        math.up(), ghostAppearances[i]);
                    return;
                }
                status.airCooldown = math.max(0f, status.airCooldown - dt);
                statuses[i] = status;
                if (stats.skull)
                {
                    bool taunted = robotRadius > 0f && RobotInAggroRange(point, robotPosition, robotAggro);
                    float2 skullOffset = (taunted ? robotPosition : goal).xz - point.xz;
                    float distance = math.length(skullOffset);
                    bool canChase = !stunned && (taunted || playerAlive);
                    if (canChase && distance > .1f)
                    {
                        yaw[i] = math.atan2(skullOffset.x, skullOffset.y);
                        point.xz = math.clamp(point.xz + math.normalizesafe(skullOffset) *
                            math.min(stats.speed * dt, math.max(0f, distance - stats.range * .85f)), playableMin, playableMax);
                        int cell = HordeEnvironmentGrid.Cell(point, terrainOrigin, width, depth);
                        if (cell >= 0 && math.isfinite(height[cell]))
                            point.y = point.y + math.clamp(height[cell] + .45f - point.y, -dt * math.max(6f, stats.speed), dt * math.max(6f, stats.speed));
                    }
                    nextPositions[i] = point;
                    gpu[i] = SkullPose(point, yaw[i], clock, handles[i].index, stats.modelScale * size, status.hitFlash,
                        canChase && distance > stats.range);
                    return;
                }
                if (stunned)
                {
                    states[i] = climbing[i] = 0;
                    knockback[i] = float3.zero;
                    movementDebt[i] = 0f;
                    nextPositions[i] = point;
                    var frozen = Pose(point, yaw[i], 0f, affiliations[i] != 0, size * stats.modelScale, elite,
                        ModelNormal(point, stats.flies), ghostAppearances[i]);
                    frozen.pose.z = 1f;
                    gpu[i] = frozen;
                    return;
                }
                float bodyHeight = stats.height * size, radius = stats.radius * size;
                float3 target = goal;
                bool ally = affiliations[i] != 0;
                int chosen = -1;
                if (ally)
                {
                    float search = allyRange > 0f ? math.min(allyRange, 5f) : 5f;
                    chosen = FindInGrid(point, search, 0, positions, affiliations, cells);
                    if (chosen < 0 && (allyRange <= 0 || allyRange > 5f))
                    {
                        float best = allyRange > 0f ? allyRange * allyRange : float.PositiveInfinity;
                        for (int j = 0; j < count; j++)
                        {
                            float d = math.distancesq(point, positions[j]);
                            if (affiliations[j] != 0 || d >= best) continue;
                            best = d; chosen = j;
                        }
                    }
                }
                else
                {
                    float best = playerAlive ? math.distancesq(point, goal) : float.PositiveInfinity;
                    if (aggroRange > 0f) best = math.min(best, aggroRange * aggroRange);
                    for (int j = 0; j < allies.Length; j++)
                    {
                        int candidate = allies[j];
                        float d = math.distancesq(point, positions[candidate]);
                        if (d >= best) continue;
                        best = d; chosen = candidate;
                    }
                }
                bool targetsRobot = !ally && robotRadius > 0f && RobotInAggroRange(point, robotPosition, robotAggro);
                if (targetsRobot) target = robotPosition;
                else if (chosen >= 0) target = positions[chosen];

                float3 offset = target - point;
                bool slam = elite && !ally && !stats.ranged && !stats.flies &&
                    !targetsRobot && (states[i] == 1 ? attackTargets[i].generation == 0 : chosen < 0 && playerAlive);
                float hitAt = slam ? EliteSlamHitTime(stats.attackDuration, stats.hitMoment) : stats.attackDuration * stats.hitMoment;
                if (slam) stats.attackDuration = math.max(stats.attackDuration, hitAt + .12f);
                bool canStrike = doAttack && !targetsRobot && (chosen >= 0 || ((elite || stats.ranged) && !ally && playerAlive));
                if (targetsRobot && states[i] == 1)
                {
                    states[i] = 0;
                    timers[i] = 0f;
                    attackTargets[i] = default;
                }
                float timer = timers[i];
                byte state = states[i];
                cooldowns[i] = math.max(0f, cooldowns[i] - dt);
                if (state == 1)
                {
                    if (timer < hitAt && timer + dt >= hitAt)
                        attackEvents.AddNoResize(new AttackEvent { attacker = handles[i], target = attackTargets[i] });
                    timer += dt;
                    if (timer >= stats.attackDuration) { state = 0; timer = 0; cooldowns[i] = stats.attackDelay; }
                }
                else if (canStrike && cooldowns[i] <= 0f && InRange(offset, stats.range * size, stats.hitHeight * size))
                {
                    state = 1; timer = 0f;
                    attackTargets[i] = chosen < 0 ? default : handles[chosen];
                    if (hitAt <= 0f)
                        attackEvents.AddNoResize(new AttackEvent { attacker = handles[i], target = attackTargets[i] });
                }
                else timer += dt;
                states[i] = state;
                timers[i] = timer;

                bool distant = canThrottle && !ally && state == 0 &&
                    visibility[i] == 0 && math.distancesq(point.xz, goal.xz) > 25f * 25f &&
                    math.lengthsq(offset.xz) > (stats.range * size + 2f) * (stats.range * size + 2f);
                float elapsedMovement = movementDebt[i] + dt;
                if (distant && ((uint)handles[i].index + (uint)simTick) % 3u != 0)
                {
                    movementDebt[i] = elapsedMovement;
                    nextPositions[i] = point;
                    return;
                }
                movementDebt[i] = 0f;
                float moveDt = math.min(.15f, elapsedMovement);
                climbing[i] = 0;

                float distanceToTarget = math.length(offset.xz);
                float2 dir = distanceToTarget > .0001f ? offset.xz / distanceToTarget : float2.zero;
                if (distanceToTarget > .0001f) yaw[i] = math.atan2(dir.x, dir.y);

                float3 impulse = knockback[i];
                knockback[i] = impulse * math.max(0f, 1f - moveDt * 8f);
                bool rooted = state == 1 && (!stats.golem || stats.attackDuration - timer <= 1f);
                // Move closer after a blocked shot so a wall cannot lock the shooter in place.
                float walkDistance = distanceToTarget;
                if (stats.ranged && holdsRangedPosition[i] != 0 && !targetsRobot && (chosen >= 0 || (!ally && playerAlive)) &&
                    math.abs(offset.y) <= math.min(stats.hitHeight * size, 3f))
                    walkDistance = math.max(0f, walkDistance - stats.range * size * .82f);
                float3 next = point;
                if (!stats.flies)
                {
                    int original = HordeEnvironmentGrid.Cell(point, terrainOrigin, width, depth);
                    float ground = original >= 0 ? height[original] : float.NaN;
                    byte wall = original >= 0 ? walls[original] : (byte)0;
                    float ceiling = ground + stats.maxStackHeight;
                    bool wallAhead = (dir.x < -.35f && (wall & 1) != 0) || (dir.x > .35f && (wall & 2) != 0) ||
                        (dir.y < -.35f && (wall & 4) != 0) || (dir.y > .35f && (wall & 8) != 0);
                    float2 tangent = new(-dir.y, dir.x);
                    float2 separation = float2.zero;
                    float sideLoad = 0f, blocking = 0f, support = float.NegativeInfinity;
                    int frontCount = 0;
                    float maxReach = (radius + maxRadius) * 1.05f;
                    int2 cell = Cell(point);
                    int actorId = handles[i].index;

                    int remaining = MaxSeparationNeighbors;
                    float maxReachSq = maxReach * maxReach;
                    int firstCell = (int)(((uint)simTick + (uint)actorId) % 9);
                    for (int cellOffset = 0; !distant && cellOffset < 9 && remaining > 0; cellOffset++)
                    {
                        int sample = firstCell + cellOffset;
                        if (sample >= 9) sample -= 9;
                        var neighborCell = cell + new int2(sample % 3 - 1, sample / 3 - 1);
                        if (!cells.TryGetFirstValue(neighborCell, out int other, out var iterator)) continue;
                        do
                        {
                            // Count rejected candidates too, so stacked or out-of-range bodies can't cause a long scan.
                            remaining--;
                            if (other == i) continue;
                            float3 delta = positions[other] - point;
                            float d2 = math.lengthsq(delta.xz);
                            if (d2 > maxReachSq || delta.y >= bodyHeight) continue;
                            var neighbor = tuning[speciesIds[other]];
                            if (neighbor.flies) continue;
                            float neighborSize = scales[other];
                            float reach = radius + neighbor.radius * neighborSize;
                            float reachSq = reach * reach;
                            if (d2 > reachSq * (1.05f * 1.05f)) continue;
                            float top = positions[other].y + neighbor.height * neighborSize;

                            if (wall != 0 && d2 <= reachSq * (.65f * .65f) &&
                                point.y >= top - .16f && top <= ceiling)
                                support = math.max(support, top);

                            float overlapY = math.min(point.y + bodyHeight, top) - math.max(point.y, positions[other].y);
                            if (overlapY <= .12f) continue;
                            float distance = math.sqrt(d2);
                            float2 normal;
                            if (distance > .0001f) normal = delta.xz / distance;
                            else
                            {
                                // The pair receives equal and opposite pushes even when spawned at exactly the same XZ.
                                int otherId = handles[other].index;
                                float2 axis = ((actorId ^ otherId) & 1) == 0 ? new float2(1f, 0f) : new float2(0f, 1f);
                                normal = actorId < otherId ? axis : -axis;
                            }
                            float penetration = math.max(0f, reach - distance);
                            separation -= normal * penetration;
                            float ahead = math.dot(dir, normal);
                            float side = math.dot(tangent, normal);
                            sideLoad += side * (penetration + .15f * reach);
                            if (ahead > .55f)
                                blocking = math.max(blocking, math.saturate(.55f + penetration / reach));
                            if (ahead > .72f && delta.y <= .3f) frontCount++;
                        } while (remaining > 0 && cells.TryGetNextValue(out other, ref iterator));
                    }

                    bool bottlenecked = wallAhead || (wall != 0 && frontCount >= 2);
                    bool swarmClimb = !rooted && bottlenecked && frontCount > 0 &&
                        distanceToTarget > .08f && point.y < ceiling - .001f;
                    float flank = math.abs(sideLoad) > .08f ? -math.sign(sideLoad) : (actorId & 1) == 0 ? 1f : -1f;
                    if (wallAhead) blocking = 0f;
                    float2 steer = dir * (1f - .55f * blocking) + tangent * (flank * blocking * .85f);
                    float2 walk = rooted ? float2.zero : steer * math.min(stats.speed * moveDt, walkDistance);
                    float2 push = separation * stats.separationStrength;
                    float pushLimit = math.max(3f, stats.speed * 1.8f);
                    float pushLengthSq = math.lengthsq(push);
                    if (pushLengthSq > pushLimit * pushLimit) push *= pushLimit * math.rsqrt(pushLengthSq);
                    float2 step = walk + (push + impulse.xz) * moveDt;
                    next.xz += step;
                    if (!ally && playerAlive) KeepOutsideTarget(ref next, point, bodyHeight, radius, actorId,
                        goal, playerHurtRadius, CharacterHealth.ContactBodyHeight);
                    if (!ally && robotRadius > 0f) KeepOutsideTarget(ref next, point, bodyHeight, radius, actorId,
                        robotPosition, robotRadius, CharacterHealth.ContactBodyHeight);
                    next.xz = math.clamp(next.xz, playableMin, playableMax);

                    int prospective = HordeEnvironmentGrid.Cell(next, terrainOrigin, width, depth);
                    if (prospective >= 0 && obstacleCells[prospective] != 0)
                    {
                        float4 obstacle = circleObstacles[obstacleCells[prospective] - 1];
                        KeepOutsideTarget(ref next, point, bodyHeight, radius, actorId,
                            obstacle.xyz, obstacle.w, 1.6f, 1f);
                        next.xz = math.clamp(next.xz, playableMin, playableMax);
                        prospective = HordeEnvironmentGrid.Cell(next, terrainOrigin, width, depth);
                    }
                    float floor = prospective >= 0 ? height[prospective] : float.NaN;
                    bool wallClimb = math.isfinite(floor) && floor > point.y + .35f &&
                        (original < 0 || wall != 0 || prospective != original);
                    if (wallClimb)
                    {
                        climbing[i] = 1;
                        next.y = math.min(floor, point.y + stats.climb * moveDt);
                        vertical[i] = 0f;
                        if (next.y < floor)
                        {
                            // Project the attempted motion onto the first wall plane.
                            float3 side = new(next.x, point.y, point.z);
                            int sideCell = HordeEnvironmentGrid.Cell(side, terrainOrigin, width, depth);
                            if (sideCell < 0 || height[sideCell] > point.y + .35f) next.x = point.x;
                            side = new float3(point.x, point.y, next.z);
                            sideCell = HordeEnvironmentGrid.Cell(side, terrainOrigin, width, depth);
                            if (sideCell < 0 || height[sideCell] > point.y + .35f) next.z = point.z;
                            if (next.x != point.x && next.z != point.z) next.x = point.x;
                        }
                    }
                    else if (swarmClimb)
                    {
                        climbing[i] = 2;
                        if (!math.isfinite(floor)) next.xz = point.xz;
                        else ceiling = math.min(ceiling, floor + stats.maxStackHeight);
                        next.y = math.max(point.y, math.min(ceiling, point.y + stats.climb * moveDt));
                        vertical[i] = 0f;
                    }
                    else
                    {
                        if (!math.isfinite(floor))
                        {
                            next.xz = point.xz;
                            floor = math.isfinite(ground) ? ground : point.y;
                        }
                        vertical[i] = math.max(-35f, vertical[i] - 30f * moveDt);
                        next.y += vertical[i] * moveDt;
                        float landing = math.max(floor, math.min(support, floor + stats.maxStackHeight));
                        if (next.y <= landing) { next.y = landing; vertical[i] = 0f; }
                    }
                }
                if (stats.flies)
                {
                    float3 flight = offset + new float3(0f, .25f, 0f);
                    next = point + math.normalizesafe(flight) * math.min(stats.speed * moveDt, math.length(flight));
                    if (!ally && playerAlive) KeepOutsideTarget(ref next, point, bodyHeight, radius, handles[i].index,
                        goal, playerHurtRadius, CharacterHealth.ContactBodyHeight);
                    if (!ally && robotRadius > 0f) KeepOutsideTarget(ref next, point, bodyHeight, radius, handles[i].index,
                        robotPosition, robotRadius, CharacterHealth.ContactBodyHeight);
                    next.xz = math.clamp(next.xz, playableMin, playableMax);
                }
                nextPositions[i] = next;
                int frame = state == 1 && stats.attackFrames > 0
                    ? stats.moveFrames + math.min(stats.attackFrames - 1, (int)(timer / stats.attackDuration * stats.attackFrames))
                    : (int)(math.frac(timer / math.max(.01f, stats.moveDuration) + handles[i].index * .6180339f) * stats.moveFrames);
                gpu[i] = Pose(next, yaw[i], frame, ally, size * stats.modelScale, elite, ModelNormal(next, stats.flies), ghostAppearances[i]);
            }
        }
    }
}
