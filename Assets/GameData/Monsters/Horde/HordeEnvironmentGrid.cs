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
        internal NativeArray<byte> wallFlags;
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
            grid.groundHeights = new NativeArray<float>(count, Allocator.Persistent);
            grid.wallFlags = new NativeArray<byte>(count, Allocator.Persistent);
            try
            {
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
                    grid.groundHeights[i] = hits[i].colliderEntityId == EntityId.None ? float.NaN : hits[i].point.y;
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

        internal float Ground(float3 p)
        {
            int i = Cell(p, origin, width, depth);
            return i < 0 ? float.NaN : groundHeights[i];
        }

        public void Dispose()
        {
            if (groundHeights.IsCreated) groundHeights.Dispose();
            if (wallFlags.IsCreated) wallFlags.Dispose();
        }
    }

    public sealed partial class TerrainGenerator
    {
        internal Bounds HordeBakeBounds => new(
            transform.position + new Vector3(worldSize * .5f, maxHeight * .5f, worldSize * .5f),
            new Vector3(worldSize, maxHeight + 20f, worldSize));
    }
}
