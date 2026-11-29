using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Survivor/Blessing")]
    public sealed class BlessingData : ScriptableObject
    {
        public const int LevelCap = 99;
        public SurvivorUpgradeId stat;
        public Sprite icon;
        [Min(0)] public float amount = 1f;
        [Range(0, 100)] public float healPercentOfDamage = 10f;
        public string DisplayName => MiningLocalization.TextKey("DRAFT_" + stat, name);
        internal static bool IsBlessing(SurvivorUpgradeId id) =>
            id is >= SurvivorUpgradeId.BlessStrength and <= SurvivorUpgradeId.BlessChaos;
    }
}
