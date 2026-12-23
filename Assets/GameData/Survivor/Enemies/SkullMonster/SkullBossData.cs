using UnityEngine;
using UnityEngine.Serialization;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Game Data/Survivor/Skull Boss")]
    public sealed class SkullBossData : ScriptableObject
    {
        public HordeSpeciesData species;
        [Header("Encounter")]
        [Min(0f)] public float triggerSeconds = 1800f, clearDelay = 5f;
        [Header("Base stats")]
        [Min(1f)] public float health = 1000000f;
        [Min(0f)] public float armor = 1000f, magicResistance = 1000f;
        [Min(.01f)] public float initialSpeed = .12f, speedPerSecond = .055f;
        [Min(1.01f)] public float chaseSpeedOverPlayer = 1.15f;
        [FormerlySerializedAs("maximumAttackSpeed"), Min(.01f)] public float attackSpeed = 5f;
        [FormerlySerializedAs("rampSeconds"), Min(1f)] public float controlRampSeconds = 600f;
        [Min(.1f)] public float attackRange = 2f;
        [Range(0,100)] public float lifeStealPercent = 20f;
        [FormerlySerializedAs("initialPhysicalDamage"), Min(0f)] public float physicalDamage = 1000f;
        [FormerlySerializedAs("initialMagicDamage"), Min(0f)] public float magicDamage = 1f;
        [Range(0,100)] public float biteTrueMaxHealthPercent = 5f;

        [Header("Boss skills")]
        [Min(.1f)] public float healInterval = 2f, meteorInterval = 10f, meteorTravel = 3f, meteorRadius = 5f;
        [Min(0f)] public float healMaxHealthPercent = 1f, meteorPhysicalPercent = 20f, meteorMagicPercent = 20f;
        [Range(0,100)] public float reduceTruePercent = 50f, reducePhysicalMagicPercent = 25f;
        [Min(1)] public int bitesPerWeaken = 5;
        [Min(.1f)] public float weakenSeconds = 5f;
        [Range(0,100)] public float weakenSpeedPercent = 30f, weakenDamageTakenPercent = 10f;
        public Material meteorMaterial, warningMaterial;

        [Header("Static mesh pose")]
        public Vector3 jawPivot = new(0f,.889f,-.174f);
    }
}
