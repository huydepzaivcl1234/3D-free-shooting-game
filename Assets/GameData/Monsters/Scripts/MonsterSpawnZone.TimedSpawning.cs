using UnityEngine;
namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        private float spawnElapsedSeconds,spawnCredit,nextTimedRetry;
        private int pendingStageSpawns, surgeRemaining;
        private const int StageSpawnsPerFrame = 4;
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
            ? RegularStageWavesActive ? ScaledBatchSize(phase.batchSize) / CurrentSpawnInterval : GhostRate
            : initialMonsterSpawned && spawnKills == 0 ? 0 : 1f / CurrentSpawnInterval;
        internal bool TryPrepareOpeningWave()
        {
            if (CoopRoom.Guest || HordeOnly) return true;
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
                if (RegularStageWavesActive) TickStagePhase(seconds, phase);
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
            BeginOrdinaryCluster();
            var entry=RollMonsterEntry();
            if(entry==null||!SpawnOne(entry,regular:true)){
                spawnCredit=0;nextTimedRetry=Time.time+.25f;return;
            }
            initialMonsterSpawned=true;spawnCredit=0;
        }

        private int StageRosterLimit(MonsterSpawnSettings.StagePhase phase)
        {
            // Leave as much room as possible for the first ghost batch without raising the hard cap.
            int limit = IsPreGhostRegularWave && spawnSettings.overtimeEnemy
                ? Mathf.Max(1, LivingMonsterLimit - ScaledBatchSize(spawnSettings.overtimeBatchSize))
                : LivingMonsterLimit;
            return Mathf.CeilToInt(Mathf.Min(limit, Mathf.Max(1, phase.livingLimit) * SwarmRate * Difficulty));
        }

        // Minute surges are a ring around the live player, not a jittered shrine anchor.
        private const float SurgeMinimumDistance = 25f;
        private const float SurgeAngleStep = 2.399963f;
        private const float SurgeInterval = .08f;
        private float nextSurgeRetry, surgeAngle, surgeStep;

        private void BeginMinuteSurge()
        {
            int limit = StagePhase is { } phase ? StageRosterLimit(phase) : LivingMonsterLimit;
            surgeRemaining = Mathf.Clamp(limit - LivingCountOnField(), 0, 100);
            surgeAngle = UnityEngine.Random.Range(0f, 2f * Mathf.PI);
            surgeStep = 2f * Mathf.PI / Mathf.Max(1, surgeRemaining);
            nextSurgeRetry = Time.time;
        }

        private Vector3 SurgeCandidate(float angle, int attempt)
        {
            // Rotate blocked candidates around the ring, never toward the player.
            // Search nearby arcs first, then probe the whole perimeter if blocked.
            if (attempt > 0) angle += attempt < 8 ? attempt * .063f : attempt * SurgeAngleStep;
            float radius = Mathf.Max(SurgeMinimumDistance, PlayerClearance) + .001f; // float precision at the perimeter
            return player.transform.position + radius * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private bool IsValidSurgeDistance(Vector3 point)
        {
            Vector3 offset = point - player.transform.position;
            float min = Mathf.Max(SurgeMinimumDistance, PlayerClearance);
            return offset.x * offset.x + offset.z * offset.z >= min * min;
        }

        private const float OrdinaryPlayerClearance = 10f;
        private const float OrdinaryClusterOffset = 5f;
        private float ordinaryClusterAngle = float.NaN;

        private float OrdinaryMinimumDistance => Mathf.Max(OrdinaryPlayerClearance, Mathf.Max(SpawnMinimumDistance, PlayerClearance));

        private void BeginOrdinaryCluster()
        {
            ordinaryClusterAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            // Favor a flank rather than spawning a fresh pack straight into a running player's path.
            if (player && player.TryGetComponent<Rigidbody>(out var body))
            {
                var travel = body.linearVelocity;
                if (travel.x * travel.x + travel.z * travel.z > .25f)
                {
                    float side = UnityEngine.Random.value < .5f ? -1f : 1f;
                    ordinaryClusterAngle = Mathf.Atan2(travel.z, travel.x) +
                        side * UnityEngine.Random.Range(.9f, 2.05f);
                }
            }
        }

        private Vector3 OrdinaryClusterCandidate(int attempt, out float angle)
        {
            if (!float.IsFinite(ordinaryClusterAngle)) BeginOrdinaryCluster();
            // Try the same little formation first. Near a cliff, look for open
            // ground in other sectors at the same radius rather than stepping inwards.
            int sector = attempt < 6 ? 0 : 1 + (attempt - 6) / 3;
            angle = ordinaryClusterAngle + sector * SurgeAngleStep;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var tangent = new Vector3(-direction.z, 0f, direction.x);
            float depth = OrdinaryMinimumDistance + OrdinaryClusterOffset + UnityEngine.Random.Range(-.9f, 1.15f);
            return player.transform.position + direction * depth + tangent * UnityEngine.Random.Range(-2.2f, 2.2f);
        }

        private bool IsValidOrdinarySpawn(Vector3 point)
        {
            var grid = WorldNavigationGrid.Instance;
            if (!player || !grid || !grid.isActiveAndEnabled || !grid.HasBaked || !grid.Contains(point)) return false;
            Vector3 delta = point - player.transform.position;
            float minimum = OrdinaryMinimumDistance;
            return delta.x * delta.x + delta.z * delta.z >= minimum * minimum;
        }

        private void TickStagePhase(float seconds, MonsterSpawnSettings.StagePhase phase)
        {
            if (surgeRemaining > 0 && player && Time.time >= nextSurgeRetry)
            {
                int availableSurge = StageRosterLimit(phase) - LivingCountOnField();
                surgeRemaining = Mathf.Min(surgeRemaining, Mathf.Max(0, availableSurge));
                if (surgeRemaining > 0)
                {
                    var entry = RollMonsterEntry();
                    if (entry == null || !SpawnOne(entry, regular: true, surgeAngle: surgeAngle))
                    {
                        // Keep this slot; ordinary spawns can still tick if the whole ring is blocked.
                        nextSurgeRetry = Time.time + .25f;
                        return;
                    }
                    surgeAngle += surgeStep;
                    surgeRemaining--;
                    nextSurgeRetry = Time.time + SurgeInterval;
                }
                return;
            }
            spawnCredit = Mathf.Min(spawnCredit + seconds, CurrentSpawnInterval + seconds);
            if (pendingStageSpawns <= 0)
            {
                if (initialMonsterSpawned && spawnCredit < CurrentSpawnInterval) return;
                spawnCredit = Mathf.Max(0f, spawnCredit - CurrentSpawnInterval);
                pendingStageSpawns = ScaledBatchSize(phase.batchSize);
                BeginOrdinaryCluster();
            }
            int available = StageRosterLimit(phase) - LivingCountOnField();
            pendingStageSpawns = Mathf.Min(pendingStageSpawns, Mathf.Max(0, available));
            int count = Mathf.Min(pendingStageSpawns, StageSpawnsPerFrame);
            for (int i = 0; i < count; i++)
            {
                var entry = RollMonsterEntry();
                if (entry == null || !SpawnOne(entry, regular: true))
                {
                    // This is still the same bounded wave, not additional spawn credit.
                    BeginOrdinaryCluster();
                    nextTimedRetry = Time.time + .25f;
                    break;
                }
                pendingStageSpawns--;
                initialMonsterSpawned = true;
            }
        }
    }
}
