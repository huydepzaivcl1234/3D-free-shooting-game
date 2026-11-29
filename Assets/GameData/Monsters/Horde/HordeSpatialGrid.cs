using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed class HordeSpatialGrid
    {
        private const float CellSize = 1f;
        private readonly Dictionary<Vector2Int, int> cellHeads = new(4096);
        private int[] nextInCell = new int[4096];

        internal static int Cell(float coordinate) => Mathf.FloorToInt(coordinate / CellSize);

        internal void Rebuild(Vector3[] positions, int count)
        {
            if (count > nextInCell.Length)
                nextInCell = new int[Mathf.NextPowerOfTwo(count)];
            cellHeads.Clear();
            for (int i = 0; i < count; i++)
            {
                var key = new Vector2Int(Cell(positions[i].x), Cell(positions[i].z));
                nextInCell[i] = cellHeads.TryGetValue(key, out int head) ? head : -1;
                cellHeads[key] = i;
            }
        }

        internal int Head(int x, int z) => cellHeads.TryGetValue(new Vector2Int(x, z), out int index) ? index : -1;
        internal int Next(int index) => nextInCell[index];
    }
}
