using System.Collections.Generic;
using UnityEngine;
namespace MiningSimulator.Ores
{
    public enum MonsterSpawnWorld { World1, World2 }

    [CreateAssetMenu(menuName="Survivor/Spawning/Monster Spawn Settings")]
    public sealed class MonsterSpawnSettings : ScriptableObject
    {
        [Header("Slow start � first monster must be defeated")]
        [Min(.1f),Tooltip("Seconds between regular spawns after the first kill. Each spawn creates one monster.")] public float initialSpawnInterval=8f;
        [Min(1)] public int killsPerSpeedIncrease=10;
        [Min(0),Tooltip("Seconds removed from the interval after each kill milestone.")] public float intervalReductionPerMilestone=.5f;
        [Min(.1f)] public float minimumSpawnInterval=2f;
        [Range(1, 3000), Tooltip("Total living monsters across spawners. Boss/special encounter rules are separate.")] public int maximumLivingMonsters=3000;
        public float IntervalAfterKills(int kills)=>Mathf.Max(Mathf.Max(.1f,minimumSpawnInterval),Mathf.Max(.1f,initialSpawnInterval)-Mathf.Max(0,kills)/Mathf.Max(1,killsPerSpeedIncrease)*Mathf.Max(0,intervalReductionPerMilestone));

        [Header("Regular spawn schedules by world")]
        [SerializeField] private List<MonsterSpawnEntry> world1Monsters = new();
        [SerializeField] private List<MonsterSpawnEntry> world2Monsters = new();
        public bool HasWorldSchedules => world1Monsters.Count > 0 || world2Monsters.Count > 0;
        public IReadOnlyList<MonsterSpawnEntry> EntriesFor(MonsterSpawnWorld world) =>
            world == MonsterSpawnWorld.World2 ? world2Monsters : world1Monsters;

        [Header("Boss Shrines per map")]
        [Min(0)] public int world1BossShrineCount = 4;
        [Min(0)] public int world2BossShrineCount = 4;
        public int BossShrinesFor(MonsterSpawnWorld world) =>
            Mathf.Max(0, world == MonsterSpawnWorld.World2 ? world2BossShrineCount : world1BossShrineCount);

        [Header("Survivor stage and overtime")]
        [Min(1)] public float stageSeconds = 600, stageTwoSeconds = 600, stageThreeSeconds = 600;
        [Min(0)] public float difficultyPerStage = .35f;
        [Range(0, 1)] public float baseEliteSpawnChance = .03f;
        [Min(0)] public float eliteChancePerMinute = .004f;
        [UnityEngine.Serialization.FormerlySerializedAs("eliteHealth"), Min(1)] public float eliteStats = 1.35f;
        [Min(1)] public float eliteHealthMultiplier = 4.5f;
        [Min(1)] public float eliteSize = 1.35f;
        [UnityEngine.Serialization.FormerlySerializedAs("eliteExperience"), Min(1)] public float eliteXpMultiplier = 3.5f;
        [Min(1)] public float eliteGoldMultiplier = 4f;
        [Range(0, 1)] public float eliteFreeChestDropChance = .5f;
        public bool firstEliteFreeChestGuaranteed;
        [Range(0, 1)] public float rewardChestChance = .02f;
        [Min(0)] public float firstMinibossSecond = 180, secondMinibossSecond = 480;
        public MushroomMonster firstMiniboss, secondMiniboss, stageBoss;
        [Min(0), Tooltip("Base XP before Difficulty and player bonuses.")]
        public float firstMinibossXp = 300, secondMinibossXp = 350, portalBossXp = 500, cursedPortalBossXp = 1000;
        [Min(0)] public float ordinaryBaseDefense = 1f;
        [Min(0), Tooltip("Armor and magic resistance added per percentage point above 100% Difficulty.")]
        public float ordinaryDefensePerDifficultyPoint = .05f;

        internal float OrdinaryDefense(float difficulty) =>
            Mathf.Max(0f, ordinaryBaseDefense) +
            Mathf.Max(0f, difficulty - 1f) * 100f * Mathf.Max(0f, ordinaryDefensePerDifficultyPoint);
        [Min(0)] public float firstSwarmSecond = 240, secondSwarmSecond = 420;
        [Min(1)] public float swarmDuration = 40, firstSwarmRate = 2, secondSwarmRate = 3;
        [Min(1), Tooltip("Ordinary spawn rate multiplier between the end of the stage and the first ghost wave.")]
        public float preGhostSwarmRate = 8f;

        public float StageDuration(int stage) => Mathf.Max(1, stage switch
        {
            2 => stageTwoSeconds,
            3 => stageThreeSeconds,
            _ => stageSeconds
        });

        [System.Serializable]
        public sealed class StagePhase
        {
            [Min(0)] public float startSecond;
            [Min(1)] public int livingLimit = 25;
            [Min(.1f)] public float spawnInterval = 4;
            [Min(1)] public int batchSize = 1;
            [Min(0)] public float movementBonusPercent;
        }

        [SerializeField] private StagePhase[] stagePhases;
        [Min(1)] public float ordinaryHealthAtStageEnd = 1.75f;

        public StagePhase PhaseAt(float elapsed)
        {
            StagePhase active = null;
            if (stagePhases == null) return active;
            foreach (var phase in stagePhases)
                if (phase != null && elapsed >= phase.startSecond &&
                    (active == null || phase.startSecond >= active.startSecond))
                    active = phase;
            return active;
        }

