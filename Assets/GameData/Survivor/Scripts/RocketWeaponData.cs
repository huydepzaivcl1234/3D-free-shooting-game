using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Survivor/Weapons/Homing Rocket")]
    public sealed class RocketWeaponData : WeaponData
    {
        [Min(0f)] public float damage = 1f;
        public CombatDamageType damageType = CombatDamageType.Physical;
        [Min(1)] public int baseProjectileCount = 1;
        [Min(0)] public int bonusProjectileCount;
        [Min(.1f)] public float interval = 2.2f;
        [Min(.1f)] public float speed = 17f, launchSpeed = 10f, turnRate = 7.5f;
        [Min(.01f)] public float boostSeconds = .18f, staggerSeconds = .05f;
        [Min(.1f)] public float baseScanRadius = 13f;
        [Min(.25f)] public float lifetime = 2.8f;
        [Min(.01f)] public float impactRadius = .16f, blastRadius = 2.4f;
        [Min(0f)] public float knockback = 1.4f;
        [Header("Common upgrade gains (zero removes the stat from the draft)")]
        [Min(0f)] public float damageGain = 8f;
        [Min(0)] public int countGain = 1;
        [Min(0f)] public float speedGain = 15f, sizeGain = 15f, critChanceGain = 5f, critDamageGain = 20f;
        [Header("Model (+Z forward)")]
        public Mesh mesh;
        public Texture2D albedo;
        [Min(.05f)] public float modelScale = 1f;

        internal static string DisplayName => MiningLocalization.TextKey("DRAFT_ROCKET", "Homing Rocket");
        internal float Gain(SurvivorUpgradeId stat, int rarity)
        {
            float mult = DraftRarity.Multiplier(rarity);
            return stat switch
            {
                SurvivorUpgradeId.RocketDamage => damageGain * mult,
                SurvivorUpgradeId.RocketCount => Mathf.RoundToInt(countGain * mult),
                SurvivorUpgradeId.RocketSpeed => speedGain * mult,
                SurvivorUpgradeId.RocketSize => sizeGain * mult,
                SurvivorUpgradeId.RocketCritChance => critChanceGain * mult,
                SurvivorUpgradeId.RocketCritDamage => critDamageGain * mult,
                _ => 0f
            };
        }
    }
}
