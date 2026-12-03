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
    public enum PickupType : byte { XP, Gold, MagnetAll, FreeChest, OpenedChest }

    internal sealed class PickupManager : IDisposable
    {
        private static readonly ProfilerMarker Marker = new("Horde.NativePickups");
        private const float FallDuration = .55f;
        private const int ChestReserve = 64;
        private readonly int ordinaryCapacity;
        private NativeArray<float3> positions;
        private NativeArray<float> values;
        private NativeArray<float> speeds;
        private NativeArray<float> ages;
        private NativeArray<float> fallStart;
        private NativeArray<float> groundY;
        private NativeArray<byte> types;
        private NativeArray<byte> isMagnetized;
        private NativeArray<byte> falling;
        private NativeArray<byte> collected;
        private readonly NativeArray<HordeGpuInstance> xpGpu, goldGpu, magnetGpu, chestGpu;
        private readonly NativeArray<int> drawCounts;
        private readonly HordeIndirectBatch xp, gold, magnet, chest;
        private readonly float chestScale;
        private readonly float3 chestCenter;
        public int Count { get; private set; }

        public PickupManager(int capacity, GameObject chestPrefab = null)
        {
            ordinaryCapacity = capacity;
            if (chestPrefab) capacity += ChestReserve;
            var shard = Resources.Load<GameObject>("Megabonk_XP_Shard_2D");
            var filter = shard ? shard.GetComponentInChildren<MeshFilter>() : null;
            var view = shard ? shard.GetComponentInChildren<MeshRenderer>() : null;
            var mesh = filter ? filter.sharedMesh : HordeEffectMesh.Octahedron("Horde XP gem");
            xp = new HordeIndirectBatch(mesh, capacity, view ? view.sharedMaterial.mainTexture : null,
                view ? Color.white : new Color(.48f, .3f, 1f), ownMesh: !filter, cutoff: .2f);
            gold = new HordeIndirectBatch(HordeEffectMesh.Octahedron("Horde gold"), capacity, null,
                new Color(1f, .73f, .18f), ownMesh: true);
            magnet = new HordeIndirectBatch(HordeEffectMesh.Octahedron("Horde magnet"), capacity, null,
                new Color(.95f, .23f, .35f), ownMesh: true);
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
            ages = new NativeArray<float>(capacity, Allocator.Persistent);
            fallStart = new NativeArray<float>(capacity, Allocator.Persistent);
            groundY = new NativeArray<float>(capacity, Allocator.Persistent);
            types = new NativeArray<byte>(capacity, Allocator.Persistent);
            isMagnetized = new NativeArray<byte>(capacity, Allocator.Persistent);
            falling = new NativeArray<byte>(capacity, Allocator.Persistent);
            collected = new NativeArray<byte>(capacity, Allocator.Persistent);
            xpGpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
            goldGpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
            magnetGpu = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
            chestGpu = new NativeArray<HordeGpuInstance>(chest != null ? capacity : 1, Allocator.Persistent);
            drawCounts = new NativeArray<int>(4, Allocator.Persistent);
        }

        public bool Spawn(PickupType type, float3 point, float value, float floor, bool drop)
        {
            if (!float.IsFinite(value) || value <= 0f || type > PickupType.OpenedChest || type >= PickupType.FreeChest && chest == null) return false;
            if (Count >= (type >= PickupType.FreeChest ? positions.Length : ordinaryCapacity))
            {
                for (int i = 0; i < Count; i++)
                {
                    if (types[i] != (byte)type) continue;
                    values[i] += value;
                    return true;
                }
                return false;
            }
            int index = Count++;
            positions[index] = point;
            values[index] = value;
            speeds[index] = ages[index] = 0f;
            falling[index] = drop ? (byte)1 : (byte)0;
            fallStart[index] = point.y;
            groundY[index] = floor;
            types[index] = (byte)type;
            isMagnetized[index] = collected[index] = 0;
            return true;
        }

        public void MagnetizeAll()
        {
            for (int i = 0; i < Count; i++)
                if (types[i] < (byte)PickupType.FreeChest) isMagnetized[i] = 1;
        }

        public void Step(float dt, float3 player, float range, out float xpValue, out float goldValue, Func<bool> openFreeChest = null)
        {
            xpValue = goldValue = 0f;
            if (Count == 0 || dt <= 0f) return;
            using (Marker.Auto())
                new MovePickups
                {
                    positions = positions, speeds = speeds, ages = ages, falling = falling, fallStart = fallStart, types = types,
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
                    case PickupType.MagnetAll: magnetize = true; break;
                    case PickupType.FreeChest:
                        if (openedChest || openFreeChest?.Invoke() != true) continue;
                        openedChest = true;
                        if (--values[i] > 0f) continue;
                        types[i] = (byte)PickupType.OpenedChest;
                        values[i] = 1f;
                        continue;
                }
                Remove(i);
            }
            if (magnetize) MagnetizeAll();
        }

        private void Remove(int index)
        {
            int last = --Count;
            if (index != last)
            {
                positions[index] = positions[last];
                values[index] = values[last];
                speeds[index] = speeds[last];
                ages[index] = ages[last];
                fallStart[index] = fallStart[last];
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
                positions = positions, falling = falling, speeds = speeds, types = types, xp = xpGpu,
                gold = goldGpu, magnet = magnetGpu, chest = chestGpu, chestScale = chestScale, chestCenter = chestCenter,
                counts = drawCounts, count = Count, time = time,
                view = camera.transform.position, forward = camera.transform.forward,
                orthographic = camera.orthographic
            }.Schedule().Complete();
            xp.Draw(xpGpu, drawCounts[0], camera, bounds);
            gold.Draw(goldGpu, drawCounts[1], camera, bounds);
            magnet.Draw(magnetGpu, drawCounts[2], camera, bounds);
            chest?.Draw(chestGpu, drawCounts[3], camera, bounds);
        }

        public List<XPGemManager.Gem> Capture()
        {
            var saved = new List<XPGemManager.Gem>(Count);
            for (int i = 0; i < Count; i++)
                saved.Add(new XPGemManager.Gem
                {
                    position = positions[i], xp = values[i], pullSpeed = speeds[i],
                    falling = falling[i] != 0, fallTime = ages[i], fallStartY = fallStart[i],
                    groundY = groundY[i], pickupType = types[i], magnetized = isMagnetized[i] != 0
                });
            return saved;
        }

        public void Restore(List<XPGemManager.Gem> saved)
        {
            Count = 0;
            if (saved == null) return;
            foreach (var gem in saved)
            {
                int index = Count;
                if (!Spawn((PickupType)gem.pickupType, gem.position, gem.xp, gem.groundY, gem.falling) ||
                    Count == index) continue;
                speeds[index] = gem.pullSpeed;
                ages[index] = gem.fallTime;
                fallStart[index] = gem.fallStartY;
                isMagnetized[index] = gem.magnetized || gem.pullSpeed > 0f ? (byte)1 : (byte)0;
            }
        }

        public void Dispose()
        {
            positions.Dispose();
            values.Dispose();
            speeds.Dispose();
            ages.Dispose();
            fallStart.Dispose();
            groundY.Dispose();
            types.Dispose();
            isMagnetized.Dispose();
            falling.Dispose();
            collected.Dispose();
            xpGpu.Dispose(); goldGpu.Dispose(); magnetGpu.Dispose(); chestGpu.Dispose(); drawCounts.Dispose();
            xp.Dispose(); gold.Dispose(); magnet.Dispose(); chest?.Dispose();
        }

        [BurstCompile]
        private struct MovePickups : IJobParallelFor
        {
            public NativeArray<float3> positions;
            public NativeArray<float> speeds, ages;
            [ReadOnly] public NativeArray<float> fallStart, groundY;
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
                if (falling[i] != 0)
                {
                    float t = math.saturate((ages[i] += dt) / FallDuration);
                    point.y = math.lerp(fallStart[i], groundY[i], t * t);
                    positions[i] = point;
                    if (t < 1f && magnetized[i] == 0) return;
                    falling[i] = 0;
                }
                float3 toward = player - point;
                float squared = math.lengthsq(toward);
                if (types[i] == (byte)PickupType.FreeChest)
                {
                    if (squared <= .81f) collected[i] = 1;
                    return;
                }
                if (squared > .36f)
                {
                    if (magnetized[i] == 0 && speeds[i] <= 0f && squared > rangeSquared) return;
                    speeds[i] = math.min(18f, math.max(.9f, speeds[i]) + 14f * dt);
                    float distance = math.sqrt(squared);
                    point += toward * (math.min(distance, speeds[i] * dt) / distance);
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
            [ReadOnly] public NativeArray<float> speeds;
            [WriteOnly] public NativeArray<HordeGpuInstance> xp, gold, magnet, chest;
            public float chestScale;
            public float3 chestCenter;
            [WriteOnly] public NativeArray<int> counts;
            public float3 view, forward;
            public bool orthographic;
            public int count;
            public float time;
            public void Execute()
            {
                int a = 0, b = 0, c = 0, d = 0;
                float bob = math.sin(time * 3f) * .12f;
                quaternion align = quaternion.RotateX(math.PI * .5f);
                for (int i = 0; i < count; i++)
                {
                    float3 point = positions[i];
                    var type = (PickupType)types[i];
                    if (type != PickupType.OpenedChest && falling[i] == 0 && speeds[i] <= 0f) point.y += bob;
                    if (type >= PickupType.FreeChest)
                    {
                        quaternion chestRotation = quaternion.RotateY(i * 2.4f);
                        chest[d++] = new HordeGpuInstance
                        {
                            matrix = float4x4.TRS(point - math.rotate(chestRotation, chestCenter * chestScale),
                                chestRotation, new float3(chestScale))
                        };
                        continue;
                    }
                    quaternion rotation = type == PickupType.XP
                        ? math.mul(quaternion.LookRotationSafe(orthographic ? -forward : view - point, math.up()), align)
                        : quaternion.RotateY(time * 2.7f + i);
                    float3 scale = type == PickupType.XP ? new float3(.85f) :
                        type == PickupType.Gold ? new float3(.2f, .2f, .07f) : new float3(.23f);
                    var instance = new HordeGpuInstance { matrix = float4x4.TRS(point, rotation, scale) };
                    if (type == PickupType.XP) xp[a++] = instance;
                    else if (type == PickupType.Gold) gold[b++] = instance;
                    else magnet[c++] = instance;
                }
                counts[0] = a; counts[1] = b; counts[2] = c; counts[3] = d;
            }
        }
    }
}
