using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAbilities
    {
        private float staminaStarted, staminaExpires, staminaHealthLost, staminaHealLeft, staminaHealSeconds;

        private float IncomingStaminaMultiplier()
        {
            if (Level(SurvivorUpgradeId.EndlessStamina) <= 0) return 1f;
            var rule = Settings.endlessStamina;
            float now = Time.time;
            if (now >= staminaExpires)
            {
                staminaStarted = now;
                staminaExpires = now + rule.rampSeconds + rule.holdSeconds;
            }
            else staminaExpires = Mathf.Max(staminaExpires, now + rule.holdSeconds);
            float ramp = Mathf.Clamp01((now - staminaStarted) / Mathf.Max(.01f, rule.rampSeconds));
            return 1f - Mathf.Clamp01(Mathf.Lerp(rule.initialReduction, rule.maximumReduction, ramp) * .01f);
        }

        private void RecordStaminaLoss(float dealt)
        {
            int level = Level(SurvivorUpgradeId.EndlessStamina);
            if (level <= 0 || !health || health.Health <= 0f) return;
            var rule = Settings.endlessStamina;
            float threshold = Mathf.Max(1f, health.MaxHealth * rule.healthLossThreshold * .01f);
            staminaHealthLost += dealt;
            int triggers = Mathf.FloorToInt(staminaHealthLost / threshold);
            if (triggers <= 0) return;
            staminaHealthLost -= triggers * threshold;
            staminaHealLeft += triggers * (health.MaxHealth * rule.healingPercent * .01f + level * rule.healingPerLevel);
            staminaHealSeconds = Mathf.Max(.01f, rule.recoverySeconds);
        }

        private void TickStamina(float dt)
        {
            if (staminaHealSeconds <= 0f || staminaHealLeft <= 0f) return;
            float seconds = Mathf.Min(dt, staminaHealSeconds);
            float heal = staminaHealLeft * (seconds / staminaHealSeconds);
            staminaHealLeft -= heal;
            staminaHealSeconds -= seconds;
            health.Heal(heal);
        }

        private void ResetStamina() => staminaStarted = staminaExpires = staminaHealthLost = staminaHealLeft = staminaHealSeconds = 0f;

        private void OnAppetiteKill(MonsterRewardData _, bool boss)
        {
            if (!stats || !health || health.Health <= 0f) return;
            float gained = stats.RecordAppetiteKill();
            if (gained > 0f) health.Heal(gained);
        }
    }
}
