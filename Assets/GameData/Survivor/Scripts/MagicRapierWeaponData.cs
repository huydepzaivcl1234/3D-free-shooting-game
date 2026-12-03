using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Survivor/Weapons/Magic Rapier")]
    public sealed class MagicRapierWeaponData : WeaponData
    {
        [Min(0)] public float damage = .5f;
        [Min(1)] public int baseProjectileCount = 1;
        [Min(0)] public int bonusProjectileCount;
        [Min(.1f)] public float interval = 1.1f;
        [Min(.1f)] public float baseAcquireRange = 9.5f;
        [Min(.25f)] public float reach = 3.8f;
        [Min(.02f)] public float radius = .28f;
        [Min(0)] public float knockback = .65f;
        [Header("Common upgrade gains (zero removes the stat from the draft)")] [Min(0)] public float damageGain = 6f;
        [Min(0)] public int countGain = 1;
        [Min(0)] public float sizeGain = 15f, critChanceGain = 6f, critDamageGain = 20f, attackSpeedGain = 12f;
        public CombatDamageType damageType = CombatDamageType.Magic;

        internal static string DisplayName => MiningLocalization.TextKey("DRAFT_RAPIER", "Magic Rapier");
        internal static bool IsPercent(SurvivorUpgradeId id) =>
            id is SurvivorUpgradeId.RapierSize or SurvivorUpgradeId.RapierCritChance or SurvivorUpgradeId.RapierCritDamage or SurvivorUpgradeId.RapierAttackSpeed;

        internal float Gain(SurvivorUpgradeId stat, int rarity)
        {
            float mult = DraftRarity.Multiplier(rarity);
            return stat switch
            {
                SurvivorUpgradeId.RapierDamage => damageGain * mult,
                SurvivorUpgradeId.RapierCount => Mathf.RoundToInt(countGain * mult),
                SurvivorUpgradeId.RapierSize => sizeGain * mult,
                SurvivorUpgradeId.RapierCritChance => critChanceGain * mult,
                SurvivorUpgradeId.RapierAttackSpeed => attackSpeedGain * mult,
                _ => critDamageGain * mult
            };
        }
    }
}
