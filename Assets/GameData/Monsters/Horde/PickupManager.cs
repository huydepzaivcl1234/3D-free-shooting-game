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
    public enum PickupType : byte { XP, Gold, MagnetAll, FreeChest, OpenedChest, Heal }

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

        public PickupManager(int capacity, GameObject chestPrefab = null)
        {
            ordinaryCapacity = capacity;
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
            positions = new NativeArray<float3>(capacity, Allocator.Persistent);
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
        }

        private static Mesh BuildBillboard()
        {
            var mesh = new Mesh { name = "Pickup billboard" };
            mesh.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(.5f,-.5f),
                new Vector3(.5f,.5f), new Vector3(-.5f,.5f) };
            mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            mesh.triangles = new[] { 0,2,1,0,3,2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        public bool Spawn(PickupType type, float3 point, float value, float floor, bool drop)
        {
            if (!float.IsFinite(value) || value <= 0f || type > PickupType.Heal || IsChest(type) && chest == null) return false;
            if ((type == PickupType.XP && xpCount >= 200) || (type == PickupType.Gold && goldCount >= GoldLimit))
            {
                float nearest = float.PositiveInfinity;
                int target = -1;
                for (int i = 0; i < Count; i++)
                {
                    if (types[i] != (byte)type) continue;
                    float distance = math.distancesq(point, positions[i]);
                    if (distance >= nearest) continue;
                    nearest = distance;
                    target = i;
                }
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

        public void Step(float dt, float3 player, float range, out float xpValue, out float goldValue, out float healValue, Func<bool> openFreeChest = null,
            HordeEnvironmentGrid terrain = default)
        {
            xpValue = goldValue = healValue = 0f;
            if (Count == 0 || dt <= 0f) return;
            using (Marker.Auto())
                new MovePickups
                {
                    positions = positions, speeds = speeds, motion = motion, falling = falling, types = types,
                    terrain = terrain.groundHeights.IsCreated ? terrain.groundHeights : groundY,
                    terrainOrigin = terrain.origin, width = terrain.width, depth = terrain.depth,
                    groundY = groundY, magnetized = isMagnetized, collected = collected, player = player,
                    rangeSquared = range * range, dt = dt
                }.Schedule(Count, 64).Complete();

            bool magnetize = false, openedChest = false;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (collected[i] == 0) continue;
                switch ((PickupType)types[i])
                {
                    case PickupType.XP: xpValue += values[i]; break;
                    case PickupType.Gold: goldValue += values[i]; break;
                    case PickupType.Heal: healValue += values[i]; break;
                    case PickupType.MagnetAll: magnetize = true; break;
                    case PickupType.FreeChest:
                        if (openedChest || openFreeChest?.Invoke() != true) continue;
                        openedChest = true;
                        if (--values[i] > 0f) continue;
                        break;
                }
                Remove(i);
            }
            if (magnetize)
                for (int i = 0; i < Count; i++)
                    if (types[i] == (byte)PickupType.XP) isMagnetized[i] = 1;
        }

        private void Remove(int index)
        {
            if (types[index] == (byte)PickupType.XP) xpCount--;
            if (types[index] == (byte)PickupType.Gold) goldCount--;
            if (IsChest((PickupType)types[index])) chestCount--;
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

        public void Draw(Camera camera, Bounds bounds, float time)
        {
            if (Count == 0 || !camera) return;
            new BuildVisuals
            {
                positions = positions, values = values, falling = falling, speeds = speeds, types = types,
                motion = motion, billboards = billboardGpu, chest = chestGpu, chestScale = chestScale, chestCenter = chestCenter,
                counts = drawCounts, count = Count, time = time,
                view = camera.transform.position, forward = camera.transform.forward,
                orthographic = camera.orthographic
            }.Schedule().Complete();
            billboards.Draw(billboardGpu, drawCounts[0], camera, bounds);
            chest?.Draw(chestGpu, drawCounts[1], camera, bounds);
        }

        public List<XPGemManager.Gem> Capture()
        {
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
                        tile = values[i] >= 50f ? 2 : values[i] >= 10f ? 1 : 0;
                        size += tile * .10f;
                    }
                    else if (type == PickupType.Gold)
                    {
                        int spin = (int)(time * 9f + motion[i].phase) & 3;
                        tile = values[i] >= 8f ? 7 : 4 + (spin == 3 ? 1 : spin);
                        size = tile == 7 ? .54f : .43f;
                    }
                    else tile = 3;
                    billboards[sprites++] = new HordeGpuInstance
                    {
                        matrix = float4x4.TRS(point, rotation, new float3(size)),
                        pose = new float4(tile,0,0,0)
                    };
                }
                counts[0] = sprites;
                counts[1] = chests;
            }
        }
    }
}
