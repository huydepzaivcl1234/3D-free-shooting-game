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
        private NativeArray<float4> frustum;
        private NativeArray<byte> isVisible, farLod;
        private NativeArray<float> lodHeight;

        private static bool MatchesClip(HordeVatData lod, HordeVatData source) =>
            lod && lod.mesh && lod.positions && lod.normals && lod.moveFrames == source.moveFrames &&
            lod.attackFrames == source.attackFrames && lod.mesh.subMeshCount == source.mesh.subMeshCount &&
            // Packed animation samples TEXCOORD1.x. Without it all vertices fetch the same texel.
            lod.mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1) &&
            lod.packedVertexWidth == lod.mesh.vertexCount && lod.rowsPerFrame == 1 &&
            lod.positions.width == lod.packedVertexWidth && lod.positions.height == lod.moveFrames + lod.attackFrames &&
            lod.normals.width == lod.positions.width && lod.normals.height == lod.positions.height;
        private NativeArray<int> renderStarts, renderCounts;
        private NativeReference<int> frustumCount;
        private bool visibilityReady;
        private int simTick;
        internal bool enableCulling = true;
        internal bool enableHiZ = true;
        internal bool throttleOffscreen = true;
        internal int VisibleCount { get; private set; }

        private void InitializeVisibility(int capacity, int speciesCount)
        {
            frustum = new NativeArray<float4>(6, Allocator.Persistent);
            isVisible = new NativeArray<byte>(capacity, Allocator.Persistent);
            farLod = new NativeArray<byte>(capacity, Allocator.Persistent);
            lodHeight = new NativeArray<float>(speciesCount, Allocator.Persistent);
            movementDebt = new NativeArray<float>(capacity, Allocator.Persistent);
            renderStarts = new NativeArray<int>(speciesCount * 2, Allocator.Persistent);
            renderCounts = new NativeArray<int>(speciesCount * 2, Allocator.Persistent);
            frustumCount = new NativeReference<int>(Allocator.Persistent);
        }

        private void DisposeVisibility()
        {
            if (frustum.IsCreated) frustum.Dispose();
            if (isVisible.IsCreated) isVisible.Dispose();
            if (farLod.IsCreated) farLod.Dispose();
            if (lodHeight.IsCreated) lodHeight.Dispose();
            if (movementDebt.IsCreated) movementDebt.Dispose();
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

            if (!enableCulling && species.Length == 1 && renderers[1] == null)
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
                    }
                }

                var cull = new HordeVisibilityCullJob
                {
                    planes = frustum, gpu = gpu, visibility = isVisible, species = speciesIds, tuning = tuning,
                    cameraPosition = camera.transform.position, forward = camera.transform.forward,
                    far = farLod, heights = lodHeight, orthographic = camera.orthographic,
                    projection = .5f * math.abs(camera.projectionMatrix.m11),
                    maxDistance = maxRenderDistance, testVisibility = enableCulling
                }.Schedule(Count, 128);
                new PrepareGpuInput
                {
                    visibility = isVisible, far = farLod, count = Count, frustumCount = frustumCount,
                    instances = gpu, species = speciesIds, speciesCounts = speciesActiveCounts,
                    output = renderScratch, starts = renderStarts, counts = renderCounts
                }.Schedule(cull).Complete();
                VisibleCount = frustumCount.Value;
                visibilityReady = enableCulling;
            }

            for (int id = 0; id < renderers.Length; id++)
            {
                int count = renderCounts[id];
                if (count == 0) continue;
                if (hiZ)
                {
                    var layout = tuning[id % species.Length];
                    renderers[id].DrawCulled(renderScratch, renderStarts[id], count, camera, bounds,
                        hiZ, layout.cullCenter, layout.cullRadius);
                }
                else renderers[id].Draw(renderScratch, count, camera, bounds, renderStarts[id]);
            }
        }

        [BurstCompile]
        private struct HordeVisibilityCullJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float4> planes;
            [ReadOnly] public NativeArray<HordeGpuInstance> gpu;
            [ReadOnly] public NativeArray<int> species;
            [ReadOnly] public NativeArray<SpeciesParams> tuning;
            [WriteOnly] public NativeArray<byte> visibility;
            public float3 cameraPosition, forward;
            public NativeArray<byte> far;
            [ReadOnly] public NativeArray<float> heights;
            public float projection;
            public bool orthographic;
            public float maxDistance;
            public bool testVisibility;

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
                if (visible && heights[id] > 0f)
                {
                    // Projected height as a fraction of the viewport. Keep the previous tier in the gap.
                    float3 center = math.transform(instance.matrix, tuning[id].cullCenter);
                    float depth = orthographic ? 1f : math.max(.01f, math.dot(center - cameraPosition, forward));
                    float height = heights[id] * math.length(instance.matrix.c1.xyz) * projection;
                    far[index] = (byte)(height < depth * (far[index] == 0 ? .074f : .09f) ? 1 : 0);
                }
                visibility[index] = visible ? (byte)1 : (byte)0;
            }
        }

        [BurstCompile]
        private struct PrepareGpuInput : IJob
        {
            [ReadOnly] public NativeArray<byte> visibility, far;
            [ReadOnly] public NativeArray<HordeGpuInstance> instances;
            [ReadOnly] public NativeArray<int> species, speciesCounts;
            [WriteOnly] public NativeArray<HordeGpuInstance> output;
            [WriteOnly] public NativeReference<int> frustumCount;
            public NativeArray<int> starts, counts;
            public int count;

            public void Execute()
            {
                // Near and far fill opposite ends of each species range in the same scratch buffer.
                int visible = 0;
                int offset = 0;
                for (int id = 0; id < speciesCounts.Length; id++)
                {
                    starts[id] = offset;
                    offset += speciesCounts[id];
                    starts[id + speciesCounts.Length] = offset;
                    counts[id] = counts[id + speciesCounts.Length] = 0;
                }
                for (int i = 0; i < count; i++)
                {
                    if (visibility[i] == 0) continue;
                    int id = species[i];
                    if (far[i] == 0) output[starts[id] + counts[id]++] = instances[i];
                    else
                    {
                        int tail = id + speciesCounts.Length;
                        output[--starts[tail]] = instances[i];
                        counts[tail]++;
                    }
                    visible++;
                }
                frustumCount.Value = visible;
            }
        }
    }
}
