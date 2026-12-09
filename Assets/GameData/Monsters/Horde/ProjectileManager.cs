using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class ProjectileManager : IDisposable
    {
        private static readonly ProfilerMarker Marker = new("Horde.NativeProjectiles");
        private NativeArray<float3> positions;
        private NativeArray<float3> directions;
        private NativeArray<float2> swirl;
        private NativeArray<float> speeds;
        private NativeArray<float> radii;
        private NativeArray<float> damages;
        private NativeArray<float> critChances;
        private NativeArray<float> critMults;
        private NativeArray<float> knockbacks;
        private NativeArray<float> remainingLifetimes;
        private NativeArray<int> pierceRemaining;
        private NativeArray<int> bounceRemaining;
        private NativeArray<Impact> impacts;

        internal struct Impact
        {
            public float bounceDamage, bounceRange, burnDamage, burnDuration, burnInterval, burnMaxHealth,
                slowMultiplier, slowDuration, damageTaken, attackRange;
            public bool abilityProc, weaponHit;
            public EnemyHandle homingTarget;
        }
        private NativeArray<int> meshTypeIds;
        private NativeArray<HordeGpuInstance> fallbackGpu, orbGpu;
        private readonly HordeIndirectBatch orbRenderer;
        private const int OrbImpactCapacity = 128;
        private const float OrbImpactDuration = .12f;
        private readonly OrbImpact[] orbImpacts = new OrbImpact[OrbImpactCapacity];
        private int orbImpactCount;
        private readonly HordeProjectileVisuals visuals = new();
        private NativeArray<uint> sequence;
        private NativeArray<CombatDamageType> damageTypes;
        private NativeArray<FixedList512Bytes<EnemyHandle>> history;
        private NativeArray<HordeGpuInstance> gpu;
        private NativeQueue<ProjectileHitEvent> hits;
        private readonly GameObject[] sources;
        private readonly HordeIndirectBatch renderer;
        private uint spawnSequence;
        public int Count { get; private set; }
        public int HitsApplied { get; private set; }

        private struct ProjectileHitEvent
        {
            public EnemyHandle enemy;
            public int slot;
            public float damage;
            public int critTier;
            public float3 impulse;
        }

        private struct OrbImpact
        {
            public HordeGpuInstance instance;
            public float expires;
        }

        public ProjectileManager(int capacity)
        {
            try
            {
                renderer = new HordeIndirectBatch(HordeEffectMesh.Octahedron("Horde bolt"), capacity, null,
                    new Color(.35f, .78f, 1f), ownMesh: true);
                var orbShader = Resources.Load<Shader>("HordeEnergyOrb");
                if (orbShader && orbShader.isSupported)
                    orbRenderer = new HordeIndirectBatch(HordeEffectMesh.EnergyOrb(), capacity + OrbImpactCapacity,
                        null, Color.white, ownMesh: true, shaderOverride: orbShader);
                orbGpu = new NativeArray<HordeGpuInstance>(capacity + OrbImpactCapacity, Allocator.Persistent);
                swirl = new NativeArray<float2>(capacity, Allocator.Persistent);
                InitializeThrows();
                positions = new NativeArray<float3>(capacity, Allocator.Persistent);
                directions = new NativeArray<float3>(capacity, Allocator.Persistent);
                speeds = new NativeArray<float>(capacity, Allocator.Persistent);
                radii = new NativeArray<float>(capacity, Allocator.Persistent);
                damages = new NativeArray<float>(capacity, Allocator.Persistent);
                critChances = new NativeArray<float>(capacity, Allocator.Persistent);
                critMults = new NativeArray<float>(capacity, Allocator.Persistent);
                knockbacks = new NativeArray<float>(capacity, Allocator.Persistent);
                remainingLifetimes = new NativeArray<float>(capacity, Allocator.Persistent);
                pierceRemaining = new NativeArray<int>(capacity, Allocator.Persistent);
                bounceRemaining = new NativeArray<int>(capacity, Allocator.Persistent);
                impacts = new NativeArray<Impact>(capacity, Allocator.Persistent);
                meshTypeIds = new NativeArray<int>(capacity, Allocator.Persistent);
                sequence = new NativeArray<uint>(capacity, Allocator.Persistent);
                damageTypes = new NativeArray<CombatDamageType>(capacity, Allocator.Persistent);
                history = new NativeArray<FixedList512Bytes<EnemyHandle>>(capacity, Allocator.Persistent);
                gpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
                fallbackGpu = new NativeArray<HordeGpuInstance>(Mathf.Max(capacity, ThrowCapacity), Allocator.Persistent);
                sources = new GameObject[capacity];
                hits = new NativeQueue<ProjectileHitEvent>(Allocator.Persistent);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool Spawn(float3 position, float3 direction, float speed, float radius, float damage, float lifetime,
            GameObject source, CombatDamageType type = CombatDamageType.Physical, float critChance = 0f,
            float critMult = 2f, float knockback = 0f, int pierce = 0, int meshType = 0, int bounces = 0, Impact impact = default, GameObject visual = null,
            bool energyOrb = false, float swirlDuration = 0f, float swirlAngularSpeed = 0f)
        {
            if (Count == positions.Length || lifetime <= 0f || math.lengthsq(direction) < .00001f) return false;
            int i = Count++;
            positions[i] = position;
            directions[i] = math.normalize(direction);
            speeds[i] = math.max(0f, speed);
            radii[i] = math.max(.01f, radius);
            damages[i] = math.max(0f, damage);
            remainingLifetimes[i] = lifetime;
            sources[i] = source;
            damageTypes[i] = type;
            critChances[i] = math.isfinite(critChance) ? math.max(0f, critChance) : 0f;
            critMults[i] = math.max(1f, critMult);
            knockbacks[i] = math.max(0, knockback);
            history[i] = default;
            pierceRemaining[i] = math.clamp(pierce, 0, history[i].Capacity - 1);
            meshTypeIds[i] = energyOrb ? -1 : visuals.Register(visual);
            swirl[i] = new float2(math.max(0f, swirlDuration), swirlAngularSpeed);
            bounceRemaining[i] = math.clamp(bounces, 0, history[i].Capacity - 1 - pierceRemaining[i]);
            impacts[i] = impact;
            sequence[i] = ++spawnSequence;
            gpu[i] = energyOrb ? OrbPose(position, directions[i], radii[i], swirlAngularSpeed, 0f) :
                BoltPose(position, directions[i], radii[i], meshType);
            return true;
        }

        public void Step(float dt, HordeDataWorld enemies, HordeEnvironmentGrid environment)
        {
            if (Count == 0 || dt <= 0f) return;
            enemies.EnsureGrid();
            for (int i = 0; i < Count; i++)
            {
                var handle = impacts[i].homingTarget;
                if (handle.generation == 0) continue;
                int target = enemies.Resolve(handle);
                if (target < 0) remainingLifetimes[i] = 0f;
                else directions[i] = math.normalizesafe(enemies.HitCenter(target) - positions[i], directions[i]);
            }
            var pots = ForestPots.Active;
            if (pots)
                for (int i = 0; i < Count; i++)
                    if (meshTypeIds[i] == -1 && remainingLifetimes[i] > 0f)
                        pots.Strike(positions[i], positions[i] + directions[i] * (speeds[i] * math.min(dt, remainingLifetimes[i])), radii[i] + .35f);
            using (Marker.Auto())
                new MoveProjectiles
                {
                    positions = positions, directions = directions, swirl = swirl, speeds = speeds, radii = radii, damages = damages,
                    critChances = critChances, critMults = critMults, knockbacks = knockbacks, lifetime = remainingLifetimes,
                    pierce = pierceRemaining, bounces = bounceRemaining, history = history, sequence = sequence, meshTypeIds = meshTypeIds, gpu = gpu,
                    cells = enemies.cells, enemyPositions = enemies.positions, handles = enemies.handles, affiliations = enemies.affiliations,
                    enemyTuning = enemies.tuning, enemySpecies = enemies.speciesIds, enemyScales = enemies.scales,
                    maxTargetRadius = enemies.MaximumRadius,
                    ground = environment.groundHeights, origin = environment.origin, width = environment.width, depth = environment.depth,
                    hits = hits.AsParallelWriter(), dt = dt
                }.Schedule(Count, 32).Complete();

            while (hits.TryDequeue(out var hit))
            {
                int slot = hit.slot;
                var impact = impacts[slot];
                if (enemies.Damage(hit.enemy, hit.damage, damageTypes[slot], sources[slot], hit.impulse, hit.critTier, impact.abilityProc, weaponHit: impact.weaponHit) > 0f)
                {
                    HitsApplied++;
                    enemies.ApplyStatus(hit.enemy, impact, sources[slot]);
                    if (meshTypeIds[slot] == -1 && orbRenderer != null && orbImpactCount < orbImpacts.Length)
                    {
                        float3 direction = directions[slot];
                        var instance = OrbPose(positions[slot] - direction * .18f, direction,
                            math.clamp(radii[slot], .18f, .85f), 0f, math.clamp(speeds[slot] * .04f, .6f, 2.5f));
                        orbImpacts[orbImpactCount++] = new OrbImpact { instance = instance, expires = Time.time + OrbImpactDuration };
                    }
                }
                if (bounceRemaining[slot] <= 0 || remainingLifetimes[slot] <= 0f) continue;
                bounceRemaining[slot]--;
                var source = sources[slot];
                var next = enemies.FindBounceTarget(positions[slot], impact.bounceRange, history[slot],
                    source ? (float3)source.transform.position : default, source ? impact.attackRange : 0f);
                int target = enemies.Resolve(next);
                if (target < 0)
                {
                    remainingLifetimes[slot] = 0f;
                    continue;
                }
                directions[slot] = math.normalizesafe(enemies.HitCenter(target) - positions[slot], directions[slot]);
                swirl[slot] = default;
                damages[slot] = impact.bounceDamage;
                if (meshTypeIds[slot] != -1)
                {
                    damageTypes[slot] = CombatDamageType.Physical;
                    critChances[slot] = 0f;
                }
            }
            for (int i = Count - 1; i >= 0; i--)
                if (remainingLifetimes[i] <= 0f) Remove(i);
        }

        private void Remove(int i)
        {
            int last = --Count;
            if (i != last)
            {
                positions[i] = positions[last];
                directions[i] = directions[last];
                swirl[i] = swirl[last];
                speeds[i] = speeds[last];
                radii[i] = radii[last];
                damages[i] = damages[last];
                critChances[i] = critChances[last];
                critMults[i] = critMults[last];
                knockbacks[i] = knockbacks[last];
                remainingLifetimes[i] = remainingLifetimes[last];
                pierceRemaining[i] = pierceRemaining[last];
                bounceRemaining[i] = bounceRemaining[last];
                impacts[i] = impacts[last];
                meshTypeIds[i] = meshTypeIds[last];
                sequence[i] = sequence[last];
                damageTypes[i] = damageTypes[last];
                history[i] = history[last];
                gpu[i] = gpu[last];
                sources[i] = sources[last];
            }
            sources[last] = null;
        }

        public void Draw(Camera view, Bounds bounds)
        {
            int fallbackCount = 0, orbCount = 0;
            for (int i = 0; i < Count; i++)
            {
                int visual = meshTypeIds[i];
                if (visual == -1 && orbRenderer != null) orbGpu[orbCount++] = gpu[i];
                else if (visual <= 0) fallbackGpu[fallbackCount++] = gpu[i];
                else visuals.Add(visual, positions[i], directions[i], radii[i] * 2f);
            }
            float now = Time.time;
            int retained = 0;
            for (int i = 0; i < orbImpactCount; i++)
            {
                var impact = orbImpacts[i];
                if (impact.expires <= now) continue;
                orbImpacts[retained++] = impact;
                impact.instance.pose.z = 1f - math.saturate((impact.expires - now) / OrbImpactDuration);
                orbGpu[orbCount++] = impact.instance;
            }
            orbImpactCount = retained;
            renderer.Draw(fallbackGpu, fallbackCount, view, bounds);
            orbRenderer?.Draw(orbGpu, orbCount, view, bounds);
            fallbackCount = 0;
            for (int i = 0; i < throws.Length; i++)
            {
                var shot = throws[i];
                if (shot.visual == 0) fallbackGpu[fallbackCount++] = throwGpu[i];
                else visuals.Add(shot.visual, shot.lastPoint, shot.direction, shot.speed > 0f ? 1f : shot.radius * 2f);
            }
            throwRenderer.Draw(fallbackGpu, fallbackCount, view, bounds);
            visuals.Draw(view);
        }

        internal void Clear()
        {
            Array.Clear(sources, 0, Count);
            Count = HitsApplied = 0;
            orbImpactCount = 0;
            hits.Clear();
            throws.Clear();
        }

        public void Dispose()
        {
            if (hits.IsCreated) hits.Dispose();
            if (throws.IsCreated) throws.Dispose();
            if (throwGpu.IsCreated) throwGpu.Dispose();
            throwRenderer?.Dispose();
            if (positions.IsCreated) positions.Dispose();
            if (directions.IsCreated) directions.Dispose();
            if (speeds.IsCreated) speeds.Dispose();
            if (radii.IsCreated) radii.Dispose();
            if (damages.IsCreated) damages.Dispose();
            if (critChances.IsCreated) critChances.Dispose();
            if (critMults.IsCreated) critMults.Dispose();
            if (knockbacks.IsCreated) knockbacks.Dispose();
            if (remainingLifetimes.IsCreated) remainingLifetimes.Dispose();
            if (pierceRemaining.IsCreated) pierceRemaining.Dispose();
            if (bounceRemaining.IsCreated) bounceRemaining.Dispose();
            if (impacts.IsCreated) impacts.Dispose();
            if (meshTypeIds.IsCreated) meshTypeIds.Dispose();
            if (sequence.IsCreated) sequence.Dispose();
            if (damageTypes.IsCreated) damageTypes.Dispose();
            if (history.IsCreated) history.Dispose();
            if (gpu.IsCreated) gpu.Dispose();
            if (fallbackGpu.IsCreated) fallbackGpu.Dispose();
            if (orbGpu.IsCreated) orbGpu.Dispose();
            orbRenderer?.Dispose();
            if (swirl.IsCreated) swirl.Dispose();
            visuals.Dispose();
            renderer?.Dispose();
        }

        private static HordeGpuInstance BoltPose(float3 position, float3 direction, float radius, int meshType) => new()
        {
            matrix = float4x4.TRS(position, quaternion.LookRotationSafe(direction, math.up()),
                new float3(radius, radius, radius * 1.9f)),
            pose = new float4(0f, 0f, meshType, 0f)
        };

        private static HordeGpuInstance OrbPose(float3 point, float3 direction, float radius, float turn, float trail) => new()
        {
            matrix = float4x4.TRS(point, quaternion.LookRotationSafe(direction, math.up()), new float3(radius)),
            pose = new float4(trail, turn, 0f, 0f)
        };

        private static float3 TurnXZ(float3 direction, float angle)
        {
            math.sincos(angle, out float sin, out float cos);
            return new float3(direction.x * cos - direction.z * sin, direction.y,
                direction.x * sin + direction.z * cos);
        }

        internal static float RocketCapsuleHit(float3 origin, float3 direction, float spine, float radius) =>
            MoveProjectiles.CapsuleHit(origin, direction, spine, radius);

        [BurstCompile]
        private struct MoveProjectiles : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> enemyPositions;
            public NativeArray<float3> directions;
            public NativeArray<float2> swirl;
            [ReadOnly] public NativeArray<float> speeds, radii, damages, critChances, critMults, knockbacks, ground;
            [ReadOnly] public NativeArray<int> meshTypeIds, bounces;
            [ReadOnly] public NativeArray<uint> sequence;
            [ReadOnly] public NativeArray<EnemyHandle> handles;
            [ReadOnly] public NativeArray<byte> affiliations;
            [ReadOnly] public NativeParallelMultiHashMap<int2, int> cells;
            public NativeArray<float3> positions;
            public NativeArray<float> lifetime;
            public NativeArray<int> pierce;
            public NativeArray<FixedList512Bytes<EnemyHandle>> history;
            [WriteOnly] public NativeArray<HordeGpuInstance> gpu;
            public NativeQueue<ProjectileHitEvent>.ParallelWriter hits;
            [ReadOnly] public NativeArray<HordeDataWorld.SpeciesParams> enemyTuning;
            [ReadOnly] public NativeArray<int> enemySpecies;
            [ReadOnly] public NativeArray<float> enemyScales;
            public float dt, maxTargetRadius;
            public float2 origin;
            public int width, depth;

            public void Execute(int i)
            {
                float3 start = positions[i], direction = directions[i];
                float time = math.min(dt, lifetime[i]);
                var motion = swirl[i];
                float turn = 0f;
                if (motion.x > 0f)
                {
                    float curvedTime = math.min(time, motion.x);
                    turn = curvedTime * motion.y;
                    motion.x -= curvedTime;
                    swirl[i] = motion;
                    directions[i] = TurnXZ(direction, turn);
                    direction = TurnXZ(direction, turn * (1f - .5f * curvedTime / math.max(.00001f, time)));
                }
                float range = time * speeds[i];
                float travelled = range;
                bool terrainHit = false;
                int steps = math.max(1, (int)math.ceil(range / HordeEnvironmentGrid.CellSize));
                for (int s = 1; s <= steps; s++)
                {
                    float fraction = (float)s / steps;
                    float3 point = start + direction * (range * fraction);
                    int cell = HordeEnvironmentGrid.Cell(point, origin, width, depth);
                    if (cell < 0 || (math.isfinite(ground[cell]) && point.y - radii[i] < ground[cell]))
                    {
                        travelled = range * fraction;
                        terrainHit = true;
                        break;
                    }
                }

                float3 end = start + direction * travelled;
                float expanded = maxTargetRadius + radii[i];
                int2 low = HordeDataWorld.Cell(math.min(start, end) - expanded);
                int2 high = HordeDataWorld.Cell(math.max(start, end) + expanded);
                var remembered = history[i];
                float limit = travelled;
                for (int repeat = 0; repeat <= pierce[i]; repeat++)
                {
                    float nearest = limit;
                    int candidate = -1;
                    for (int z = low.y; z <= high.y; z++)
                        for (int x = low.x; x <= high.x; x++)
                        {
                            if (!cells.TryGetFirstValue(new int2(x, z), out int enemy, out var iterator)) continue;
                            do
                            {
                                if (affiliations[enemy] != 0) continue;
                                var tuning = enemyTuning[enemySpecies[enemy]];
                                float targetHeight = tuning.height * enemyScales[enemy];
                                float targetRadius = tuning.radius * enemyScales[enemy];
                                float3 local = start - (enemyPositions[enemy] + new float3(0f, targetHeight * .5f, 0f));
                                float distance = CapsuleHit(local, direction, math.max(0f, targetHeight * .5f - targetRadius), targetRadius + radii[i]);
                                if (distance >= nearest || remembered.Contains(handles[enemy])) continue;
                                nearest = distance;
                                candidate = enemy;
                            } while (cells.TryGetNextValue(out enemy, ref iterator));
                        }
                    if (candidate < 0) { pierce[i] -= repeat; break; }

                    var target = handles[candidate];
                    uint seed = math.hash(new uint3(sequence[i], (uint)target.index, (uint)target.generation)) | 1u;
                    var rng = new Unity.Mathematics.Random(seed);
                    int tier = CombatCritical.RollTier(critChances[i], rng.NextFloat());
                    float damage = CombatCritical.Scale(damages[i], critMults[i], tier);
                    hits.Enqueue(new ProjectileHitEvent { slot = i, enemy = target, damage = damage,
                        critTier = tier, impulse = direction * knockbacks[i] });
                    remembered.Add(target);
                    if (repeat == pierce[i] || bounces[i] > 0)
                    {
                        travelled = nearest;
                        if (bounces[i] <= 0) lifetime[i] = 0f;
                        terrainHit = false;
                        break;
                    }
                }
                history[i] = remembered;
                positions[i] = start + direction * travelled;
                lifetime[i] = terrainHit ? 0f : lifetime[i] - dt;
                gpu[i] = meshTypeIds[i] == -1
                    ? OrbPose(positions[i], directions[i], radii[i], turn != 0f ? motion.y * .075f : 0f,
                        math.min(1.65f, speeds[i] * .065f))
                    : BoltPose(positions[i], direction, radii[i], meshTypeIds[i]);
            }

            internal static float CapsuleHit(float3 origin, float3 dir, float axis, float radius)
            {
                float radiusSq = radius * radius;
                if (math.lengthsq(origin - new float3(0, math.clamp(origin.y, -axis, axis), 0)) <= radiusSq) return 0f;
                float best = math.min(Sphere(origin - new float3(0, axis, 0), dir, radiusSq),
                    Sphere(origin + new float3(0, axis, 0), dir, radiusSq));
                float a = math.lengthsq(dir.xz);
                float b = math.dot(origin.xz, dir.xz);
                float d = b * b - a * (math.lengthsq(origin.xz) - radiusSq);
                if (a > .000001f && d >= 0f)
                {
                    float t = (-b - math.sqrt(d)) / a;
                    if (t >= 0f && math.abs(origin.y + dir.y * t) <= axis) best = math.min(best, t);
                }
                return best;
            }

            private static float Sphere(float3 origin, float3 dir, float radiusSq)
            {
                float b = math.dot(origin, dir);
                float d = b * b - (math.lengthsq(origin) - radiusSq);
                if (d < 0f) return float.PositiveInfinity;
                float t = -b - math.sqrt(d);
                return t >= 0f ? t : float.PositiveInfinity;
            }
        }
    }

    internal static class HordeEffectMesh
    {
        internal static Mesh EnergyOrb()
        {
            const int segments = 8;
            var vertices = new Vector3[4 + (segments + 1) * 2];
            var indices = new int[6 + segments * 6];
            vertices[0] = new Vector3(-1, -1, -1);
            vertices[1] = new Vector3(1, -1, -1);
            vertices[2] = new Vector3(1, 1, -1);
            vertices[3] = new Vector3(-1, 1, -1);
            indices[0] = 0; indices[1] = 1; indices[2] = 2;
            indices[3] = 0; indices[4] = 2; indices[5] = 3;
            for (int j = 0; j <= segments; j++)
            {
                int v = 4 + j * 2;
                float t = (float)j / segments;
                vertices[v] = new Vector3(-1, 0, t);
                vertices[v + 1] = new Vector3(1, 0, t);
                if (j == segments) continue;
                int offset = 6 + j * 6;
                indices[offset] = v; indices[offset + 1] = v + 1; indices[offset + 2] = v + 2;
                indices[offset + 3] = v + 2; indices[offset + 4] = v + 1; indices[offset + 5] = v + 3;
            }
            var mesh = new Mesh { name = "Energy Orb and spiral tail", vertices = vertices, triangles = indices };
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal static Mesh Octahedron(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            mesh.triangles = new[] { 0,4,2, 0,3,4, 0,5,3, 0,2,5, 1,2,4, 1,4,3, 1,3,5, 1,5,2 };
            mesh.uv = new[] { Vector2.up, Vector2.zero, Vector2.left, Vector2.right, Vector2.one, Vector2.zero };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
