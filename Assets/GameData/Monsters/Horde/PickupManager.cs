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
    public enum PickupType : byte { XP, Gold, MagnetAll, FreeChest, OpenedChest, Heal, Stamina }

    [BurstCompile]
    internal sealed class PickupManager : IDisposable
    {
        private static readonly ProfilerMarker Marker = new("Horde.NativePickups");
        private const int XpLimit = 250, GoldLimit = 200;
        private const float RecoilTime = .12f;
        private int xpCount, goldCount, chestCount;
        private uint spawnSequence;
        private struct Kinematics
        {
            public float3 velocity;
            public float recoil, phase;
            public byte flight;
        }
        private const int ChestReserve = 64;
        private readonly int ordinaryCapacity;
        private NativeArray<float3> positions;
        private NativeArray<float> values;
        private NativeArray<float> speeds;
        private NativeArray<Kinematics> motion;
        private NativeArray<float> groundY;
        private NativeArray<byte> types;
        private NativeArray<byte> isMagnetized;
        private NativeArray<byte> falling;
        private NativeArray<byte> collected;
        private readonly NativeArray<HordeGpuInstance> billboardGpu, chestGpu;
        private readonly NativeArray<int> drawCounts;
        private readonly HordeIndirectBatch billboards, chest;
        private readonly float chestScale;
        private readonly float3 chestCenter;
        public int Count { get; private set; }
        internal bool NeedsFirstDraw { get; private set; } = true;

        public PickupManager(int capacity, GameObject chestPrefab = null)
        {
            ordinaryCapacity = capacity;
            nearby = new NearbyLoot<int>(capacity);
            if (chestPrefab) capacity += ChestReserve;
            var atlas = Resources.Load<Texture2D>("SurvivorPickupAtlas");
            var shader = Resources.Load<Shader>("SurvivorPickupBillboard");
            billboards = new HordeIndirectBatch(BuildBillboard(),capacity,atlas,Color.white,
                ownMesh:true, cutoff:.36f, shaderOverride:shader);
            var chestFilter = chestPrefab ? chestPrefab.GetComponentInChildren<MeshFilter>(true) : null;
            if (chestFilter && chestFilter.sharedMesh)
            {
                var chestMesh = chestFilter.sharedMesh;
                var chestMaterial = chestFilter.GetComponent<MeshRenderer>()?.sharedMaterial;
                chest = new HordeIndirectBatch(chestMesh, capacity, chestMaterial ? chestMaterial.mainTexture : null,
                    new Color(1f, .78f, .30f));
                var size = chestMesh.bounds.size;
                chestScale = .95f / Mathf.Max(.01f, Mathf.Max(size.x, size.y, size.z));
                chestCenter = chestMesh.bounds.center;
            }
            pending = new NativeArray<PairDrop>(3072, Allocator.Persistent);
            destinations = new NativeArray<int2>(pending.Length, Allocator.Persistent);
            positions = new NativeArray<float3>(capacity, Allocator.Persistent);
            batches = new NativeArray<RewardBatch>(2 * ((capacity + 3) / 4), Allocator.Persistent);
            values = new NativeArray<float>(capacity, Allocator.Persistent);
            speeds = new NativeArray<float>(capacity, Allocator.Persistent);
            motion = new NativeArray<Kinematics>(capacity, Allocator.Persistent);
            groundY = new NativeArray<float>(capacity, Allocator.Persistent);
            types = new NativeArray<byte>(capacity, Allocator.Persistent);
            isMagnetized = new NativeArray<byte>(capacity, Allocator.Persistent);
            falling = new NativeArray<byte>(capacity, Allocator.Persistent);
            collected = new NativeArray<byte>(capacity, Allocator.Persistent);
            billboardGpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
            chestGpu = new NativeArray<HordeGpuInstance>(chest != null ? capacity : 1, Allocator.Persistent);
            drawCounts = new NativeArray<int>(2, Allocator.Persistent);
#if ENABLE_MONO && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // Prime the Burst entry points on empty storage, before any rewards exist.
            FindPair(float3.zero, out _, out _, out _);
            new LocatePairs { input = batches, drops = pending, targets = destinations }.Schedule(0, 64).Complete();
            CreditPairs(pending, destinations, ref values, 0);
            ScheduleMotion(.01f, float3.zero, 0f, default);
            BuildInstances(float3.zero, new float3(0, 0, 1), false, 0f);
#endif
        }

        internal static Mesh BuildBillboard()
        {
            var mesh = new Mesh { name = "Pickup billboard" };
            mesh.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(.5f,-.5f),
                new Vector3(.5f,.5f), new Vector3(-.5f,.5f) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0,2,1,0,3,2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Batch drops only change values until a new pickup appears. Reuse packed
        // positions across those queries without changing the live dense order.
        private struct RewardBatch
        {
            public float4 x, y, z;
            public int4 indices;
        }

        private NativeArray<RewardBatch> batches;
        private int packedCount = -1;
        private int packedXp, packedGold;
        private bool pairedPrefix;

        // XP and gold commonly spawn side by side in the same kill callback.
        // Verify exact positions and dense order before sharing the search.
        [BurstCompile]
        private static int Paired(in NativeArray<RewardBatch> input)
        {
            for (int i = 0; i < GoldLimit / 4; i++)
            {
                var gem = input[i];
                var coin = input[input.Length / 2 + i];
                if (!math.all((gem.indices + 1 == coin.indices) & (gem.x == coin.x)
                    & (gem.y == coin.y) & (gem.z == coin.z))) return 0;
            }
            return 1;
        }

        [BurstCompile]
        private static void Pack(in NativeArray<float3> points, in NativeArray<byte> kinds,
            int first, int count, int xp, int gold, ref NativeArray<RewardBatch> output)
        {
            for (int i = first; i < count; i++)
            {
                bool coin = kinds[i] == (byte)PickupType.Gold;
                if (!coin && kinds[i] != (byte)PickupType.XP) continue;
                int n = coin ? gold++ : xp++;
                int block = (coin ? output.Length / 2 : 0) + n / 4;
                int lane = n & 3;
                var batch = lane == 0 ? default(RewardBatch) : output[block];
                var p = points[i];
                batch.x[lane] = p.x;
                batch.y[lane] = p.y;
                batch.z[lane] = p.z;
                batch.indices[lane] = i;
                output[block] = batch;
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static void Consider(in RewardBatch b, in float3 point, ref float4 best, ref int4 indices)
        {
            float4 dx = point.x - b.x, dy = point.y - b.y, dz = point.z - b.z;
            float4 d = dx * dx + dy * dy + dz * dz;
            bool4 nearer = d < best;
            indices = math.select(indices, b.indices, nearer);
            best = math.select(best, d, nearer);
        }

        private static int Nearest(in NativeArray<RewardBatch> input, int start, int count,
            in float3 point, out float distance)
        {
            // Two independent vector minima keep the distance tests off each other's
            // dependency chain. On ties preserve the first pickup in dense order.
            int4 indices = -1, oddIndices = -1;
            float4 best = float.PositiveInfinity, oddBest = float.PositiveInfinity;
            int end = start + count / 4;
            int block = start;
            for (; block + 1 < end; block += 2)
            {
                Consider(input[block], point, ref best, ref indices);
                Consider(input[block + 1], point, ref oddBest, ref oddIndices);
            }
            if (block < end) Consider(input[block], point, ref best, ref indices);
            bool4 useOdd = (oddBest < best) | ((oddBest == best) & (oddIndices < indices));
            indices = math.select(indices, oddIndices, useOdd);
            best = math.select(best, oddBest, useOdd);
            distance = math.cmin(best);
            int index = math.cmin(math.select(new int4(int.MaxValue), indices, best == distance));
            if ((count & 3) != 0)
            {
                var tail = input[end];
                for (int i = 0; i < (count & 3); ++i)
                {
                    float d = math.distancesq(new float3(tail.x[i], tail.y[i], tail.z[i]), point);
                    if (d < distance)
                    {
                        index = tail.indices[i];
                        distance = d;
                    }
                }
            }
            return index;
        }

        [BurstCompile]
        private static void QueryPair(in NativeArray<RewardBatch> input, int gems, int coins,
            in float3 point, int paired, out int xp, out int gold, out float xpDistance)
        {
            // A paired prefix means the first GoldLimit XP positions
            // also represent all coins. Later gems lose equal-distance ties.
            if (paired != 0)
            {
                xp = Nearest(input, 0, GoldLimit, point, out xpDistance);
                gold = xp < 0 ? -1 : xp + 1;
                if (gems == GoldLimit) return;
                int extra = Nearest(input, GoldLimit / 4, gems - GoldLimit, point, out float d);
                if (d < xpDistance) { xp = extra; xpDistance = d; }
                return;
            }
            xp = Nearest(input, 0, gems, point, out xpDistance);
            gold = Nearest(input, input.Length / 2, coins, point, out _);
        }

        private void PreparePairs()
        {
            if (packedCount != Count)
            {
                // Motion and swap-back removal invalidate the prefix. Between them
                // spawns only append, even when the last vector was partially full.
                if (packedCount < 0) packedCount = packedXp = packedGold = 0;
                Pack(positions, types, packedCount, Count, packedXp, packedGold, ref batches);
                if (goldCount == GoldLimit && xpCount >= GoldLimit &&
                    (packedGold < GoldLimit || packedXp < GoldLimit))
                    pairedPrefix = Paired(batches) != 0;
                packedXp = xpCount;
                packedGold = goldCount;
                packedCount = Count;
            }
        }

        private void FindPair(float3 point, out int xp, out int gold, out float xpDistance, bool needXp = true, bool needGold = true)
        {
            PreparePairs();
            bool share = needXp && needGold && xpCount >= GoldLimit && goldCount == GoldLimit && pairedPrefix;
            QueryPair(batches, needXp ? xpCount : 0, needGold ? goldCount : 0, point, share ? 1 : 0, out xp, out gold, out xpDistance);
        }

        // At both caps, paired drops only change values. Query the immutable
        // positions in parallel, then replay additions in original kill order.
        private struct PairDrop { public float3 point; public float xp, gold; }
        private NativeArray<PairDrop> pending;
        private NativeArray<int2> destinations;
        private int pendingCount, batchDepth;
        private static readonly ProfilerMarker MergeMarker = new("Horde.MergeRewardPairs");

        internal readonly struct RewardScope : IDisposable
        {
            private readonly PickupManager manager;
            internal RewardScope(PickupManager manager)
            {
                this.manager = manager;
                if (manager != null) manager.batchDepth++;
            }
            public void Dispose()
            {
                if (manager != null && --manager.batchDepth == 0) manager.FlushPairs();
            }
        }

        [BurstCompile]
        private struct LocatePairs : IJobParallelFor
        {
            [ReadOnly] public NativeArray<RewardBatch> input;
            [ReadOnly] public NativeArray<PairDrop> drops;
            [WriteOnly] public NativeArray<int2> targets;
            public int paired;
            public void Execute(int i)
            {
                QueryPair(input, XpLimit, GoldLimit, drops[i].point, paired, out int xp, out int gold, out _);
                targets[i] = new int2(xp, gold);
            }
        }

        [BurstCompile]
        private static void CreditPairs(in NativeArray<PairDrop> drops, in NativeArray<int2> targets,
            ref NativeArray<float> amounts, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int2 pair = targets[i];
                amounts[pair.x] += drops[i].xp;
                amounts[pair.y] += drops[i].gold;
            }
        }

        private void FlushPairs()
        {
            if (pendingCount == 0) return;
            using var sample = MergeMarker.Auto();
            PreparePairs();
            var query = new LocatePairs { input = batches, drops = pending, targets = destinations, paired = pairedPrefix ? 1 : 0 };
            if (pendingCount < 256) query.Run(pendingCount);
            else query.Schedule(pendingCount, 64).Complete();
            CreditPairs(pending, destinations, ref values, pendingCount);
            pendingCount = 0;
        }

        internal bool TryMergePair(float3 point, float xp, float gold)
        {
            if (xpCount < 200 || goldCount < GoldLimit) return false;
            if (batchDepth > 0 && xpCount == XpLimit && goldCount == GoldLimit && math.lengthsq(point) < 1e30f)
            {
                if (pendingCount == pending.Length) FlushPairs();
                pending[pendingCount++] = new PairDrop { point = point, xp = xp, gold = gold };
                return true;
            }
            FlushPairs();
            FindPair(point, out int gem, out int coin, out float distance);
            if (gem < 0 || coin < 0 || (distance > 3.5f * 3.5f && xpCount < XpLimit)) return false;
            values[gem] += xp;
            values[coin] += gold;
            return true;
        }

        public bool Spawn(PickupType type, float3 point, float value, float floor, bool drop)
        {
            if (!float.IsFinite(value) || value <= 0f || type > PickupType.Heal || IsChest(type) && chest == null) return false;
            if (type is PickupType.XP or PickupType.Gold) FlushPairs();
            if ((type == PickupType.XP && xpCount >= 200) || (type == PickupType.Gold && goldCount >= GoldLimit))
            {
                FindPair(point, out int gem, out int coin, out float nearest, type == PickupType.XP, type == PickupType.Gold);
                int target = type == PickupType.XP ? gem : coin;
                if (target >= 0 && (nearest <= 3.5f * 3.5f || type == PickupType.Gold || xpCount >= XpLimit))
                {
                    values[target] += value;
                    return true;
                }
            }
            if (Count >= positions.Length || (!IsChest(type) && Count - chestCount >= ordinaryCapacity) ||
                (IsChest(type) && chestCount >= ChestReserve))
            {
                for (int i = 0; i < Count; i++)
                {
                    if (types[i] != (byte)type) continue;
                    values[i] += value;
                    return true;
                }
                return false;
            }
            if (type == PickupType.XP) xpCount++;
            if (type == PickupType.Gold) goldCount++;
            if (IsChest(type)) chestCount++;
            stackPending = true;
            int index = Count++;
            positions[index] = point;
            values[index] = value;
            speeds[index] = 0f;
            falling[index] = drop ? (byte)1 : (byte)0;
            var random = Unity.Mathematics.Random.CreateFromIndex(spawnSequence++);
            float angle = random.NextFloat(0, math.PI * 2f);
            float spread = type is PickupType.XP or PickupType.Gold ? random.NextFloat(.24f,1.08f) : 0f;
            motion[index] = new Kinematics
            {
                velocity = new float3(math.cos(angle)*spread,
                    type is PickupType.XP or PickupType.Gold ? random.NextFloat(4f,5.5f) : 0f,math.sin(angle)*spread),
                phase = random.NextFloat(0,math.PI*2f)
            };
            groundY[index] = floor;
            types[index] = (byte)type;
            isMagnetized[index] = collected[index] = 0;
            return true;
        }

        private static bool IsChest(PickupType type) => type is PickupType.FreeChest or PickupType.OpenedChest;

        public void MagnetizeAll()
        {
            for (int i = 0; i < Count; i++)
                if (types[i] is (byte)PickupType.XP or (byte)PickupType.Gold) isMagnetized[i] = 1;
        }

        private void ScheduleMotion(float dt, float3 player, float range, HordeEnvironmentGrid terrain)
        {
            FlushPairs();
            packedCount = -1;
            using (Marker.Auto())
                new MovePickups
                {
                    positions = positions, speeds = speeds, motion = motion, falling = falling, types = types,
                    terrain = terrain.groundHeights.IsCreated ? terrain.groundHeights : groundY,
                    terrainOrigin = terrain.origin, width = terrain.width, depth = terrain.depth,
                    groundY = groundY, magnetized = isMagnetized, collected = collected, player = player,
                    rangeSquared = range * range, dt = dt
                }.Schedule(Count, 64).Complete();
        }

        public void Step(float dt, float3 player, float range, out float xpValue, out float goldValue, out float healValue, out bool magnetCollected, Func<int, bool> openFreeChest = null,
            HordeEnvironmentGrid terrain = default)
        {
            xpValue = goldValue = healValue = 0f;
            magnetCollected = false;
            if (Count == 0 || dt <= 0f) return;
            ScheduleMotion(dt, player, range, terrain);

            bool openedChest = false;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (collected[i] == 0) continue;
                switch ((PickupType)types[i])
                {
                    case PickupType.XP: xpValue += values[i]; break;
                    case PickupType.Gold: goldValue += values[i]; break;
                    case PickupType.Heal: healValue += values[i]; break;
                    case PickupType.MagnetAll: magnetCollected = true; break;
                    case PickupType.FreeChest:
                        if (openedChest || openFreeChest?.Invoke(Mathf.Max(1, Mathf.FloorToInt(values[i]))) != true) continue;
                        openedChest = true;
                        break;
                }
                Remove(i);
            }
            StackLanded(dt);
            if (magnetCollected)
                for (int i = 0; i < Count; i++)
                    if (types[i] == (byte)PickupType.XP) isMagnetized[i] = 1;
        }

        private readonly NearbyLoot<int> nearby;
        private bool stackPending;

        // Use the same tiers as BuildVisuals. The three spinning coin frames
        // belong to one icon. Lock each stack's starting tier for this sweep.
        private static int GemTier(float value) => value >= 50f ? 2 : value >= 10f ? 1 : 0;
        private static bool GoldPile(float value) => value >= 8f;

        private void StackLanded(float dt)
        {
            if (!stackPending || !nearby.Begin(Count - chestCount, dt)) return;
            stackPending = false;
            for (int i = 0; i < Count; i++)
            {
                if (falling[i] != 0) { stackPending = true; continue; }
                if (speeds[i] > 0f || isMagnetized[i] != 0 || motion[i].recoil > 0f) continue;
                int icon = (PickupType)types[i] switch
                {
                    PickupType.XP => GemTier(values[i]),
                    PickupType.Gold => GoldPile(values[i]) ? 7 : 4,
                    PickupType.Heal => 8,
                    _ => -1
                };
                if (icon < 0) continue;
                int target = nearby.FindOrAdd(i, positions[i], icon);
                if (target < 0) continue;
                float sum = values[target] + values[i];
                if (!float.IsFinite(sum)) continue;
                values[target] = sum;
                Remove(i--);
            }
        }

        private void Remove(int index)
        {
            FlushPairs();
            if (types[index] == (byte)PickupType.XP) xpCount--;
            if (types[index] == (byte)PickupType.Gold) goldCount--;
            if (IsChest((PickupType)types[index])) chestCount--;
            packedCount = -1;
            int last = --Count;
            if (index != last)
            {
                positions[index] = positions[last];
                values[index] = values[last];
                speeds[index] = speeds[last];
                motion[index] = motion[last];
                groundY[index] = groundY[last];
                types[index] = types[last];
                isMagnetized[index] = isMagnetized[last];
                falling[index] = falling[last];
                collected[index] = collected[last];
            }
        }

        private void BuildInstances(float3 view, float3 forward, bool orthographic, float time)
        {
            new BuildVisuals
            {
                positions = positions, values = values, falling = falling, speeds = speeds, types = types,
                motion = motion, billboards = billboardGpu, chest = chestGpu, chestScale = chestScale, chestCenter = chestCenter,
                counts = drawCounts, count = Count, time = time,
                view = view, forward = forward,
                orthographic = orthographic
            }.Schedule().Complete();
        }

        public void Draw(Camera camera, Bounds bounds, float time)
        {
            FlushPairs();
            if (!camera) return;
            if (Count == 0)
            {
                if (!NeedsFirstDraw || billboardGpu.Length == 0) return;
                // Submit a degenerate quad once so the first loot burst doesn't create
                // the graphics pipeline. No pickup is inserted into gameplay or saves.
                // The persistent array is zero-initialized until BuildInstances runs.
                billboards.Draw(billboardGpu, 1, camera, bounds);
                NeedsFirstDraw = false;
                return;
            }
            NeedsFirstDraw = false;
            BuildInstances(camera.transform.position, camera.transform.forward, camera.orthographic, time);
            billboards.Draw(billboardGpu, drawCounts[0], camera, bounds);
            chest?.Draw(chestGpu, drawCounts[1], camera, bounds);
        }

        public List<XPGemManager.Gem> Capture()
        {
            FlushPairs();
            var saved = new List<XPGemManager.Gem>(Count);
            for (int i = 0; i < Count; i++)
                saved.Add(new XPGemManager.Gem
                {
                    position = positions[i], xp = values[i], pullSpeed = speeds[i],
                    falling = falling[i] != 0, nativeMotion = true, nativeVelocity = motion[i].velocity,
                    nativeBounce = motion[i].flight, nativeRecoil = motion[i].recoil, nativePhase = motion[i].phase,
                    groundY = groundY[i], pickupType = types[i], magnetized = isMagnetized[i] != 0
                });
            return saved;
        }

        public void Restore(List<XPGemManager.Gem> saved)
        {
            FlushPairs();
            packedCount = -1;
            nearby.Reset();
            Count = xpCount = goldCount = chestCount = 0;
            if (saved == null) return;
            foreach (var gem in saved)
            {
                if (gem.pickupType == (byte)PickupType.OpenedChest) continue;
                int index = Count;
                if (!Spawn((PickupType)gem.pickupType, gem.position, gem.xp, gem.groundY, gem.falling) ||
                    Count == index) continue;
                speeds[index] = gem.pullSpeed;
                if (gem.nativeMotion)
                    motion[index] = new Kinematics
                    {
                        velocity = gem.nativeVelocity, recoil = gem.nativeRecoil,
                        flight = gem.nativeBounce, phase = gem.nativePhase
                    };
                else if (gem.falling)
                {
                    var state = motion[index];
                    state.velocity = new float3(0,-2f,0);
                    state.flight = 1;
                    motion[index] = state;
                }
                isMagnetized[index] = gem.magnetized || gem.pullSpeed > 0f ? (byte)1 : (byte)0;
            }
        }

        public void Dispose()
        {
            pendingCount = 0;
            pending.Dispose();
            destinations.Dispose();
            batches.Dispose();
            positions.Dispose();
            values.Dispose();
            speeds.Dispose();
            motion.Dispose();
            groundY.Dispose();
            types.Dispose();
            isMagnetized.Dispose();
            falling.Dispose();
            collected.Dispose();
            billboardGpu.Dispose(); chestGpu.Dispose(); drawCounts.Dispose();
            billboards.Dispose(); chest?.Dispose();
        }

        [BurstCompile]
        private struct MovePickups : IJobParallelFor
        {
            public NativeArray<float3> positions;
            public NativeArray<float> speeds;
            public NativeArray<Kinematics> motion;
            [ReadOnly] public NativeArray<float> groundY, terrain;
            public float2 terrainOrigin;
            public int width, depth;
            [ReadOnly] public NativeArray<byte> magnetized, types;
            public NativeArray<byte> falling;
            [WriteOnly] public NativeArray<byte> collected;
            public float3 player;
            public float dt, rangeSquared;

            public void Execute(int i)
            {
                collected[i] = 0;
                if (types[i] == (byte)PickupType.OpenedChest) return;
                float3 point = positions[i];
                var state = motion[i];
                var type = (PickupType)types[i];
                bool magnet = magnetized[i] != 0 && !IsChest(type);
                if (falling[i] != 0 && !magnet)
                {
                    float3 previous = point;
                    state.velocity.y -= 16f * dt;
                    point += state.velocity * dt;
                    int cell = HordeEnvironmentGrid.Cell(point,terrainOrigin,width,depth);
                    if (width > 0 && cell < 0)
                    {
                        point.xz = previous.xz;
                        state.velocity.xz = 0;
                    }
                    float sampled = cell >= 0 ? terrain[cell] : float.NaN;
                    float floor = math.isfinite(sampled) ? sampled + .25f : groundY[i];
                    if (point.y <= floor)
                    {
                        point.y = floor;
                        if (state.flight == 0 && (type is PickupType.XP or PickupType.Gold))
                        {
                            state.flight = 1;
                            state.velocity.y = math.abs(state.velocity.y)*.35f;
                            state.velocity.xz *= .55f;
                        }
                        else
                        {
                            state.velocity = 0;
                            falling[i] = 0;
                        }
                    }
                    motion[i] = state;
                    positions[i] = point;
                    if (falling[i] != 0) return;
                }
                else if (magnet)
                    falling[i] = 0;

                float3 toward = player - point;
                float squared = math.lengthsq(toward);
                if (IsChest(type))
                {
                    if (squared <= .81f) collected[i] = 1;
                    return;
                }
                if (squared > .36f)
                {
                    if (!magnet && speeds[i] <= 0f && state.recoil <= 0f && squared > rangeSquared) return;
                    float distance = math.sqrt(squared);
                    float3 direction = toward / distance;
                    if (state.recoil < RecoilTime)
                    {
                        float recoil = math.min(dt,RecoilTime-state.recoil);
                        state.recoil += recoil;
                        motion[i] = state;
                        positions[i] = point - direction * (recoil * 1.85f);
                        return;
                    }
                    speeds[i] = math.min(24f, math.max(1.1f, speeds[i]) + 22f * dt);
                    float step = math.min(distance, speeds[i] * dt);
                    point += direction * step;
                    if (magnet && (type is PickupType.XP or PickupType.Gold) && distance > 1f)
                        point += new float3(-direction.z, 0f, direction.x) * (.38f * step);
                    positions[i] = point;
                    squared = math.distancesq(point, player);
                }
                if (squared <= .36f) collected[i] = 1;
            }
        }

        [BurstCompile]
        private struct BuildVisuals : IJob
        {
            [ReadOnly] public NativeArray<float3> positions;
            [ReadOnly] public NativeArray<byte> falling, types;
            [ReadOnly] public NativeArray<float> speeds, values;
            [ReadOnly] public NativeArray<Kinematics> motion;
            [WriteOnly] public NativeArray<HordeGpuInstance> billboards, chest;
            public float chestScale;
            public float3 chestCenter;
            [WriteOnly] public NativeArray<int> counts;
            public float3 view, forward;
            public bool orthographic;
            public int count;
            public float time;
            public void Execute()
            {
                int sprites = 0, chests = 0;
                for (int i = 0; i < count; i++)
                {
                    float3 point = positions[i];
                    var type = (PickupType)types[i];
                    if (!IsChest(type) && falling[i] == 0 && speeds[i] <= 0f)
                        point.y += math.sin(time * 4f + motion[i].phase) * .055f;
                    if (IsChest(type))
                    {
                        quaternion chestRotation = quaternion.RotateY(i * 2.4f);
                        chest[chests++] = new HordeGpuInstance
                        {
                            matrix = float4x4.TRS(point - math.rotate(chestRotation, chestCenter * chestScale),
                                chestRotation, new float3(chestScale))
                        };
                        continue;
                    }
                    quaternion rotation = quaternion.LookRotationSafe(orthographic ? -forward : view - point, math.up());
                    float size = .46f;
                    int tile;
                    if (type == PickupType.XP)
                    {
                        tile = GemTier(values[i]);
                        size += tile * .10f;
                    }
                    else if (type == PickupType.Gold)
                    {
                        int spin = (int)(time * 9f + motion[i].phase) & 3;
                        tile = GoldPile(values[i]) ? 7 : 4 + (spin == 3 ? 1 : spin);
                        size = tile == 7 ? .54f : .43f;
                    }
                    else tile = 3;
                    billboards[sprites++] = new HordeGpuInstance
                    {
                        matrix = float4x4.TRS(point, rotation, new float3(size)),
                        pose = new float4(tile, type == PickupType.Heal ? 1f : 0f, 0f, 0f)
                    };
                }
                counts[0] = sprites;
                counts[1] = chests;
            }
        }
    }
}
