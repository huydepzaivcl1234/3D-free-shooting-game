using GameData.Player.Script;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MiningSimulator.Ores
{
    public enum StageEnemyVariant { Normal, Elite, Miniboss, PortalBoss, EliteBoss, Challenge }

    internal static class StageEnemyCombat
    {
        // These encounters and their rewards belong to the player who activated the shrine.
        internal static bool IsPersonalEncounter(this StageEnemyVariant variant) =>
            variant is StageEnemyVariant.Challenge or StageEnemyVariant.PortalBoss;

        // Boss variants also have elite stat scaling, but keep their authored attacks.
        internal static bool ContactOnlyAgainstPlayer(this StageEnemyVariant variant, bool ranged) =>
            !ranged && (variant is StageEnemyVariant.Elite or StageEnemyVariant.Challenge);
    }

    public sealed partial class MonsterSpawnZone
    {
        private int minibossMask;
        private float difficultyBonus, nextMinibossAttempt;
        private bool portalBossActive, eliteChestDropped;
        private Vector3? portalPosition;
        [SerializeField] private bool stageBossShrines;
        private Vector3? bossShrinePosition;
        public bool StageExitReady { get; private set; }
        internal bool UsesStageBossShrines => stageBossShrines && UsesStageDirector && spawnSettings.stageBoss && !HasGodPortals;

        public int CurrentStage { get; private set; } = 1;
        public bool StageRunComplete { get; private set; }
        public float CurrentStageDuration => spawnSettings ? spawnSettings.StageDuration(CurrentStage) : 600f;
        internal bool UsesStageDirector => PlayerHuntMode && spawnSettings && spawnSettings.PhaseAt(0) != null;
        // Stage one has no stage increment. Avoid scanning phases for every kill.
        public float Difficulty => CurrentStage != 1 && UsesStageDirector
            ? 1 + (CurrentStage - 1) * Mathf.Max(0, spawnSettings.difficultyPerStage) + difficultyBonus + PlayerDifficultyBonus
            : PlayerHuntMode ? 1 + difficultyBonus + PlayerDifficultyBonus : 1f;

        internal static float DifficultyFor(PlayerStats stats)
        {
            MonsterSpawnZone encounter = null;
            foreach (var zone in activeZones)
            {
                if (!zone || !zone.isActiveAndEnabled || !zone.PlayerHuntMode || zone.playerStats != stats) continue;
                if (zone.UsesStageDirector) return zone.Difficulty;
                if (!encounter) encounter = zone;
            }
            return encounter ? encounter.Difficulty : 1f + DifficultyFromStats(stats);
        }

        private float PlayerDifficultyBonus => DifficultyFromStats(playerStats);

        private static float DifficultyFromStats(PlayerStats stats) => stats
            ? stats.CurseBonus + (stats.CoreData ? Mathf.Max(0f, stats.CoreData.curseDifficulty) : 0f)
            : 0f;
        private float SpawnDifficulty => Mathf.Min(Difficulty, 6f);
        private float MonsterRewardMultiplier => 1f + (Difficulty - 1f) * .5f;
        internal float? OrdinaryEnemyDefense => PlayerHuntMode && spawnSettings
            ? spawnSettings.OrdinaryDefense(Difficulty) : null;

        internal (float? gold, float? xp) EncounterRewardOverrides(
            MonsterRewardData species, StageEnemyVariant variant, GhostTier? ghostTier)
        {
            if (ghostTier is { } color) return GhostTuning.RewardFor(color);
            if (!spawnSettings) return (null, null);
            if (variant == StageEnemyVariant.PortalBoss)
                return (null, cursedEncounter ? spawnSettings.cursedPortalBossXp : spawnSettings.portalBossXp);
            if (variant == StageEnemyVariant.Miniboss && species)
            {
                if (spawnSettings.firstMiniboss && spawnSettings.firstMiniboss.SpeciesData == species)
                    return (null, spawnSettings.firstMinibossXp);
                if (spawnSettings.secondMiniboss && spawnSettings.secondMiniboss.SpeciesData == species)
                    return (null, spawnSettings.secondMinibossXp);
            }
            return (null, null);
        }

        public bool CanActivateStagePortal => UsesStageDirector && (HasGodPortals || spawnSettings.stageBoss) &&
            !StageRunComplete && !portalBossActive && !StageExitReady;

        // The vortex can be visible while the boss is alive; only StageExitReady allows passage.
        internal bool StagePortalEnergyActive => UsesStageDirector && !StageRunComplete &&
            (portalBossActive || StageExitReady);

        public void AddDifficulty(float amount)
        {
            if (float.IsFinite(amount) && amount > 0 && float.IsFinite(Difficulty + amount))
                difficultyBonus += amount;
        }

        public float SwarmRate
        {
            get
            {
                if (!UsesStageDirector || StageRunComplete) return 1;
                if (IsOvertime) return IsPreGhostRegularWave ? Mathf.Max(1f, spawnSettings.preGhostSwarmRate) : 1f;
                if (InSwarmWindow(spawnSettings.secondSwarmSecond)) return Mathf.Max(1, spawnSettings.secondSwarmRate);
                return InSwarmWindow(spawnSettings.firstSwarmSecond) ? Mathf.Max(1, spawnSettings.firstSwarmRate) : 1;
            }
        }

        private bool InSwarmWindow(float start) => spawnElapsedSeconds >= start &&
            spawnElapsedSeconds < start + Mathf.Max(1, spawnSettings.swarmDuration);

        private void TickDirectorEvents(float previousElapsed)
        {
            TickForestShrineSpawns();
            if (Mathf.FloorToInt(spawnElapsedSeconds / 60f) > Mathf.FloorToInt(previousElapsed / 60f) && !IsOvertime)
                BeginMinuteSurge();
            if (Time.timeScale <= 0 || previousElapsed >= CurrentStageDuration ||
                (Time.time < nextMinibossAttempt && !IsOvertime)) return;
            bool firstDue = MinibossDue(spawnSettings.firstMiniboss, spawnSettings.firstMinibossSecond, 1);
            bool secondDue = MinibossDue(spawnSettings.secondMiniboss, spawnSettings.secondMinibossSecond, 2);
            if (!firstDue && !secondDue) return;

            nextMinibossAttempt = Time.time + .5f;
            if (firstDue) TrySpawnMiniboss(spawnSettings.firstMiniboss, 1);
            if (secondDue) TrySpawnMiniboss(spawnSettings.secondMiniboss, 2);
        }

        private bool MinibossDue(MushroomMonster prefab, float at, int bit) => prefab &&
            (minibossMask & bit) == 0 && at <= CurrentStageDuration && spawnElapsedSeconds >= at;

        private void TrySpawnMiniboss(MushroomMonster prefab, int bit)
        {
            if (SpawnOne(DirectorEntry(prefab), variant: StageEnemyVariant.Miniboss))
                minibossMask |= bit;
        }

        private MonsterSpawnEntry DirectorEntry(MushroomMonster prefab)
        {
            foreach (var entry in RegularEntries)
                if (entry?.prefab == prefab) return entry;
            return new MonsterSpawnEntry { prefab = prefab };
        }

        private MonsterSpawnEntry FindDirectorEntry(string prefabName)
        {
            if (!spawnSettings) return null;
            foreach (var prefab in new[] { spawnSettings.firstMiniboss, spawnSettings.secondMiniboss, spawnSettings.stageBoss })
                if (prefab && prefab.name == prefabName) return DirectorEntry(prefab);
            return null;
        }

        private bool PlayerNearPortal(Vector3 point) => player && player.Health > 0f &&
            (player.transform.position - point).sqrMagnitude <= 16f;

        private bool PlayerAtStagePortal => CanActivateStagePortal && portalPosition is { } point && PlayerNearPortal(point);

        private string StagePortalPrompt()
        {
            if (StageExitReady)
                return bossShrinePosition is { } exit && PlayerNearPortal(exit)
                    ? MiningLocalization.Text("[E]  Enter stage exit", "[E]  Vào cổng thoát") : null;
            if (HasGodPortals && PlayerAtStagePortal)
                return MiningLocalization.Text("[E]  Challenge God Boss", "[E]  Triệu hồi God Boss");
            return !UsesStageBossShrines && PlayerAtStagePortal
                ? MiningLocalization.Text("[E]  Challenge Stage Boss", "[E]  Thách đấu trùm màn") : null;
        }

        internal void TickStagePortal(Vector3 point)
        {
            portalPosition = point;
            if (!PlayerAtStagePortal || Time.timeScale <= 0 || DebugSpawningPaused || restoringWorld ||
                (uiCoordinator && uiCoordinator.BlocksGameplay) || (stageLoot && stageLoot.ClaimsInteract) ||
                Keyboard.current?.eKey.wasPressedThisFrame != true) return;

            stageInteractFrame = Time.frameCount;
            if (HasGodPortals)
            {
                if (!TrySpawnPortalGod(point)) return;
                godPortalEncounter = true;
                BeginPortalEncounter(point);
                CaptureWorldsIfDue(force: true);
                GameSave.Save();
                return;
            }
            var entry = DirectorEntry(spawnSettings.stageBoss);
            portalBossActive = SpawnOne(entry, variant: StageEnemyVariant.PortalBoss, anchor: point) ||
                SpawnOne(entry, variant: StageEnemyVariant.PortalBoss);
            if (portalBossActive)
            {
                BeginPortalEncounter(point);
                CaptureWorldsIfDue(force: true);
            }
        }

        private bool TryStartShrineBoss(GodShrineState shrine)
        {
            if (!CanActivateStagePortal || shrine == null || shrine.used) return false;
            var entry = DirectorEntry(spawnSettings.stageBoss);
            if (!SpawnOne(entry, variant: StageEnemyVariant.PortalBoss, anchor: shrine.point)) return false;
            BeginPortalEncounter(shrine.point);
            shrine.used = true;
            if (shrine.instance) shrine.instance.SetActive(false);
            CaptureWorldsIfDue(force: true);
            return true;
        }

        internal void TickShrineExit(StagePortalVisual visual, Vector3 originalPosition)
        {
            if (!StageExitReady || restoringWorld)
            {
                visual.SetOpen(false);
                if (visual.gameObject.activeSelf) visual.gameObject.SetActive(false);
                return;
            }
            bossShrinePosition ??= originalPosition;
            var exit = bossShrinePosition.Value;
            visual.transform.position = exit;
            if (!visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
            visual.SetOpen(true);
            if (!player || player.Health <= 0f || Time.timeScale <= 0f ||
                (player.transform.position - exit).sqrMagnitude > 16f ||
                (uiCoordinator && uiCoordinator.BlocksGameplay) || (stageLoot && stageLoot.ClaimsInteract) ||
                Keyboard.current?.eKey.wasPressedThisFrame != true) return;
            stageInteractFrame = Time.frameCount;
            CompleteStageExit();
            CaptureWorldsIfDue(force: true);
        }

        internal float EliteSize => spawnSettings ? Mathf.Max(1f, spawnSettings.eliteSize) : 1.35f;
        internal float EliteHealth => spawnSettings ? Mathf.Max(1f, spawnSettings.eliteHealthMultiplier) : 4.5f;
        internal float EliteStats => spawnSettings ? Mathf.Max(1f, spawnSettings.eliteStats) : 1.35f;
        private float VariantSize(StageEnemyVariant variant) => variant == StageEnemyVariant.Normal ? 1f : EliteSize;
        private float VariantStats(StageEnemyVariant variant) => variant == StageEnemyVariant.Normal ? 1f : EliteStats;

        internal float EffectiveEliteChance => spawnSettings
            ? Mathf.Clamp01((spawnSettings.baseEliteSpawnChance + spawnElapsedSeconds / 60f * spawnSettings.eliteChancePerMinute) *
                Difficulty)
            : 0f;

        internal float VariantExperience(StageEnemyVariant variant) =>
            variant != StageEnemyVariant.Normal && spawnSettings ? Mathf.Max(1, spawnSettings.eliteXpMultiplier) : 1;

        internal void OnDirectorEnemyDefeated(StageEnemyVariant variant, Vector3 position, bool dropReward = true, int challengeId = 0)
        {
            if (!UsesStageDirector) return;
            if (variant == StageEnemyVariant.Challenge)
            {
                CompleteChallengeEnemy(challengeId, position);
                return;
            }
            bool scriptedBoss = variant is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss;
            if (dropReward && variant is StageEnemyVariant.Elite or StageEnemyVariant.PortalBoss)
                TryDropEliteFreeChest(variant, position + Vector3.up * .5f);
            else if (dropReward && (scriptedBoss || Random.value < spawnSettings.rewardChestChance))
                stageLoot?.GetComponent<SurvivorAbilityLoot>()?.DropReward(position);
            if (variant == StageEnemyVariant.Miniboss && playerStats)
                XPGemManager.For(playerStats).MagnetizeAllGems();
            if (variant != StageEnemyVariant.PortalBoss) return;

            remainingPortalBosses = Mathf.Max(0, remainingPortalBosses - 1);
            if (remainingPortalBosses + pendingPortalBosses > 0) return;
            portalBossActive = cursedEncounter = godPortalEncounter = false;
            bossShrinePosition ??= portalPosition ?? position;
            StageExitReady = true;
        }

        private void TryDropEliteFreeChest(StageEnemyVariant variant, Vector3 position)
        {
            if (!spawnSettings || !playerStats) return;
            bool scripted = variant is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss;
            bool guaranteed = spawnSettings.firstEliteFreeChestGuaranteed && !eliteChestDropped;
            float chance = spawnSettings.eliteFreeChestDropChance;
            if (scripted || guaranteed || (chance > 0f && (chance >= 1f || Random.value < chance)))
                eliteChestDropped |= XPGemManager.For(playerStats).DropPickup(PickupType.FreeChest, position, 1f, shareChest: !variant.IsPersonalEncounter());
        }

        private void CompleteStageExit()
        {
            StageExitReady = false;
            bossShrinePosition = null;
            if (CurrentStage >= 3) StageRunComplete = true;
            else
            {
                CurrentStage++;
                spawnElapsedSeconds = spawnCredit = overtimeCredit = nextTimedRetry = nextMinibossAttempt = 0;
                pendingStageSpawns = surgeRemaining = minibossMask = 0;
                initialMonsterSpawned = false;
            }
            GameSaveHost.RequestCheckpoint();
        }

        private void RestoreDirector(SavedWorld saved)
        {
            CurrentStage = Mathf.Clamp(saved.directorStage, 1, 3);
            difficultyBonus = float.IsFinite(saved.directorDifficultyBonus) ? Mathf.Max(0, saved.directorDifficultyBonus) : 0;
            StageRunComplete = CurrentStage == 3 && saved.directorRunComplete;
            eliteChestDropped = saved.eliteChestDropped;
            StageExitReady = saved.stageExitReady;
            bossCurses = Mathf.Clamp(saved.bossCurses, 0, 2);
            pendingPortalBosses = Mathf.Clamp(saved.pendingPortalBosses, 0, 2);
            cursedEncounter = saved.cursedEncounter;
            godPortalEncounter = saved.godPortalEncounter || saved.monsters.Exists(monster =>
                monster != null && monster.kind == 2 && monster.directorVariant == StageEnemyVariant.PortalBoss);
            RestoreChallenges(saved);
            bossShrinePosition = saved.hasBossShrinePosition ? saved.bossShrinePosition : null;
            remainingPortalBosses = saved.monsters.FindAll(monster => monster != null && monster.health > 0 &&
                monster.directorVariant == StageEnemyVariant.PortalBoss).Count;
            portalBossActive = remainingPortalBosses + pendingPortalBosses > 0;
            if (saved.directorStage != 0) minibossMask = saved.directorMinibossMask;
            else if (UsesStageDirector)
            {
                if (spawnElapsedSeconds >= spawnSettings.firstMinibossSecond) minibossMask |= 1;
                if (spawnElapsedSeconds >= spawnSettings.secondMinibossSecond) minibossMask |= 2;
            }
        }
    }

    public sealed partial class MushroomMonster
    {
        internal StageEnemyVariant DirectorVariant { get; private set; }
        internal bool FollowsStageDirector => zone && zone.UsesStageDirector && !IsSupportAlly && !IsGodSummon;

        internal int ChallengeId { get; private set; }
        internal void SetDirectorVariant(StageEnemyVariant variant, int challengeId = 0)
        {
            DirectorVariant = variant;
            ChallengeId = challengeId;
        }
    }
}
