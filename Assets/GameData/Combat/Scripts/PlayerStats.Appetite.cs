using GameData.Player.Script;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class PlayerStats
    {
        private float skullWeakUntil, skullSlow, skullVulnerability;
        internal float SkullSpeedMultiplier => Time.time < skullWeakUntil ? skullSlow : 1f;
        internal float SkullDamageTakenMultiplier => Time.time < skullWeakUntil ? skullVulnerability : 1f;
        internal void ApplySkullWeakness(SkullBossData boss)
        {
            skullWeakUntil = Time.time + boss.weakenSeconds;
            skullSlow = 1f - boss.weakenSpeedPercent * .01f;
            skullVulnerability = 1f + boss.weakenDamageTakenPercent * .01f;
        }
        internal void ResetSkullWeakness() => skullWeakUntil = 0f;
        private int appetiteKills;
        private float appetiteMaxHealth;
        private bool appetiteUnlocked;
        private bool HasAppetite => UpgradeLevel(SurvivorUpgradeId.Appetite) > 0;
        internal float AppetiteHealingBonus => HasAppetite && appetiteUnlocked ? AbilityData.appetite.healingBonus : 0f;
        private float AppetiteDefenseMultiplier => HasAppetite && appetiteUnlocked ? 1f + AbilityData.appetite.defenseBonus * .01f : 1f;

        internal float RecordAppetiteKill()
        {
            if (!HasAppetite) return 0f;
            var rule = AbilityData.appetite;
            dirty = true;
            if (++appetiteKills < Mathf.Max(1, rule.killsPerHealth)) return 0f;
            appetiteKills = 0;
            float gain = Mathf.Max(0f, rule.healthPerReward);
            appetiteMaxHealth += gain;
            CheckAppetiteThreshold();
            return gain;
        }

        internal void CheckAppetiteThreshold()
        {
            if (!HasAppetite || appetiteUnlocked || MaxHealth < AbilityData.appetite.thresholdHealth) return;
            appetiteUnlocked = true;
            dirty = true;
        }
    }
}
