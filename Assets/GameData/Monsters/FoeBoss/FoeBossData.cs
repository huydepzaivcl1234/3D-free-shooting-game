using UnityEngine;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Survivor/Game Data/Foe Boss")]
    public sealed class FoeBossData : ScriptableObject
    {
        public FoeBossController prefab;
        public GameObject toxicOrb;
        public MonsterRewardData rewards;

        [Header("At the time of summoning")]
        [Min(1)] public float startingHealth = 1000f;
        [Min(0)] public float healthPerMinute = 200f;
        [Min(0)] public float moveSpeed = 2f;
        [Min(0)] public float rightDamage = 10f;
        [Min(0)] public float rightDamagePerMinute = 1f;
        [Range(0, 1)] public float leftMaxHealthFraction = .05f;

        [Header("Right → left combo (clip seconds before the playback multiplier)")]
        [Min(.1f)] public float meleeRange = 2.64f;
        [Min(0f)] public float meleeTargetElevation = 1.1f;
        [Min(.1f)] public float comboAttackSpeed = 1.5f;
        [Min(0)] public float rightHitSeconds = 56f / 60f;
        [Min(0)] public float leftHitSeconds = 101f / 60f;
        [Min(.1f)] public float comboSeconds = 154f / 60f;
        [Min(0)] public float comboRecovery = .4f;
        [Min(.01f)] public float deathSeconds = 1.5f;


        [Header("One-hand cast")]
        [Min(0)] public float raisedAtSeconds = 23f / 30f;
        [Min(0)] public float summonDelayAfterRaise = .5f;
        [Min(.1f)] public float castSeconds = 2.2f;
        [Min(.1f)] public float summonCooldown = 12f;
        [Range(0, 1)] public float eliteHealthThreshold = .5f;
        [Range(0, 1)] public float elitePerCastChance = .25f;
        [Min(3)] public int maxLivingFoeSummons = 12;

        [Header("Forward toxic orb")]
        [Range(0, 1)] public float poisonMaxHealthFraction = .0025f;
        [Min(.1f)] public float poisonTickSeconds = .5f;
        [Min(1)] public int poisonTicks = 3;
        [Min(.1f)] public float poisonCooldown = 7f;
        [Min(.1f)] public float poisonRange = 11f;
        [Min(.1f)] public float poisonMinimumRange = 2.75f;
        [Min(.1f)] public float poisonSpeed = 9f;
        [Min(.01f)] public float poisonRadius = .38f;

        internal float AttackSpeed => Mathf.Max(.1f, comboAttackSpeed);
        internal float RightHitAt => Mathf.Max(0f, rightHitSeconds) / AttackSpeed;
        internal float LeftHitAt => Mathf.Max(rightHitSeconds, leftHitSeconds) / AttackSpeed;
        internal float ComboFinishAt => Mathf.Max(Mathf.Max(rightHitSeconds, leftHitSeconds), comboSeconds) / AttackSpeed;
        internal static int CompletedMinutes(float seconds) =>
            float.IsFinite(seconds) ? Mathf.FloorToInt(Mathf.Clamp(seconds, 0f, 86400f) / 60f) : 0;
        internal float HealthFor(int minutes) => startingHealth + healthPerMinute * Mathf.Max(0, minutes);
        internal float RightFor(int minutes) => rightDamage + rightDamagePerMinute * Mathf.Max(0, minutes);
        internal float SummonAt => Mathf.Max(0, raisedAtSeconds) + Mathf.Max(0, summonDelayAfterRaise);
        internal bool RollsElite(float hpFraction, float roll) =>
            hpFraction < eliteHealthThreshold && elitePerCastChance > 0 &&
            (elitePerCastChance >= 1 || roll < elitePerCastChance);
    }
}

