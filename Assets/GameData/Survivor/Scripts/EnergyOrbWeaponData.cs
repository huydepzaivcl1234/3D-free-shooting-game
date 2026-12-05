using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Survivor/Weapons/Energy Orb")]
    public sealed class EnergyOrbWeaponData : WeaponData
    {
        public const int StatCount = 5;
        [Header("Base attack")]
        [Min(0)] public float baseDamage = 1f;
        [Min(.01f), Tooltip("Multiplier for attacks per second. 1 uses the Survivor combat rate.")]
        public float fireRateMultiplier = 1f;
        [Min(0f)] public float knockback = 1.5f;
        [Min(1)] public int projectileCount = 1;
        [Min(0)] public int projectileBounces = 1;
        [Min(.1f)] public float baseAcquireRange = 11f;
        [Min(.1f)] public float maximumAcquireRange = 20f;
        [Min(.1f)] public float projectileSpeed = 22f;
        [Min(.01f)] public float radius = .14f;
        [Min(.1f)] public float bounceRange = 6f;
        [Min(.1f)] public float lifetime = 1.45f;
        [Min(0)] public float muzzleRadius = .75f;
        public float muzzleHeight = .9f;
        public float phasePerVolley = .35f;
        [Min(0)] public float swirlDuration = .16f;
        public float swirlAngularSpeed = 2.2f;
        [Header("Common upgrade gains (zero removes the stat from the draft)")] [Min(0)] public float damageGain = 4f;
        [Min(0)] public int countGain = 1;
        [Min(0)] public int bounceGain = 1;
        [Min(0)] public float speedGainPercent = 15f;
        [Min(0)] public float sizeGainPercent = 12f;
        [Min(0)] public int rerollsPerRun = 2, banishesPerRun = 1;
        [Min(0)] public float fallbackGold = 20f;

        internal static bool IsStat(SurvivorUpgradeId id) =>
            (uint)((int)id - (int)SurvivorUpgradeId.OrbDamage) < StatCount;

        internal static string Name => MiningLocalization.TextKey("ENERGY_ORB_NAME", "Energy Orb");

        internal static string StatName(SurvivorUpgradeId id) => id switch
        {
            SurvivorUpgradeId.OrbDamage => MiningLocalization.TextKey("ENERGY_ORB_DAMAGE", "Damage"),
            SurvivorUpgradeId.OrbCount => MiningLocalization.TextKey("ENERGY_ORB_COUNT", "Projectile Count"),
            SurvivorUpgradeId.OrbBounces => MiningLocalization.TextKey("ENERGY_ORB_BOUNCES", "Projectile Bounces"),
            SurvivorUpgradeId.OrbSpeed => MiningLocalization.TextKey("ENERGY_ORB_SPEED", "Projectile Speed"),
            _ => MiningLocalization.TextKey("ENERGY_ORB_SIZE", "Size")
        };

        internal float Gain(SurvivorUpgradeId id, int rarity)
        {
            float multiplier = DraftRarity.Multiplier(rarity);
            return id switch
            {
                SurvivorUpgradeId.OrbDamage => damageGain * multiplier,
                SurvivorUpgradeId.OrbCount => Mathf.RoundToInt(countGain * multiplier),
                SurvivorUpgradeId.OrbBounces => Mathf.RoundToInt(bounceGain * multiplier),
                SurvivorUpgradeId.OrbSpeed => speedGainPercent * multiplier,
                _ => sizeGainPercent * multiplier
            };
        }

        internal static bool IsPercent(SurvivorUpgradeId id) => id is SurvivorUpgradeId.OrbSpeed or SurvivorUpgradeId.OrbSize;
    }
}
