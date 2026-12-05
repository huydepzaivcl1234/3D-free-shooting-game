using UnityEngine;
namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        private float spawnElapsedSeconds,spawnCredit,nextTimedRetry;
        private int pendingStageSpawns, surgeRemaining;
        private const int StageSpawnsPerFrame = 3;
        private bool initialMonsterSpawned;
        private MonsterSpawnSettings.StagePhase StagePhase =>
            PlayerHuntMode && spawnSettings ? spawnSettings.PhaseAt(spawnElapsedSeconds) : null;

        internal float StageHealthMultiplier => StagePhase != null
            ? Mathf.Lerp(1, Mathf.Max(1, spawnSettings.ordinaryHealthAtStageEnd),
                spawnElapsedSeconds / CurrentStageDuration) * Difficulty : 1;

        internal float StageMoveMultiplier => (1 + Mathf.Max(0, StagePhase?.movementBonusPercent ?? 0) * .01f) *
            (1 + (Difficulty - 1) * .15f);
        private int spawnKills;
        public float SpawnElapsedSeconds=>spawnElapsedSeconds;
        public int SpawnKills=>spawnKills;
        public float CurrentSpawnInterval
        {
            get
            {
                float baseInterval = StagePhase is { } phase ? phase.spawnInterval :
                    spawnSettings ? spawnSettings.IntervalAfterKills(spawnKills) : Mathf.Max(2f, 8f - (spawnKills / 10) * .5f);
                return Mathf.Max(.1f, baseInterval / (SpawnDifficulty * SwarmRate));
            }
        }
        private int ScaledBatchSize(int size) => Mathf.Max(1, Mathf.RoundToInt(
            Mathf.Clamp(size * (1f + (SpawnDifficulty - 1f) * .35f), 1f, LivingMonsterLimit)));
        public float CurrentSpawnsPerSecond => StagePhase is { } phase
            ? IsOvertime || StageRunComplete ? 0 : ScaledBatchSize(phase.batchSize) / CurrentSpawnInterval
            : initialMonsterSpawned && spawnKills == 0 ? 0 : 1f / CurrentSpawnInterval;
        internal bool TryPrepareOpeningWave()
        {
            if (HordeOnly) return true;
            if (!PlayerHuntMode || !started || restoringWorld || StageRunComplete || !player ||
                player.Health <= 0f || initialMonsterSpawned || spawnKills > 0 || spawnElapsedSeconds > .05f || DebugSpawningPaused)
                return true;
            TickTimedSpawns(0f, preparingOpeningWave: true);
            return initialMonsterSpawned;
        }

        private void TickTimedSpawns(float seconds, bool preparingOpeningWave = false)
        {
            if (!preparingOpeningWave && (seconds <= 0f || Time.time < nextTimedRetry)) return;
            if (StagePhase is { } phase)
            {
                if (!IsOvertime) TickStagePhase(seconds, phase);
                else pendingStageSpawns = 0;
                return;
            }
            pendingStageSpawns = 0;
            if(initialMonsterSpawned){
                if(spawnKills==0)return;
                spawnCredit+=seconds;
                if(spawnCredit<CurrentSpawnInterval)return;
            }
            // Failed/blocked spawns never build a catch-up burst.
            if(LivingCountOnField()>=LivingMonsterLimit){spawnCredit=0;nextTimedRetry=Time.time+.25f;return;}
            bool invasion=spawnKills>0&&CurrentDailyEvent==DailyEncounterEvent.BossInvasion;
            var entry=RollMonsterEntry(invasion);
            if(entry==null||!SpawnOne(entry,invasion,invasion,regular:true)){
                spawnCredit=0;nextTimedRetry=Time.time+.25f;return;
            }
            initialMonsterSpawned=true;spawnCredit=0;
        }

        private int StageRosterLimit(MonsterSpawnSettings.StagePhase phase) => Mathf.Min(LivingMonsterLimit,
            Mathf.CeilToInt(Mathf.Min(LivingMonsterLimit, Mathf.Max(1, phase.livingLimit) * SwarmRate * Difficulty)));

        private void TickStagePhase(float seconds, MonsterSpawnSettings.StagePhase phase)
        {
            if (surgeRemaining > 0 && player)
            {
                int availableSurge = StageRosterLimit(phase) - LivingCountOnField();
                surgeRemaining = Mathf.Min(surgeRemaining, Mathf.Max(0, availableSurge));
                for (int i = 0; i < StageSpawnsPerFrame && surgeRemaining > 0; i++)
                {
                    float angle = surgeRemaining-- * 2.399963f;
                    Vector3 anchor = player.transform.position + 18f * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    var entry = RollMonsterEntry(false);
                    if (entry != null) SpawnOne(entry, regular: true, anchor: anchor);
                }
                return;
            }
            spawnCredit += seconds;
            if (pendingStageSpawns <= 0)
            {
                if (initialMonsterSpawned && spawnCredit < CurrentSpawnInterval) return;
                spawnCredit = 0;
                pendingStageSpawns = ScaledBatchSize(phase.batchSize);
            }
            int available = StageRosterLimit(phase) - LivingCountOnField();
            pendingStageSpawns = Mathf.Min(pendingStageSpawns, Mathf.Max(0, available));
            int count = Mathf.Min(pendingStageSpawns, StageSpawnsPerFrame);
            bool invasion = spawnKills > 0 && CurrentDailyEvent == DailyEncounterEvent.BossInvasion;
            for (int i = 0; i < count; i++)
            {
                var entry = RollMonsterEntry(invasion);
                if (entry == null || !SpawnOne(entry, invasion, invasion, regular: true))
                {
                    pendingStageSpawns = 0;
                    nextTimedRetry = Time.time + .25f;
                    break;
                }
                pendingStageSpawns--;
                initialMonsterSpawned = true;
            }
        }
    }
}
