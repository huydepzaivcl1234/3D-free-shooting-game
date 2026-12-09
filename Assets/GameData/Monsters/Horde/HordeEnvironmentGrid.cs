using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal struct HordeEnvironmentGrid : IDisposable
    {
        internal const float CellSize = .5f;
        internal NativeArray<float> groundHeights;
        internal NativeArray<float3> groundNormals;
        internal const int MaximumCircleObstacles = 512;
        internal NativeArray<byte> wallFlags;
        internal NativeArray<ushort> obstacleCells;
        internal NativeArray<float4> circleObstacles;
        internal float2 origin;
        internal int width, depth;

        internal static HordeEnvironmentGrid Bake(Bounds bounds, int layers)
        {
            var grid = new HordeEnvironmentGrid
            {
                origin = new float2(bounds.min.x, bounds.min.z),
                width = Mathf.CeilToInt(bounds.size.x / CellSize),
                depth = Mathf.CeilToInt(bounds.size.z / CellSize)
            };
            int count = checked(grid.width * grid.depth);
            try
            {
                grid.groundHeights = new NativeArray<float>(count, Allocator.Persistent);
                grid.groundNormals = new NativeArray<float3>(count, Allocator.Persistent);
                grid.wallFlags = new NativeArray<byte>(count, Allocator.Persistent);
                grid.obstacleCells = new NativeArray<ushort>(count, Allocator.Persistent);
                grid.circleObstacles = new NativeArray<float4>(MaximumCircleObstacles, Allocator.Persistent);
                using var allocatedCommands = new NativeArray<RaycastCommand>(count, Allocator.TempJob);
                var commands = allocatedCommands;
                using var hits = new NativeArray<RaycastHit>(count, Allocator.TempJob);
                var filter = new QueryParameters(layers, false, QueryTriggerInteraction.Ignore, false);
                for (int i = 0; i < count; i++)
                {
                    Vector3 point = new(grid.origin.x + (i % grid.width + .5f) * CellSize,
                        bounds.max.y + 2f, grid.origin.y + (i / grid.width + .5f) * CellSize);
                    commands[i] = new RaycastCommand(point, Vector3.down, filter, bounds.size.y + 4f);
                }

                Physics.SyncTransforms();
                RaycastCommand.ScheduleBatch(commands, hits, 128, 1).Complete();
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    bool found = hit.colliderEntityId != EntityId.None;
                    grid.groundHeights[i] = found ? hit.point.y : float.NaN;
                    grid.groundNormals[i] = found ? (float3)hit.normal : math.up();
                }
                for (int z = 0; z < grid.depth; z++)
                    for (int x = 0; x < grid.width; x++)
                    {
                        int i = z * grid.width + x;
                        float h = grid.groundHeights[i];
                        if (x > 0 && grid.groundHeights[i - 1] > h + .6f) grid.wallFlags[i] |= 1;
                        if (x + 1 < grid.width && grid.groundHeights[i + 1] > h + .6f) grid.wallFlags[i] |= 2;
                        if (z > 0 && grid.groundHeights[i - grid.width] > h + .6f) grid.wallFlags[i] |= 4;
                        if (z + 1 < grid.depth && grid.groundHeights[i + grid.width] > h + .6f) grid.wallFlags[i] |= 8;
                    }
                return grid;
            }
            catch { grid.Dispose(); throw; }
        }

        internal static int Cell(float3 p, float2 origin, int width, int depth)
        {
            int2 c = (int2)math.floor((p.xz - origin) / CellSize);
            return math.all(c >= 0) && c.x < width && c.y < depth ? c.y * width + c.x : -1;
        }

        internal void SetCircleObstacles(Vector4[] points, int count, float largestBody)
        {
            for (int i=0; i<obstacleCells.Length; i++) obstacleCells[i] = 0;
            for (int i=0; i<count; i++)
            {
                float4 point = points[i];
                circleObstacles[i] = point;
                float pad = point.w + largestBody + .5f;
                int2 min = math.max(0,(int2)math.floor((point.xz-origin-pad)/CellSize));
                int2 max = math.min(new int2(width-1,depth-1),(int2)math.floor((point.xz-origin+pad)/CellSize));
                for (int z=min.y; z<=max.y; z++)
                    for (int x=min.x; x<=max.x; x++)
                    {
                        int cell = z*width+x;
                        int previous = obstacleCells[cell]-1;
                        float2 center = origin + (new float2(x,z)+.5f)*CellSize;
                        if (previous<0 || math.distancesq(center,point.xz)<math.distancesq(center,circleObstacles[previous].xz))
                            obstacleCells[cell] = (ushort)(i+1);
                    }
            }
        }

        internal float Ground(float3 p)
        {
            int i = Cell(p, origin, width, depth);
            return i < 0 ? float.NaN : groundHeights[i];
        }

        internal float3 GroundNormal(float3 p)
        {
            int i = Cell(p, origin, width, depth);
            return i < 0 || !groundNormals.IsCreated ? math.up() : groundNormals[i];
        }

        public void Dispose()
        {
            if (groundHeights.IsCreated) groundHeights.Dispose();
            if (groundNormals.IsCreated) groundNormals.Dispose();
            if (wallFlags.IsCreated) wallFlags.Dispose();
            if (obstacleCells.IsCreated) obstacleCells.Dispose();
            if (circleObstacles.IsCreated) circleObstacles.Dispose();
        }
    }

    public sealed partial class TerrainGenerator
    {
        internal Bounds HordeBakeBounds => new(
            transform.position + new Vector3(worldSize * .5f, maxHeight * .5f, worldSize * .5f),
            new Vector3(worldSize, maxHeight + 20f, worldSize));
    }
}
