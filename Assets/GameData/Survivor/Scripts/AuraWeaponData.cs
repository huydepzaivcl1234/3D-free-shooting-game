using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Survivor/Weapons/Aura")]
    public sealed class AuraWeaponData : WeaponData
    {
        [Min(.01f)] public float tickSeconds = .5f;
        [Min(0)] public float damage = 1f;
        public CombatDamageType damageType = CombatDamageType.Magic;
        [Min(.01f)] public float radius = 1f;
        [Header("Common upgrade gains (zero removes the stat from the draft)")]
        [Min(0)] public float damagePerUpgrade = 1f;
        [Min(0)] public float sizePerUpgrade = .25f;
        public SurvivorAbilityData.LoopVisual visual = new();
    }
}
