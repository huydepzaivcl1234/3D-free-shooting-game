using UnityEngine;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Survivor/Orbital Robot Summon")]
    public sealed class RobotSummonConfig : ScriptableObject
    {
        public GameObject robotPrefab;
        public Material robotMaterial;
        public Sprite icon;

        [Header("Trigger")]
        [Min(1)] public int hitsRequiredToSummon = 200;
        public bool pauseHitStackingWhileActive = true;
        [Min(0)] public float cooldown = 10f;
        [Min(1)] public float searchRadius = 14f;

        [Header("Orbital drop")]
        [Min(0)] public float dropHeight = 28f;
        [Min(.01f)] public float dropDuration = .42f;
        [Min(.1f)] public float landingRadius = 5f;
        [Min(0)] public float landingDamage = 80f;
        [Min(0)] public float stunDuration = .5f;

        [Header("Combat")]
        [Min(1)] public float maxHP = 500f;
        [Min(0)] public float healthPerLevel = 50f;
        [Min(0)] public float armor = 10f;
        [Min(0)] public float magicResist = 10f;
        [Min(0)] public float defensePerLevel = 1f;
        [Min(0)] public float attackDamage = 10f;
        [Min(0)] public float damagePerLevel = 50f;
        internal float AttackDamageAt(int level) => attackDamage + Mathf.Max(1, level) * damagePerLevel;
        [Min(.01f)] public float attackSpeed = .66f;
        [Min(0)] public float attackSpeedPerLevel = .05f;
        [Range(.01f, .95f)] public float shotReleasePhase = .18f;
        [Min(.1f)] public float attackRange = 7f;
        [Min(0)] public float knockback = 2f;
        [Min(0)] public float moveSpeed = 3.8f;
        [Min(.01f)] public float maxStepUpHeight = .75f;
        [Min(1)] public int attacksPerBurst = 5;
        [Range(1, 5)] public int burstTargets = 5;
        [Min(.1f)] public float burstRange = 7f;
        [Min(0)] public float aggroRadius = 9f;
        [Min(.1f)] public float robotHurtRadius = .75f;
        [Min(.05f)] public float contactInvulnerability = .30f;
        [Min(.1f)] public float healthBarHeight = 2.3f;
    }
}
