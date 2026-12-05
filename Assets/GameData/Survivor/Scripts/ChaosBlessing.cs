using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    internal static class ChaosBlessing
    {
        private const float ShrineMultiplier = 1.4f;

        internal readonly struct StatBoost
        {
            internal readonly SurvivorUpgradeId Stat;
            internal readonly float BaseAmount;
            internal readonly string Key, Fallback;

            internal StatBoost(SurvivorUpgradeId stat, float amount, string key, string fallback)
            {
                Stat = stat;
                BaseAmount = amount;
                Key = key;
                Fallback = fallback;
            }
        }

        internal static readonly StatBoost[] Pool =
        {
            new(SurvivorUpgradeId.BlessStrength, 8f, "CHAOS_STAT_DAMAGE", "+{0:0.0}% Damage"),
            new(SurvivorUpgradeId.BlessAttackSpeed, 12f, "CHAOS_STAT_ATTACK_SPEED", "+{0:0.0}% Attack Speed"),
            new(SurvivorUpgradeId.BlessPrecision, 7f, "CHAOS_STAT_CRIT_CHANCE", "+{0:0.0}% Crit Chance"),
            new(SurvivorUpgradeId.BlessCrit, 20f, "CHAOS_STAT_CRIT_DAMAGE", "+{0:0.0}% Crit Damage"),
            new(SurvivorUpgradeId.BlessProjectileSpeed, 15f, "CHAOS_STAT_PROJECTILE_SPEED", "+{0:0.0}% Projectile Speed"),
            new(SurvivorUpgradeId.ChaosSize, 10f, "CHAOS_STAT_SIZE", "+{0:0.0}% Size"),
            new(SurvivorUpgradeId.MaxHealth, 8f, "CHAOS_STAT_MAX_HP", "+{0:0.0}% Max HP"),
            new(SurvivorUpgradeId.ChaosRegen, .5f, "CHAOS_STAT_HP_REGEN", "+{0:0.00} HP Regen / tick"),
            new(SurvivorUpgradeId.ChaosArmor, 3f, "CHAOS_STAT_ARMOR", "+{0:0.0} Armor"),
            new(SurvivorUpgradeId.ChaosEvasion, 4f, "CHAOS_STAT_EVASION", "+{0:0.0}% Evasion"),
            new(SurvivorUpgradeId.BlessLifeSteal, 10f, "CHAOS_STAT_LIFE_STEAL", "+{0:0.0}% Life Steal"),
            new(SurvivorUpgradeId.BlessSpeed, 15f, "CHAOS_STAT_MOVE_SPEED", "+{0:0.0}% Movement Speed"),
            new(SurvivorUpgradeId.ChaosJumps, 1f, "CHAOS_STAT_JUMPS", "+{0:0} Extra Jumps"),
            new(SurvivorUpgradeId.BlessLuck, 7f, "CHAOS_STAT_LUCK", "+{0:0.0}% Luck"),
            new(SurvivorUpgradeId.BlessCurse, 3.5f, "CHAOS_STAT_CURSE", "+{0:0.0}% Difficulty"),
            new(SurvivorUpgradeId.ChaosPickupRange, 10f, "CHAOS_STAT_PICKUP", "+{0:0.0}% Pickup Range"),
            new(SurvivorUpgradeId.ChaosXpGain, 8f, "CHAOS_STAT_XP", "+{0:0.0}% XP Gain"),
            new(SurvivorUpgradeId.ChaosGoldGain, 8f, "CHAOS_STAT_GOLD", "+{0:0.0}% Gold Gain")
        };

        internal readonly struct Roll
        {
            internal readonly int Index;
            internal readonly float Amount;
            internal SurvivorUpgradeId Stat => Pool[Index].Stat;

            internal Roll(int index, float amount) { Index = index; Amount = amount; }

            internal Roll(int index, int rarity)
            {
                Index = index;
                float amount = Pool[index].BaseAmount * ShrineMultiplier * DraftRarity.Multiplier(rarity);
                Amount = Pool[index].Stat == SurvivorUpgradeId.ChaosJumps ? Mathf.RoundToInt(amount) : amount;
            }
        }

        internal static Roll ApplyRoll(int rarity) => new(Random.Range(0, Pool.Length), rarity);
    }
}
