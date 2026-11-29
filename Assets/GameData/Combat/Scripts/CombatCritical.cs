using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal static class CombatCritical
    {
        public static int RollTier(float chance, float roll)
        {
            if (!math.isfinite(chance) || chance <= 0f) return 0;
            // Keep the conversion safe for externally edited data.
            chance = math.min(chance, 1000000f);
            int guaranteed = (int)chance;
            return guaranteed + (roll < chance - guaranteed ? 1 : 0);
        }

        public static float Scale(float damage, float criticalMultiplier, int tier) =>
            damage * (1f + tier * (criticalMultiplier - 1f));

        public static int RollAbility(GameObject source)
        {
            if (!source || !source.TryGetComponent<PlayerStats>(out var stats) ||
                stats.CriticalChance <= 0f) return 0;
            return RollTier(stats.CriticalChance, UnityEngine.Random.value);
        }

        internal static float AbilityMultiplier(GameObject source)
        {
            var stats = CombatDamage.AttackerStats(source);
            return stats ? stats.CriticalMultiplier : 2f;
        }
    }
}
