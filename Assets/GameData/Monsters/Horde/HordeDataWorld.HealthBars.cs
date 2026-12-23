using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        // Indexed by stable handle so dense swaps never move the animation state.
        private NativeArray<int> barSlots;
        private NativeArray<float2> barTransitions;
        private PeriodicBarDamage[] pendingBars;
        private NativeList<int> damagedBars;
        private HordeHealthBarRenderer healthBars;

        private void InitializeHealthBars(int capacity)
        {
            pendingBars = new PeriodicBarDamage[capacity];
            barSlots = new NativeArray<int>(capacity, Allocator.Persistent);
            barTransitions = new NativeArray<float2>(capacity, Allocator.Persistent);
            damagedBars = new NativeList<int>(capacity, Allocator.Persistent);
            healthBars = new HordeHealthBarRenderer(capacity + 256);
        }

        internal float DisplayBarRatio(int id, int dense, double now)
        {
            float maximum = maxHPs[dense];
            return pendingBars[id].Display(currentHPs[dense], maximum, now) / maximum;
        }

        private void TrackBarDamage(int id, float previousRatio, float periodicAmount = 0)
        {
            float now = Time.time;
            ref var bar = ref pendingBars[id];
            if (bar.pending > 0)
            {
                float max = maxHPs[denseByHandle[id]];
                previousRatio = bar.Display(previousRatio * max, max, Time.timeAsDouble) / max;
            }
            if (periodicAmount > 0) bar.Record(periodicAmount, Time.timeAsDouble);
            float ghostRatio = previousRatio;
            if (barSlots[id] < 0)
            {
                barSlots[id] = damagedBars.Length;
                damagedBars.AddNoResize(id);
            }
            else
            {
                var transition = barTransitions[id];
                ghostRatio = HordeHealthBarRenderer.GhostAt(transition.x, previousRatio, now - transition.y);
            }
            barTransitions[id] = new float2(ghostRatio, now);
        }

        private void RemoveHealthBar(int id)
        {
            int slot = barSlots[id];
            if (slot < 0) return;
            int last = damagedBars[damagedBars.Length - 1];
            damagedBars.RemoveAtSwapBack(slot);
            barSlots[last] = slot;
            barSlots[id] = -1;
        }

        internal void Heal(int dense, float amount)
        {
            float max = maxHPs[dense];
            float restored = math.min(max, currentHPs[dense] + CombatDamage.NonNegative(amount));
            if (restored <= currentHPs[dense]) return;
            currentHPs[dense] = restored;
            int id = handles[dense].index;
            if (restored >= max) pendingBars[id] = default;
            if (restored >= max && !IsElite(dense)) RemoveHealthBar(id);
            else barTransitions[id] = new float2(restored / max, barTransitions[id].y);
        }

        internal int VisibleBarIndex(int id,float lastVisibleHit)
        {
            int dense=denseByHandle[id];
            // Healing can reset the ghost fill, but never extends the last damage deadline.
            if (affiliations[dense]!=0 || barTransitions[id].y>lastVisibleHit) return dense;
            RemoveHealthBar(id);
            return -1;
        }

        internal float3 HealthBarAnchor(int dense) => positions[dense] +
            new float3(0f, tuning[speciesIds[dense]].barHeight * scales[dense] + .16f, 0f);

        internal void DrawHealthBars(Camera camera, Bounds bounds, UnityEngine.SceneManagement.Scene scene) =>
            healthBars.Draw(camera, bounds, this, damagedBars, barTransitions, scene);

        private void DisposeHealthBars()
        {
            healthBars?.Dispose();
            if (damagedBars.IsCreated) damagedBars.Dispose();
            if (barSlots.IsCreated) barSlots.Dispose();
            if (barTransitions.IsCreated) barTransitions.Dispose();
        }
    }
}
