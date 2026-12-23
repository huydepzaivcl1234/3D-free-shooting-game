using System;
using System.Collections.Generic;
using MiningSimulator.Ores;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GameData.Player.Script
{
    internal sealed class HomingRocketSystem : IDisposable
    {
        private const int Capacity = 512;
        private const int TrailSamples = 4;
        private readonly RocketWeaponData weapon;
        private readonly PlayerStats stats;
        private readonly GameObject source;
        private readonly List<EnemyHandle> enemies = new(NativeHordeRuntime.DefaultCapacity);
        private readonly Target[] candidates = new Target[Capacity];
        private readonly Target[] bossTargets = new Target[128];
        private readonly Target[] locks = new Target[Capacity];
        private readonly HordeIndirectBatch bodies, effects;
        private NativeArray<Flight> flights = new(Capacity, Allocator.Persistent);
        private NativeArray<HordeGpuInstance> modelGpu = new(Capacity, Allocator.Persistent);
        private NativeArray<HordeGpuInstance> effectGpu = new(Capacity * TrailSamples, Allocator.Persistent);
        private readonly float3[] trail = new float3[Capacity * TrailSamples];
        private int live, pending, nextTarget, candidateCount, bossCount;
        private float ready, nextLaunch;
        private float salvoDamage, salvoSpeed, salvoSize, salvoTurn, salvoCrit, salvoCritMultiplier;
        private NativeHordeRuntime runtime;

        private struct Target
        {
            public EnemyHandle handle;
            public CharacterHealth boss;
            public uint lease;
            public float distance;
            public float3 point;
        }

        private struct Flight
        {
            public float3 point, previous, direction, aim;
            public float age, boostEnd, climbHeight, speed, turn, radius, blast, damage, crit, critMultiplier;
        }


        public HomingRocketSystem(RocketWeaponData data, PlayerStats player, GameObject owner)
        {
            weapon = data;
            stats = player;
            source = owner;
            if (weapon.mesh) bodies = new HordeIndirectBatch(weapon.mesh, Capacity, weapon.albedo, Color.white);
            var shader = Resources.Load<Shader>("HordeRocketEffects");
            if (!shader || !shader.isSupported) return;
            var quad = new Mesh
            {
                name = "Rocket exhaust",
                vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            quad.UploadMeshData(true);
            effects = new HordeIndirectBatch(quad, Capacity * TrailSamples, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        public void Tick(NativeHordeRuntime native, Vector3 position, float playerRangeMultiplier, float attackSpeedMultiplier, float dt)
        {
            if (native != runtime)
            {
                Clear();
                runtime = native;
            }
            float speedScale = SpeedMultiplier;
            float sizeScale = SizeMultiplier;
            float attackRange = weapon.baseScanRadius * playerRangeMultiplier * math.sqrt(speedScale * sizeScale);
            float now = Time.time;
            if (pending == 0 && now < ready && live == 0) return;
            CacheBosses();
            if (pending == 0 && now >= ready)
                StartSalvo(native, position, attackRange, attackSpeedMultiplier, now);
            while (pending > 0 && live < Capacity && now >= nextLaunch)
            {
                Launch(native, position, attackRange);
                nextLaunch += weapon.staggerSeconds;
                pending--;
            }
            if (live == 0) return;
            var world = native ? native.Enemies : null;
            for (int i = 0; i < live;)
            {
                var flight = flights[i];
                if (!TryAim(native, locks[i], out flight.aim))
                {
                    locks[i] = Nearest(native, position, flight.point, attackRange, out flight.aim);
                    if (!TryAim(native, locks[i], out flight.aim))
                    {
                        Remove(i);
                        continue;
                    }
                }

                if (flight.point.y < flight.climbHeight)
                    flight.aim = flight.point + new float3(0f, flight.climbHeight - flight.point.y + .2f, 0f);
                else flight.climbHeight = float.NegativeInfinity;
                flights[i++] = flight;
            }
            if (live == 0) return;
            new AdvanceFlights { flights = flights, step = dt, launchSpeed = weapon.launchSpeed }.Run(live);
            for (int i = 0; i < live;)
            {
                var shot = flights[i];
                float3 impact = shot.point;
                bool hit = FindGround(native, shot, ref impact);
                if (TryImpact(world, shot.previous, impact, shot.radius, out var contact))
                {
                    Detonate(world, shot, contact);
                    Remove(i);
                    continue;
                }
                if (shot.age >= weapon.lifetime + 2f)
                {
                    Remove(i);
                    continue;
                }
                // A map height cell can contain the launch position beside a tall prop.
                // Do not rewind a strictly vertical recovery step below that cell's top.
                bool risingInPlace = math.isfinite(shot.climbHeight) && shot.point.y > shot.previous.y &&
                    math.all(shot.point.xz == shot.previous.xz);
                if (hit && !risingInPlace)
                {
                    // Climb the lip we just swept instead of exploding before reaching the lock.
                    float floor = native ? native.RocketGround(impact) : 0f;
                    shot.point = shot.previous;
                    shot.climbHeight = math.max(shot.point.y + .65f, math.select(0f, floor, math.isfinite(floor)) + 1f);
                    shot.direction = math.up();
                    shot.boostEnd = 0f;
                    flights[i++] = shot;
                    continue;
                }
                int offset = i * TrailSamples;
                if (math.distancesq(shot.point, trail[offset]) >= .13f)
                {
                    for (int p = TrailSamples - 1; p > 0; p--) trail[offset + p] = trail[offset + p - 1];
                    trail[offset] = shot.previous;
                }
                i++;
            }
        }

        internal float SpeedMultiplier =>
            (1f + stats.UpgradeBonus(SurvivorUpgradeId.RocketSpeed) * .01f) * stats.GunBulletSpeedMultiplier;
        internal float SizeMultiplier =>
            (1f + stats.UpgradeBonus(SurvivorUpgradeId.RocketSize) * .01f) * stats.WeaponSizeMultiplier;

        private void StartSalvo(NativeHordeRuntime native, float3 center, float attackRange, float attackSpeedMultiplier, float now)
        {
            candidateCount = 0;
            int limit = Mathf.Clamp(weapon.baseProjectileCount + weapon.bonusProjectileCount +
                Mathf.FloorToInt(stats.UpgradeBonus(SurvivorUpgradeId.RocketCount)) + stats.BonusProjectileCount, 1, Capacity);
            float rangeSquared = attackRange * attackRange;
            for (int i = 0; i < bossCount; i++)
            {
                var target = bossTargets[i];
                target.distance = math.distancesq((float3)target.boss.transform.position, center);
                if (target.distance <= rangeSquared) InsertTarget(target, limit);
            }
            var world = native ? native.Enemies : null;
            if (world != null && world.HostileCount > 0)
            {
                int skull = world.ActiveSkullIndex;
                if (skull >= 0)
                {
                    float gap = world.SkullBodyDistanceSquared(skull, center);
                    if (gap <= rangeSquared) InsertTarget(new Target { handle = world.handles[skull], distance = gap }, limit);
                }
                var search = world.SearchTargets(center, attackRange);
                while (search.Next(candidateCount == limit ? candidates[limit - 1].distance : rangeSquared, out int i))
                {
                    if (i == skull) continue;
                    float distance = math.distancesq(world.positions[i], center);
                    if (distance > rangeSquared) continue;
                    InsertTarget(new Target { handle = world.handles[i], distance = distance }, limit);
                }
            }
            if (candidateCount == 0)
            {
                ready = now + .10f;
                return;
            }
            pending = limit;
            nextTarget = 0;
            nextLaunch = now;
            ready = now + Mathf.Max(weapon.staggerSeconds * pending, weapon.interval / Mathf.Max(.01f, attackSpeedMultiplier));
            salvoDamage = stats.CalculateSurvivorDamage(weapon.damage + stats.UpgradeBonus(SurvivorUpgradeId.RocketDamage));
            float speedScale = SpeedMultiplier;
            salvoSpeed = weapon.speed * speedScale;
            salvoTurn = weapon.turnRate * math.sqrt(speedScale);
            salvoSize = weapon.blastRadius * SizeMultiplier;
            salvoCrit = stats.CriticalChance + stats.UpgradeBonus(SurvivorUpgradeId.RocketCritChance) * .01f;
            salvoCritMultiplier = stats.CriticalMultiplier + 2f * stats.UpgradeBonus(SurvivorUpgradeId.RocketCritDamage) * .01f;
        }

        private void InsertTarget(Target target, int limit)
        {
            int index = math.min(candidateCount, limit - 1);
            if (candidateCount == limit && target.distance >= candidates[index].distance) return;
            while (index > 0 && target.distance < candidates[index - 1].distance)
            {
                candidates[index] = candidates[index - 1];
                index--;
            }
            candidates[index] = target;
            candidateCount = math.min(candidateCount + 1, limit);
        }

        private void Launch(NativeHordeRuntime native, float3 center, float attackRange)
        {
            int sequence = nextTarget++;
            var target = candidates[sequence % candidateCount];
            float3 origin = center + new float3(0f, 1.1f, 0f);
            if (!InRange(native, target, center, attackRange) || !TryAim(native, target, out var aim))
            {
                target = Nearest(native, center, origin, attackRange, out aim);
                if (!TryAim(native, target, out aim)) return;
            }
            float2 flat = math.normalizesafe((aim - origin).xz, new float2(0, 1));
            float fan = sequence == 0 ? 0f : ((sequence & 1) == 1 ? -1f : 1f) * math.min(.66f, .16f * ((sequence + 1) / 2));
            math.sincos(fan, out float sin, out float cos);
            float3 launch = math.normalize(new float3(flat.x * cos + flat.y * sin, .92f, flat.y * cos - flat.x * sin));
            origin.xz += new float2(flat.y, -flat.x) * (.20f * math.sign(fan));
            flights[live] = new Flight
            {
                point = origin, previous = origin, direction = launch, aim = aim,
                boostEnd = math.min(weapon.boostSeconds, math.distance(origin, aim) * .45f / math.max(.1f, weapon.launchSpeed)),
                climbHeight = float.NegativeInfinity,
                speed = salvoSpeed, turn = salvoTurn, blast = salvoSize, radius = weapon.impactRadius,
                damage = salvoDamage, crit = salvoCrit, critMultiplier = salvoCritMultiplier
            };
            locks[live] = target;
            for (int i = 0; i < TrailSamples; i++) trail[live * TrailSamples + i] = origin;
            live++;
        }

        private void CacheBosses()
        {
            bossCount = 0;
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (!boss || !boss.IsTargetable || !boss.CombatEnabled || !boss.TryGetBossContact(out var bounds, out _, out _)) continue;
                bossTargets[bossCount++] = new Target { boss = boss, lease = boss.PoolLease, point = bounds.center };
                if (bossCount == bossTargets.Length) break;
            }
        }

        private Target Nearest(NativeHordeRuntime native, float3 center, float3 probe, float attackRange, out float3 aim)
        {
            var target = new Target();
            float nearest = float.PositiveInfinity;
            aim = default;
            var world = native ? native.Enemies : null;
            if (world != null && world.HostileCount > 0)
            {
                var search = world.SearchTargets(probe, attackRange + math.distance(center, probe));
                float rangeSquared = attackRange * attackRange;
                int skull = world.ActiveSkullIndex;
                if (skull >= 0 && world.SkullBodyDistanceSquared(skull, center) <= rangeSquared)
                {
                    nearest = world.SkullBodyDistanceSquared(skull, probe);
                    aim = world.HitCenter(skull);
                    target.handle = world.handles[skull];
                }
                while (search.Next(nearest, out int i))
                {
                    if (i == skull) continue;
                    var point = world.positions[i];
                    float distance = math.distancesq(probe, point);
                    if (distance >= nearest || math.distancesq(center, point) > rangeSquared) continue;
                    nearest = distance;
                    aim = world.HitCenter(i);
                    target.handle = world.handles[i];
                }
            }
            for (int i = 0; i < bossCount; i++)
            {
                if (!InRange(native, bossTargets[i], center, attackRange) ||
                    !TryAim(native, bossTargets[i], out var point)) continue;
                float distance = math.distancesq(probe, point);
                if (distance >= nearest) continue;
                nearest = distance;
                aim = point;
                target = bossTargets[i];
            }
            return target;
        }

        private static bool InRange(NativeHordeRuntime native, Target target, float3 center, float range)
        {
            if (target.boss) return math.distancesq(target.boss.transform.position, center) <= range * range;
            if (!native || !native.TryPosition(target.handle, out var point)) return false;
            var world = native.Enemies;
            int skull = world.ActiveSkullIndex;
            return skull >= 0 && world.Resolve(target.handle) == skull
                ? world.SkullBodyDistanceSquared(skull, center) <= range * range
                : math.distancesq(point, center) <= range * range;
        }

        private static bool TryAim(NativeHordeRuntime native, Target target, out float3 point)
        {
            if (target.boss && target.boss.PoolLease == target.lease && target.boss.CombatEnabled && target.boss.IsTargetable &&
                target.boss.TryGetBossContact(out var bounds, out _, out _))
            {
                point = bounds.center;
                return true;
            }
            if (native && native.TryHitCenter(target.handle, out var center))
            {
                point = center;
                return true;
            }
            point = default;
            return false;
        }

        private static bool FindGround(NativeHordeRuntime native, Flight shot, ref float3 point)
        {
            float3 delta = point - shot.previous;
            int steps = math.max(1, (int)math.ceil(math.length(delta) / HordeEnvironmentGrid.CellSize));
            for (int i = 1; i <= steps; i++)
            {
                float3 sample = shot.previous + delta * (i / (float)steps);
                float floor = native ? native.RocketGround(sample) : 0f;
                if (!math.isfinite(floor)) floor = 0f;
                if (sample.y > floor + math.max(.10f, shot.radius)) continue;
                point = sample;
                return true;
            }
            return false;
        }

        private NativeReference<float> contactDistance = new(Allocator.Persistent);

        [BurstCompile]
        private struct RocketContact : IJob
        {
            [ReadOnly] public NativeArray<float3> positions;
            [ReadOnly] public NativeArray<byte> affiliations;
            [ReadOnly] public NativeArray<int> species;
            [ReadOnly] public NativeArray<HordeDataWorld.SpeciesParams> tuning;
            [ReadOnly] public NativeArray<float> scales;
            [ReadOnly] public HordeCellGrid cells;
            public float3 start, direction, center;
            public float reach, radius;
            public int count;
            [WriteOnly] public NativeReference<float> result;

            public void Execute()
            {
                float nearest = float.PositiveInfinity;
                if (reach > 32f)
                {
                    for (int i = 0; i < count && nearest > 0f; i++) Test(i, ref nearest);
                }
                else
                {
                    int2 min = HordeDataWorld.Cell(center - reach), max = HordeDataWorld.Cell(center + reach);
                    for (int z = min.y; z <= max.y && nearest > 0f; z++)
                        for (int x = min.x; x <= max.x && nearest > 0f; x++)
                            if (cells.TryGetFirstValue(new int2(x, z), out int i, out var it))
                                do { Test(i, ref nearest); } while (nearest > 0f && cells.TryGetNextValue(out i, ref it));
                }
                result.Value = nearest;
            }

            private void Test(int i, ref float nearest)
            {
                if (affiliations[i] != 0 || math.distancesq(center.xz, positions[i].xz) > reach * reach) return;
                var body = tuning[species[i]];
                float halfHeight = body.height * scales[i] * .5f;
                float bodyRadius = body.radius * scales[i];
                float3 local = start - (positions[i] + new float3(0f, halfHeight, 0f));
                nearest = math.min(nearest, ProjectileManager.RocketCapsuleHit(local, direction,
                    math.max(0f, halfHeight - bodyRadius), bodyRadius + radius));
            }
        }

        private bool TryImpact(HordeDataWorld world, float3 from, float3 to, float radius, out float3 impact)
        {
            float3 path = to - from;
            float length = math.length(path);
            float3 direction = math.normalizesafe(path, new float3(0, 0, 1));
            float closest = float.PositiveInfinity;
            if (world != null && world.HostileCount > 0)
            {
                // Keep each impact synchronous: a detonation can kill targets before the next rocket.
                world.EnsureGrid();
                new RocketContact
                {
                    positions = world.positions, affiliations = world.affiliations, species = world.speciesIds,
                    tuning = world.tuning, scales = world.scales, cells = world.cells, count = world.Count,
                    start = from, direction = direction, center = (from + to) * .5f, radius = radius,
                    reach = length * .5f + world.MaximumRadius + radius, result = contactDistance
                }.Run();
                closest = contactDistance.Value;
            }
            for (int i = 0; i < bossCount; i++)
            {
                var boss = bossTargets[i].boss;
                if (!boss || !boss.IsTargetable || !boss.TryGetBossContact(out var bounds, out _, out _)) continue;
                float bodyRadius = math.max(bounds.extents.x, bounds.extents.z);
                closest = math.min(closest, ProjectileManager.RocketCapsuleHit(from - (float3)bounds.center,
                    direction, math.max(0, bounds.extents.y - bodyRadius), bodyRadius + radius));
            }
            impact = closest <= length ? from + direction * closest : to;
            return closest <= length;
        }

        private void Detonate(HordeDataWorld world, Flight shot, float3 point)
        {
            ForestPots.Active?.Strike(point, point, shot.blast);
            float bossReach = shot.blast + shot.radius;
            float r2 = bossReach * bossReach;
            if (world != null)
            {
                float armorStrike = HordeDataWorld.ArmorStrikeBonus(stats);
                world.QuerySphere(point, shot.blast + shot.radius + world.MaximumRadius, enemies, planar: true);
                // Reuse attacker modifiers across this blast. Resolve each handle only after the previous hit finishes.
                var area = enemies.Count > 1 ? new HordeDataWorld.AreaDamageContext(stats, source, true, false) : default;
                foreach (var handle in enemies)
                {
                    int index = world.Resolve(handle);
                    if (index < 0) continue;
                    float3 center = world.HitCenter(index);
                    // Include the part of the capsule closest to the impact, without hitting across floors.
                    float3 radial = center - point;
                    float bodyRadius = world.HitRadius(index);
                    float spine = math.max(0f, world.tuning[world.speciesIds[index]].height * world.scales[index] * .5f - bodyRadius);
                    radial.y -= math.clamp(radial.y, -spine, spine);
                    float reach = shot.blast + shot.radius + bodyRadius;
                    if (math.lengthsq(radial) > reach * reach) continue;
                    int tier = CombatCritical.RollTier(shot.crit, Random.value);
                    float amount = CombatCritical.Scale(shot.damage, shot.critMultiplier, tier);
                    world.DamageResolved(area, index, handle, amount, weapon.damageType, source,
                        math.normalizesafe(new float3(radial.x, 0f, radial.z)) * weapon.knockback, tier, weaponHit: true, armorStrike: armorStrike);
                }
                enemies.Clear();
            }
            for (int i = 0; i < bossCount; i++)
            {
                var boss = bossTargets[i].boss;
                if (!boss || !boss.IsTargetable || !boss.TryGetBossContact(out var bounds, out _, out _) ||
                    bounds.SqrDistance(point) > r2) continue;
                int tier = CombatCritical.RollTier(shot.crit, Random.value);
                boss.DealDamageWithTrueBonus(CombatCritical.Scale(shot.damage, shot.critMultiplier, tier),
                    weapon.damageType, source, 0f, critTier: tier, weaponHit: true);
            }
        }

        private void Remove(int index)
        {
            int last = --live;
            flights[index] = flights[last];
            locks[index] = locks[last];
            locks[last] = default;
            for (int i = 0; i < TrailSamples; i++) trail[index * TrailSamples + i] = trail[last * TrailSamples + i];
        }

        public void Draw(Camera camera)
        {
            if (live == 0 || !camera) return;
            int fx = 0;
            Bounds bounds = default;
            bool initialized = false;
            for (int i = 0; i < live; i++)
            {
                var shot = flights[i];
                modelGpu[i] = new HordeGpuInstance
                {
                    matrix = float4x4.TRS(shot.point, quaternion.LookRotationSafe(shot.direction, math.up()), new float3(weapon.modelScale))
                };
                Accumulate(shot.point, 2f);
                for (int t = 0; t < TrailSamples; t++)
                {
                    float age = t / (float)TrailSamples;
                    float size = math.lerp(.19f, .39f, age);
                    float3 point = trail[i * TrailSamples + t] - shot.direction * (.46f - t * .045f);
                    effectGpu[fx++] = new HordeGpuInstance
                    {
                        matrix = float4x4.TRS(point, quaternion.identity, new float3(size)),
                        pose = new float4(age, 0, 0, 0)
                    };
                }
            }
            bodies?.Draw(modelGpu, live, camera, bounds);
            effects?.Draw(effectGpu, fx, camera, bounds);

            void Accumulate(float3 point, float radius)
            {
                var item = new Bounds(point, Vector3.one * (2f * radius));
                if (!initialized) { bounds = item; initialized = true; }
                else bounds.Encapsulate(item);
            }
        }

        public void Clear()
        {
            Array.Clear(locks, 0, live);
            Array.Clear(candidates, 0, candidateCount);
            Array.Clear(bossTargets, 0, bossCount);
            live = pending = candidateCount = bossCount = 0;
            ready = 0f;
        }

        public void Dispose()
        {
            bodies?.Dispose(); effects?.Dispose();
            if (contactDistance.IsCreated) contactDistance.Dispose();
            flights.Dispose(); modelGpu.Dispose(); effectGpu.Dispose();
        }

        [BurstCompile]
        private struct AdvanceFlights : IJobParallelFor
        {
            public NativeArray<Flight> flights;
            public float step, launchSpeed;

            public void Execute(int i)
            {
                var shot = flights[i];
                shot.previous = shot.point;
                float boostStep = math.clamp(shot.boostEnd - shot.age, 0f, step);
                if (boostStep > 0f)
                {
                    shot.point += shot.direction * (boostStep * launchSpeed);
                    shot.direction = math.normalizesafe(shot.direction - math.up() * (1.2f * boostStep), shot.direction);
                }
                float homingStep = step - boostStep;
                if (homingStep > 0f)
                {
                    float3 offset = shot.aim - shot.point;
                    float distance = math.length(offset);
                    float3 target = math.normalizesafe(offset, shot.direction);
                    float dot = math.clamp(math.dot(shot.direction, target), -1f, 1f);
                    float angle = math.acos(dot);
                    float travel = shot.speed * homingStep;
                    float limit = math.max(shot.turn * homingStep, 2f * travel / math.max(distance, .1f));
                    if (limit >= angle) shot.direction = target;
                    else
                    {
                        float3 axis = math.normalizesafe(math.cross(shot.direction, target));
                        if (math.lengthsq(axis) < .5f)
                            axis = math.normalizesafe(math.cross(shot.direction, math.abs(shot.direction.y) > .9f ? new float3(1, 0, 0) : math.up()));
                        shot.direction = math.rotate(quaternion.AxisAngle(axis, limit), shot.direction);
                    }
                    shot.point += shot.direction * (limit >= angle ? math.min(travel, distance) : travel);
                }
                shot.age += step;
                flights[i] = shot;
            }
        }
    }
}
