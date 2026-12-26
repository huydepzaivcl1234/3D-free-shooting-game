using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class CharacterHealth
    {
        [Header("Survivor contact damage")]
        [SerializeField, Min(.05f)] private float contactInvulnerabilitySeconds = .30f;
        [SerializeField, Min(.05f)] private float contactHurtRadius = .45f;
        [SerializeField, Min(0f)] private float contactDamageGrowthPerMinute = .03f;
        private double contactInvulnerableUntil, fallRecoveryGraceUntil, combatStunnedUntil;
        internal bool CombatStunned => Time.timeAsDouble < combatStunnedUntil;
        internal void StunCombat(float seconds) => combatStunnedUntil = System.Math.Max(combatStunnedUntil, Time.timeAsDouble + seconds);
        internal void GrantRejoinGrace() => contactInvulnerableUntil = fallRecoveryGraceUntil = Time.timeAsDouble + 1d;
        internal void GrantFallRecoveryGrace() => fallRecoveryGraceUntil = Time.timeAsDouble + .5;
        private PlayerImpactFeedback impact;
        internal float ContactHurtRadius => contactHurtRadius;
        internal const float ContactBodyHeight = 1.8f;
        internal bool CanTakeContactDamage => !IsMonster && damageEnabled && IsTargetable &&
            Time.timeAsDouble >= contactInvulnerableUntil && Time.timeAsDouble >= fallRecoveryGraceUntil;

        internal float TakeContactDamage(float amount, CombatDamageType type, GameObject source, float elapsedSeconds)
        {
            if (amount <= 0f || !CanTakeContactDamage) return 0f;
            contactInvulnerableUntil = Time.timeAsDouble + contactInvulnerabilitySeconds;
            return DealDamageWithTrueBonus(amount * (1f + Mathf.Max(0f, elapsedSeconds) / 60f * contactDamageGrowthPerMinute),
                type, source, 0f, contact: true);
        }

        internal bool TryGetBossContact(out Bounds bounds, out float damage, out CombatDamageType type)
        {
            bounds = default;
            damage = 0f;
            type = CombatDamageType.Physical;
            if (godOwner && godOwner.Data)
                damage = godOwner.Data.punch.damage * godOwner.DamageMultiplier;
            else if (combatOwner && (combatOwner.IsBoss || combatOwner.DirectorVariant != StageEnemyVariant.Normal))
            {
                damage = combatOwner.ContactDamage;
                if (combatOwner.SpeciesData) type = combatOwner.SpeciesData.attackDamageType;
            }
            if (damage <= 0f || !TryGetComponent<Collider>(out var collider) || !collider.enabled) return false;
            bounds = collider.bounds;
            return true;
        }

    }
}
