using System;
using UnityEngine;

namespace MiningSimulator.Ores
{
    // Index only surviving stacks. A forward sweep can swap an unvisited tail
    // into a removed slot without invalidating any links already in the grid.
    internal sealed class NearbyLoot<TKey> where TKey : IEquatable<TKey>
    {
        internal const int Threshold = 24;
        private const float Radius = 1.5f;
        private struct Entry
        {
            public Vector3 point;
            public TKey key;
            public int next;
        }

        private readonly int[] heads = new int[512];
        private Entry[] entries;
        private float delay, grace;

        internal NearbyLoot(int capacity) => entries = new Entry[capacity];

        internal void Reset()
        {
            Array.Clear(entries, 0, entries.Length);
            delay = grace = 0f;
        }

        internal bool Begin(int count, float dt)
        {
            // Keep grouping the last landings of a burst even if the first pass
            // brought the visible count below the threshold.
            grace = count >= Threshold ? 1.5f : grace - dt;
            delay -= dt;
            if (count < 2 || grace <= 0f || delay > 0f) return false;
            delay = .25f;
            Array.Clear(heads, 0, heads.Length);
            if (count > entries.Length) Array.Resize(ref entries, Mathf.NextPowerOfTwo(count));
            return true;
        }

        private static int Bucket(int x, int z) => unchecked((x * 73856093 ^ z * 19349663) & 511);

        internal int FindOrAdd(int index, Vector3 point, TKey key)
        {
            int x = Mathf.FloorToInt(point.x / Radius), z = Mathf.FloorToInt(point.z / Radius);
            int best = -1;
            float nearest = Radius * Radius;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int head = heads[Bucket(x + dx, z + dz)];
                while (head != 0)
                {
                    int i = head - 1;
                    ref var entry = ref entries[i];
                    head = entry.next;
                    float distance = (entry.point - point).sqrMagnitude;
                    if (distance > nearest || !entry.key.Equals(key)) continue;
                    nearest = distance;
                    best = i;
                }
            }
            if (best >= 0) return best;
            int cell = Bucket(x, z);
            entries[index] = new Entry { point = point, key = key, next = heads[cell] };
            heads[cell] = index + 1;
            return -1;
        }
    }
}
