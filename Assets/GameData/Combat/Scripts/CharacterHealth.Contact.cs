using System.Collections.Generic;
using GameData.Player.Script;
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
        internal void GrantFallRecoveryGrace() => fallRecoveryGraceUntil = Time.timeAsDouble + .5;
        private float contactFlashRemaining;
        private TopDownSurvivor contactCamera;
        private MaterialPropertyBlock contactBlock;
        private ContactTintSlot[] contactTintSlots;

        private static readonly int ContactBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ContactColor = Shader.PropertyToID("_Color");
        private static readonly Color ContactFlashColor = new(1f, .18f, .26f);
        internal float ContactHurtRadius => contactHurtRadius;
        internal const float ContactBodyHeight = 1.8f;
        internal bool CanTakeContactDamage => !IsMonster && damageEnabled && IsTargetable &&
            Time.timeAsDouble >= contactInvulnerableUntil && Time.timeAsDouble >= fallRecoveryGraceUntil;

        private sealed class ContactTintSlot
        {
            public Renderer renderer;
            public Material material;
            public int index, property;
            public Color baseline;
            public readonly MaterialPropertyBlock original = new();
        }

        internal float TakeContactDamage(float amount, CombatDamageType type, GameObject source, float elapsedSeconds)
        {
            if (amount <= 0f || !CanTakeContactDamage) return 0f;
            contactInvulnerableUntil = Time.timeAsDouble + contactInvulnerabilitySeconds;
            float dealt = DealDamageWithTrueBonus(amount * (1f + Mathf.Max(0f, elapsedSeconds) / 60f * contactDamageGrowthPerMinute),
                type, source, 0f, contact: true);
            if (dealt <= 0f) return 0f;
            var popup = FloatingDamagePoolManager.Instance;
            if (popup) popup.SpawnPlayerDamage(transform.position + Vector3.up * 1.35f, dealt);
            if (health > 0f)
            {
                StartContactFlash();
                if (contactCamera) contactCamera.ShakeSideways(.065f, .11f);
            }
            return dealt;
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

        private void InitializeContactFeedback()
        {
            contactCamera = GetComponent<TopDownSurvivor>();
            contactBlock = new MaterialPropertyBlock();
            var slots = new List<ContactTintSlot>();
            var materials = new List<Material>();
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                renderer.GetSharedMaterials(materials);
                for (int i = 0; i < materials.Count; i++)
                {
                    var material = materials[i];
                    if (!material) continue;
                    int property = material.HasProperty(ContactBaseColor) ? ContactBaseColor : ContactColor;
                    if (material.HasProperty(property))
                        slots.Add(new ContactTintSlot { renderer = renderer, material = material, index = i, property = property });
                }
            }
            contactTintSlots = slots.ToArray();
        }

        private void StartContactFlash()
        {
            if (contactTintSlots == null) return;
            RestoreContactTint();
            foreach (var slot in contactTintSlots)
            {
                if (!slot.renderer) continue;
                slot.renderer.GetPropertyBlock(slot.original, slot.index);
                slot.renderer.GetPropertyBlock(contactBlock);
                slot.baseline = slot.original.HasColor(slot.property) ? slot.original.GetColor(slot.property) :
                    contactBlock.HasColor(slot.property) ? contactBlock.GetColor(slot.property) : slot.material.GetColor(slot.property);
            }
            contactFlashRemaining = Mathf.Min(.26f, contactInvulnerabilitySeconds);
            TintContact(.64f);
        }

        private void TickContactFlash(float dt)
        {
            if (contactFlashRemaining <= 0f) return;
            if (contactFlashRemaining <= dt || health <= 0f)
            {
                RestoreContactTint();
                return;
            }
            contactFlashRemaining -= dt;
            float fraction = contactFlashRemaining / Mathf.Min(.26f, contactInvulnerabilitySeconds);
            TintContact(.64f * fraction);
        }

        private void TintContact(float strength)
        {
            foreach (var slot in contactTintSlots)
            {
                if (!slot.renderer) continue;
                slot.renderer.GetPropertyBlock(contactBlock, slot.index);
                contactBlock.SetColor(slot.property, Color.Lerp(slot.baseline, ContactFlashColor, strength));
                slot.renderer.SetPropertyBlock(contactBlock, slot.index);
            }
        }

        private void RestoreContactTint()
        {
            if (contactFlashRemaining <= 0f) return;
            foreach (var slot in contactTintSlots)
                if (slot.renderer) slot.renderer.SetPropertyBlock(slot.original.isEmpty ? null : slot.original, slot.index);
            contactFlashRemaining = 0f;
        }
    }
}
