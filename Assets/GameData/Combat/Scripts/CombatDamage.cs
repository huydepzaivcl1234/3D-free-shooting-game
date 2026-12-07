using GameData.Player.Script;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public enum CombatDamageType { Physical, Magic, True }

    /// <summary>Shared resistance rule; callers supply the receiving actor's stats.</summary>
    public static class CombatDamage
    {
        internal static bool TryGetIgnite(PlayerStats attacker, float targetMaxHealth,
            out SurvivorAbilityData.Ignite ignite, out float damage)
        {
            int level = attacker ? attacker.UpgradeLevel(SurvivorUpgradeId.Burn) : 0;
            ignite = level > 0 ? attacker.AbilityData.common.ignite : null;
            damage = ignite != null ? ignite.flatDamage.At(level) + targetMaxHealth * ignite.enemyMaxHealthPercent * .01f : 0f;
            return damage > 0f;
        }

        internal static float ToxicGasDamage(PlayerStats attacker, float targetMaxHealth)
        {
            int level = attacker ? attacker.UpgradeLevel(SurvivorUpgradeId.ToxicGas) : 0;
            if (level <= 0) return 0f;
            var poison = attacker.AbilityData.toxicGas;
            return poison.flatDamage.At(level) + targetMaxHealth * poison.enemyMaxHealthPercent * .01f;
        }

        internal static PlayerStats AttackerStats(GameObject source) =>
            !source ? null : source.TryGetComponent<PlayerStats>(out var stats) ? stats :
                source.transform.parent ? source.GetComponentInParent<PlayerStats>() : null;

        internal static float OutgoingMultiplier(PlayerStats actor, bool eliteOrBoss)
        {
            if (!actor) return 1f;
            float multiplier = actor.BlessDamageMultiplier;
            return eliteOrBoss && actor.CoreData
                ? multiplier * NonNegative(actor.CoreData.damageToElitesAndBosses) : multiplier;
        }

        internal static void ApplyBlessingLeech(PlayerStats actor, float dealt)
        {
            if (!actor || actor.LifeStealChance <= 0f || dealt <= 0f || actor.LifeStealHealFraction <= 0f ||
                !actor.TryGetComponent<CharacterHealth>(out var health) || health.Health <= 0f ||
                health.Health >= health.MaxHealth || actor.LifeStealChance < 1f && Random.value >= actor.LifeStealChance) return;
            health.Heal(dealt * actor.LifeStealHealFraction);
        }

        public static float NonNegative(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Max(0f, value);

        // Rating equal to scale halves damage. Default scale 100 matches LoL's positive-defense curve.
        private static double CurveScale(float scale) => Mathf.Max(.01f, NonNegative(scale));

        public static float ReductionFraction(float resistance, float scale = 100f)
        {
            double rating = NonNegative(resistance);
            return (float)(rating / (CurveScale(scale) + rating));
        }

        public static float Resolve(float amount, CombatDamageType type, float armor,
            float magicResistance, float scale)
        {
            amount = NonNegative(amount);
            if (type == CombatDamageType.True) return amount;
            double rating = NonNegative(type == CombatDamageType.Magic ? magicResistance : armor);
            double curve = CurveScale(scale);
            return (float)(amount * curve / (curve + rating));
        }
    }
}