        [System.Serializable]
        public sealed class AllySettings
        {
            [Range(0, 100)] public float reviveChancePercent = 10;
            [Range(0, 100)] public float inheritedCombatPercent = 10;
            [Min(0)] public float flatPointsPerLevel = 5;
            [Min(0), Tooltip("Maximum range at which an enemy can consider an ally as a target. Zero means unlimited.")]
            public float enemyAggroRange;
            [Min(0), Tooltip("Zero lets allies hunt the closest enemy anywhere on the map.")]
            public float allySearchRange;
            [Min(.05f)] public float targetRefreshSeconds = .25f;
            [Min(0)] public float followDistance = 3f;
        }

        [Header("Raise Ally")]
        public AllySettings supportAlly = new();

        [System.Serializable]
        public sealed class GhostSettings
        {
            [Min(0)] public float hoverHeight = .55f, contactPadding = .08f;
            [Min(0)] public float turnDegreesPerSecond = 540;
            [Tooltip("Times are minutes on the stage clock, including normal combat.")]
            [Min(0)] public float startAtMinute = 12, blackAtMinute = 14, redAtMinute = 20, goldAtMinute = 30;
            [Min(0)] public float blackDamage = 1.75f, purpleDamage = 1.8f, redDamage = 3f, goldDamage = 10f;
            [Min(1), Tooltip("Base HP before level, stat roll, Difficulty and time scaling.")]
            public float whiteHealth = 50f, blackHealth = 200f, redHealth = 500f, goldHealth = 2000f;
            [Min(0), Tooltip("Base gold and XP per kill, before Difficulty and player bonuses.")]
            public float whiteGold = 100, whiteXp = 200, blackGold = 300, blackXp = 500,
                redGold = 1000, redXp = 1500, goldGold = 5000, goldXp = 5000;

            internal (float? gold, float? xp) RewardFor(GhostTier tier) => tier switch
            {
                GhostTier.White => (whiteGold, whiteXp),
                GhostTier.Black => (blackGold, blackXp),
                GhostTier.Red => (redGold, redXp),
                GhostTier.Gold => (goldGold, goldXp),
                _ => (null, null)
            };

            public Color whiteColor = new Color32(239, 245, 255, 255);
            public Color blackColor = new Color32(54, 49, 68, 255);
            public Color purpleColor = new Color32(159, 90, 240, 255);
            public Color redColor = new Color32(245, 68, 67, 255);
            public Color goldColor = new Color32(255, 205, 65, 255);

            internal GhostTier TierAt(float minute) => minute >= goldAtMinute ? GhostTier.Gold :
                minute >= redAtMinute ? GhostTier.Red : minute >= blackAtMinute ? GhostTier.Black : GhostTier.White;

            internal float? BaseHealthFor(GhostTier tier) => tier switch
            {
                GhostTier.White => whiteHealth,
                GhostTier.Black => blackHealth,
                GhostTier.Red => redHealth,
                GhostTier.Gold => goldHealth,
                _ => null // Preserve the prefab base for non-wave tiers.
            };

            internal float DamageFor(GhostTier tier) => tier switch
            {
                GhostTier.Black => blackDamage,
                GhostTier.Purple => purpleDamage,
                GhostTier.Red => redDamage,
                GhostTier.Gold => goldDamage,
                _ => 1f
            };
            [Min(0)] public float surgeAtMinute = 20, surgeSpeedMultiplier = 1.35f;
            [Min(0)] public float controlCapSeconds = 15, controlDecayMinutes = 15;
        }

        [Header("Overtime ghosts")]
        public GhostSettings ghost = new();
        public MushroomMonster overtimeEnemy;
        [Min(1)] public int overtimeBatchSize = 3;
        [Min(.1f)] public float overtimeInterval = .45f, overtimeMinimumInterval = .12f;
        [Min(0)] public float overtimeIntervalReductionPerMinute = .035f;
        [Min(0), Tooltip("Extra ghosts per batch for each minute since the first ghost wave.")]
        public float overtimeExtraPerMinute = 3f;
        [Min(1)] public float overtimeMaxPerSecond = 240f;

        public float GhostsPerSecond(float minutesSinceFirstWave, float difficulty)
        {
            float age = Mathf.Max(0f, minutesSinceFirstWave);
            float interval = Mathf.Max(Mathf.Max(.1f, overtimeMinimumInterval), overtimeInterval - age * overtimeIntervalReductionPerMinute);
            float batch = Mathf.Max(1, overtimeBatchSize) + age * overtimeExtraPerMinute;
            return Mathf.Min(overtimeMaxPerSecond, batch * Mathf.Max(1f, difficulty) / interval);
        }
        [Min(.5f)] public float overtimeMinDistance = 18, overtimeMaxDistance = 35;
        [Min(0)] public float overtimeHealthPercentPerMinute = 18, overtimeDamagePercentPerMinute = 12;
        [Header("Regular monsters — horizontal distance in metres")]
        [Tooltip("Off: around the spawner. On: around the moving player. Chest defense uses its own chest settings.")]
        public bool followPlayer;
        [Min(.5f)] public float minimumDistance=12;
        [Min(.5f)] public float maximumDistance=25;
        [Tooltip("No regular monster may appear closer to the player than this distance.")]
        [Min(0)] public float minimumPlayerDistance=3;
    }
}

