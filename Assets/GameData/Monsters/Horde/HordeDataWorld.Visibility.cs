using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        private static readonly ProfilerMarker VisibilityMarker = new("Horde.Visibility");
        private readonly Plane[] cameraPlanes = new Plane[6];
        private readonly Vector4[] gpuPlanes = new Vector4[6];
        private NativeArray<float4> frustum;
        private NativeArray<byte> isVisible;
        private NativeList<VisibleInstance> visibleInstances;
        private NativeArray<int> renderStarts, renderCounts;
        private NativeReference<int> frustumCount;
        private bool visibilityReady;
        private int simTick;
        internal bool enableCulling = true;
        internal bool enableHiZ = true;
        internal bool throttleOffscreen = true;
        internal int VisibleCount { get; private set; }

        private struct VisibleInstance
        {
            public int speciesId;
            public HordeGpuInstance instance;
        }

        private void InitializeVisibility(int capacity, int speciesCount)
        {
            frustum = new NativeArray<float4>(6, Allocator.Persistent);
            isVisible = new NativeArray<byte>(capacity, Allocator.Persistent);
            movementDebt = new NativeArray<float>(capacity, Allocator.Persistent);
            visibleInstances = new NativeList<VisibleInstance>(capacity, Allocator.Persistent);
            renderStarts = new NativeArray<int>(speciesCount, Allocator.Persistent);
            renderCounts = new NativeArray<int>(speciesCount, Allocator.Persistent);
            frustumCount = new NativeReference<int>(Allocator.Persistent);
        }

        private void DisposeVisibility()
        {
            if (frustum.IsCreated) frustum.Dispose();
            if (isVisible.IsCreated) isVisible.Dispose();
            if (movementDebt.IsCreated) movementDebt.Dispose();
            if (visibleInstances.IsCreated) visibleInstances.Dispose();
            if (renderStarts.IsCreated) renderStarts.Dispose();
            if (renderCounts.IsCreated) renderCounts.Dispose();
            if (frustumCount.IsCreated) frustumCount.Dispose();
        }

        public void Draw(Camera camera, Bounds bounds, float maxRenderDistance = 120f)
        {
            DrawSkullDeath(camera, bounds);
            if (Count == 0 || !camera)
            {
                VisibleCount = 0;
                visibilityReady = false;
                return;
            }

            if (!enableCulling && renderers.Length == 1)
            {
                VisibleCount = Count;
                visibilityReady = false;
                renderers[0].Draw(gpu, Count, camera, bounds);
                return;
            }

            var hiZ = enableCulling && enableHiZ ? HordeHiZRenderFeature.Request(camera) : null;
            using (VisibilityMarker.Auto())
            {
                if (enableCulling)
                {
                    GeometryUtility.CalculateFrustumPlanes(camera, cameraPlanes);
                    for (int i = 0; i < cameraPlanes.Length; i++)
                    {
                        var p = cameraPlanes[i];
                        frustum[i] = new float4(p.normal.x, p.normal.y, p.normal.z, p.distance);
                        gpuPlanes[i] = new Vector4(p.normal.x, p.normal.y, p.normal.z, p.distance);
                    }
                }

                visibleInstances.Clear();
                var cull = new HordeVisibilityCullJob
                {
                    planes = frustum, gpu = gpu, visibility = isVisible, species = speciesIds, tuning = tuning,
                    cameraPosition = camera.transform.position,
                    maxDistance = maxRenderDistance, testVisibility = enableCulling,
                    output = visibleInstances.AsParallelWriter(), compact = !hiZ
                }.Schedule(Count, 128);
                if (hiZ)
                {
                    new PrepareGpuInput
                    {
                        visibility = isVisible, count = Count, frustumCount = frustumCount,
                        instances = gpu, species = speciesIds, speciesCounts = speciesActiveCounts,
                        output = renderScratch, starts = renderStarts, counts = renderCounts
                    }.Schedule(cull).Complete();
                    // CPU diagnostic/simulation count only. Indirect counts stay on the GPU.
                    VisibleCount = frustumCount.Value;
                    visibilityReady = true;
                    for (int id = 0; id < renderers.Length; id++)
                    {
                        if (renderCounts[id] == 0) continue;
                        var layout = tuning[id];
                        var source = renderers.Length == 1 ? gpu : renderScratch;
                        renderers[id].DrawCulled(source, renderStarts[id], renderCounts[id], camera, bounds,
                            hiZ, gpuPlanes, layout.cullCenter, layout.cullRadius, maxRenderDistance);
                    }
                    return;
                }
                new GroupVisibleInstances
                {
                    visible = visibleInstances, output = renderScratch,
                    starts = renderStarts, counts = renderCounts
                }.Schedule(cull).Complete();
                VisibleCount = visibleInstances.Length;
                visibilityReady = enableCulling;
            }

            for (int i = 0; i < renderers.Length; i++)
                if (renderCounts[i] != 0)
                    renderers[i].Draw(renderScratch, renderCounts[i], camera, bounds, renderStarts[i]);
        }

        [BurstCompile]
        private struct HordeVisibilityCullJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float4> planes;
            [ReadOnly] public NativeArray<HordeGpuInstance> gpu;
            [ReadOnly] public NativeArray<int> species;
            [ReadOnly] public NativeArray<SpeciesParams> tuning;
            [WriteOnly] public NativeArray<byte> visibility;
            public NativeList<VisibleInstance>.ParallelWriter output;
            public float3 cameraPosition;
            public float maxDistance;
            public bool testVisibility;
            public bool compact;

            public void Execute(int index)
            {
                var instance = gpu[index];
                int id = species[index];
                bool visible = true;
                if (testVisibility)
                {
                    var layout = tuning[id];
                    float3 center = math.transform(instance.matrix, layout.cullCenter);
                    float radius = layout.cullRadius * math.length(instance.matrix.c0.xyz);
                    float reach = maxDistance + radius;
                    visible = maxDistance <= 0 || math.distancesq(center, cameraPosition) <= reach * reach;
                    for (int n = 0; visible && n < 6; n++)
                    {
                        var plane = planes[n];
                        visible = math.dot(plane.xyz, center) + plane.w >= -radius;
                    }
                }
                visibility[index] = visible ? (byte)1 : (byte)0;
                if (visible && compact) output.AddNoResize(new VisibleInstance { speciesId = id, instance = instance });
            }
        }

        [BurstCompile]
        private struct PrepareGpuInput : IJob
        {
            [ReadOnly] public NativeArray<byte> visibility;
            [ReadOnly] public NativeArray<HordeGpuInstance> instances;
            [ReadOnly] public NativeArray<int> species, speciesCounts;
            [WriteOnly] public NativeArray<HordeGpuInstance> output;
            [WriteOnly] public NativeReference<int> frustumCount;
            public NativeArray<int> starts, counts;
            public int count;

            public void Execute()
            {
                int visible = 0;
                for (int i = 0; i < count; i++) visible += visibility[i];
                frustumCount.Value = visible;
                if (counts.Length == 1)
                {
                    starts[0] = 0;
                    counts[0] = count;
                    return;
                }

                int offset = 0;
                for (int id = 0; id < counts.Length; id++)
                {
                    starts[id] = offset;
                    offset += speciesCounts[id];
                    counts[id] = 0;
                }
                for (int i = 0; i < count; i++)
                {
                    int id = species[i];
                    output[starts[id] + counts[id]++] = instances[i];
                }
            }
        }

        [BurstCompile]
        private struct GroupVisibleInstances : IJob
        {
            [ReadOnly] public NativeList<VisibleInstance> visible;
            [WriteOnly] public NativeArray<HordeGpuInstance> output;
            public NativeArray<int> starts, counts;

            public void Execute()
            {
                for (int i = 0; i < counts.Length; i++) counts[i] = 0;
                for (int i = 0; i < visible.Length; i++) counts[visible[i].speciesId]++;
                int offset = 0;
                for (int id = 0; id < counts.Length; id++)
                {
                    starts[id] = offset;
                    offset += counts[id];
                    counts[id] = 0;
                }
                for (int i = 0; i < visible.Length; i++)
                {
                    var entry = visible[i];
                    int id = entry.speciesId;
                    int destination = starts[id] + counts[id]++;
                    output[destination] = entry.instance;
                }
            }
        }
    }
}

