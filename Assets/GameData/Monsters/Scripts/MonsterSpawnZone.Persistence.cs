using System;
using System.Collections;
using System.Collections.Generic;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Threading.Tasks;
#endif
using UnityEngine;
using GameData.Player.Script;
namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        [Serializable] public sealed class SavedMonster
        {
            public string prefab,id,speciesId;
            public int kind,level,clip,day,appearance;
            public StageEnemyVariant directorVariant;
            public GhostTier ghostTier;
            public int challengeId;
            public byte nativeGhostAppearance;
            public Vector3 position,scale;
            public Quaternion rotation;
            public bool hasNativeSpeedMultiplier, unifiedEliteStats;
            public float nativeSpeedMultiplier = 1f;
            public float health,maxHealth,armor,resistance,resistanceScale=100,damage,burnDamage,clock,phase,cooldown,lifetime,crowdClimbHeight,godShrineStrength;
            public bool boss,summon,isElite;
            [Serializable] internal struct LegacyTraversal { public int mode; }
            [SerializeField] internal LegacyTraversal cliffTraversal;
            public bool hasLifetime;
            public void CaptureHealth(CharacterHealth h){id=RunStateFields.Id(h);health=h.Health;maxHealth=h.MaxHealth;armor=h.Armor;resistance=h.MagicResistance;resistanceScale=h.ResistanceScale;position=h.transform.position;rotation=h.transform.rotation;scale=h.transform.lossyScale;}
            public void RestoreHealth(CharacterHealth h){if(!string.IsNullOrEmpty(id))h.WorldSaveId=id;h.ConfigureSpawnHealth(maxHealth / FortuneRun.EnemyHP);h.RestoreSavedHealth(health);h.ConfigureDefenses(armor-FortuneRun.Armor,resistance-FortuneRun.Resist,resistanceScale);}
        }
        [Serializable] private sealed class SavedWorld
        {
            public int version=1;
            public float elapsed,credit,overtimeCredit;
            public float hostileHealthScale;
            public float skullRunSeconds, skullClearSeconds;
            public bool skullDefeated;
            public SkullFightState skullFight;
            public bool godShrinePlaced,godShrineUsed;
            public Vector3 godShrinePoint;
            public List<GodShrineState> godShrines;
            public int spawnPacingVersion,spawnKills;public bool initialMonsterSpawned;
            public int pendingStageSpawns;
            public int directorStage, directorMinibossMask;
            public float directorDifficultyBonus;
            public int bossCurses, pendingPortalBosses, challengeSize, challengeDefeated, challengePending;
            public bool cursedEncounter, godPortalEncounter;
            public Vector3 challengeAnchor;
            public ChallengeWave[] challenges;
            public bool directorRunComplete, eliteChestDropped;
            public bool stageExitReady, hasBossShrinePosition;
            public Vector3 bossShrinePosition;
            public string playerId;
            public RunCheckpoint.State runtime;
            public int day,thiefDay,thieves;
            public bool skullRolled,skullPending;
            public Vector3 playerPosition;
            public List<SavedMonster> monsters=new();
        }
        private bool restoringWorld,worldLoadFailed;
#if !UNITY_WEBGL || UNITY_EDITOR
        private Task<string> pendingWorldJson;
#endif
        private static bool worldStopping, worldSaveRequested;
        private static float nextWorldSave;
        public bool IsRestoringWorld=>restoringWorld;
        public int RestoredMonsterCount {get;private set;}
        [SerializeField, Tooltip("Optional permanent save ID. Give additional zones in the same world distinct IDs and do not rename them.")]
        private string worldSaveId;
        private const string ShippedLegacyWorldKey = "Survivor.WorldMonsters.v1/Assets/Scenes/SampleScene.unity/Map/Mushroom Spawn Zone";
        private const string WorldSavePrefix = "Survivor.WorldMonsters.v2/";
        internal static bool HasSavedRun => GameSave.HasKey(WorldSavePrefix + "world-1") ||
            GameSave.HasKey(ShippedLegacyWorldKey);
        internal const string CompletedRunArchiveKey = "Survivor.LastCompletedRun.v1";
        private const string LegacyWorldSavePrefix = "Survivor.WorldMonsters.v1/";
        private static readonly string[] NewRunSections =
        {
            WorldSavePrefix + "world-1", WorldSavePrefix + "world-2",
            ShippedLegacyWorldKey, ShippedLegacyWorldKey + "/World2",
            "MiningSimulator.PlayerProgress.v1", "MiningSimulator.DayNight.v1",
            "Survivor.SupportUpgrades.v1", "Survivor.AbilityLoot.v1", "Survivor.DailyLoot.v1",
            "ChestDefense.PlacedTowers.v1", "BaseTreasureChest.v1.Level",
            "BaseTreasureChest.v1.XP", "BaseTreasureChest.v1.Health",
            "Player.GunSpecialUpgrades.v1", "World.GodBoss.Appearance.v2", PlayerWallet.MoneySaveKey
        };
        [Serializable] private sealed class RunOutcome { public int version; public bool skullDefeated; }

        internal static bool PrepareCompletedRunForPlay(GameSaveStore store)
        {
            string current = WorldSavePrefix + "world-1";
            // The active stable checkpoint wins over a stale legacy checkpoint.
            string json = store.Contains(current) ? store.Get(current, null) : store.Get(ShippedLegacyWorldKey, null);
            if (string.IsNullOrEmpty(json)) return true;
            try
            {
                var outcome = JsonUtility.FromJson<RunOutcome>(json);
                if (outcome == null || outcome.version != 1 || !outcome.skullDefeated) return true;
            }
            catch (ArgumentException) { return true; } // Existing restore safeguards own invalid saves.

            // Run gold resets to the gameplay wallet default; account gems and unlocks stay.
            var keys = new HashSet<string>(NewRunSections, StringComparer.Ordinal);
            foreach (string key in store.SectionKeys)
                if (key.StartsWith(WorldSavePrefix, StringComparison.Ordinal) ||
                    key.StartsWith(LegacyWorldSavePrefix, StringComparison.Ordinal) ||
                    key.StartsWith("Survivor.UnityTerrain.TileSeed/", StringComparison.Ordinal) ||
                    key.StartsWith("Survivor.UnityTerrain.Seed/", StringComparison.Ordinal) ||
                    key.StartsWith("Survivor.TerracedArena.Seed/", StringComparison.Ordinal))
                    keys.Add(key);
            if (!store.ArchiveAndClearRun(keys, CompletedRunArchiveKey)) return false;
            TowerWorldSave.EndRunCache();
            return true;
        }

        private string StableWorldSaveKey => WorldSavePrefix +
            (!string.IsNullOrWhiteSpace(worldSaveId) ? worldSaveId.Trim() :
                spawnWorld == MonsterSpawnWorld.World2 ? "world-2" : "world-1");

        public string WorldSaveKey
        {
            get
            {
                string stable = StableWorldSaveKey;
                if (!Application.isPlaying || GameSave.HasKey(stable)) return stable;
                string path = transform.name;
                for (var parent = transform.parent; parent; parent = parent.parent)
                    path = parent.name + "/" + path;
                string legacy = "Survivor.WorldMonsters.v1/" + gameObject.scene.path + "/" + path +
                    (spawnWorld == MonsterSpawnWorld.World2 ? "/World2" : string.Empty);
                return ResolveWorldSaveKey(stable, legacy,
                    spawnWorld == MonsterSpawnWorld.World1 && string.IsNullOrWhiteSpace(worldSaveId)
                    ? ShippedLegacyWorldKey : null, GameSave.HasKey);
            }
        }

        internal static string ResolveWorldSaveKey(string stable, string legacy, string shippedLegacy, Func<string, bool> hasKey) =>
            hasKey(stable) ? stable : hasKey(legacy) ? legacy :
            shippedLegacy != null && hasKey(shippedLegacy) ? shippedLegacy : stable;

        // Shipped species have distinct reward types. Generic or duplicated types still need the
        // legacy name disambiguator; don't silently restore a different species when ambiguous.
        internal static string SavedSpeciesId(MonsterRewardData rewards) =>
            rewards && rewards.GetType() != typeof(MonsterRewardData) ? rewards.GetType().FullName : null;

        internal static bool HasWorldRestoreInProgress
        {
            get
            {
                foreach (var zone in activeZones)
                    if (zone && zone.IsRestoringWorld) return true;
                return false;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWorldSaving(){worldStopping = worldSaveRequested = false; nextWorldSave = 15;}
        internal static void ClearResetSchedules()
        {
            skullNights.Clear();
            worldStopping = worldSaveRequested = false;
            nextWorldSave = Time.unscaledTime + 15;
#if !UNITY_WEBGL || UNITY_EDITOR
            foreach (var zone in activeZones)
                if (zone) zone.pendingWorldJson = null;
#endif
        }
        internal static bool UsesCheckpointSaves
        {
            get
            {
                foreach (var zone in activeZones)
                    if (zone && zone.UsesStageDirector) return true;
                return false;
            }
        }

        public static bool CaptureWorldsIfDue(bool stopping=false,bool force=false, bool checkpoint=false)
        {
            if (RunCheckpoint.IsRestoring || HasWorldRestoreInProgress || GameSave.WorldRestoreFailed ||
                worldStopping || !Application.isPlaying) return false;
            if (!checkpoint && !stopping && UsesCheckpointSaves)
            {
                if (force) GameSaveHost.RequestCheckpoint();
                return false;
            }
            worldSaveRequested |= checkpoint || force || Time.unscaledTime >= nextWorldSave;
            bool busy = false;
#if !UNITY_WEBGL || UNITY_EDITOR
            foreach (var zone in activeZones)
            {
                if (!zone) continue;
                zone.PublishWorldJson();
                busy |= zone.pendingWorldJson != null;
            }
#endif
            if (!stopping && !checkpoint && (!worldSaveRequested || busy)) return false;

            worldSaveRequested = false;
            nextWorldSave = Time.unscaledTime + 15f;
            bool includeRuntime = true;
            foreach (var zone in activeZones)
            {
                if (!zone || !zone.started || zone.restoringWorld || zone.worldLoadFailed) continue;
                zone.SaveWorld(includeRuntime, background: !stopping && !checkpoint);
                includeRuntime = false;
            }
            if (stopping) worldStopping = true;
            return !includeRuntime;
        }
#if !UNITY_WEBGL || UNITY_EDITOR
        private void PublishWorldJson()
        {
            if (pendingWorldJson == null || !pendingWorldJson.IsCompleted) return;
            if (pendingWorldJson.IsFaulted)
                Debug.LogError("Could not serialize world autosave: " + pendingWorldJson.Exception?.GetBaseException().Message, this);
            else if (!pendingWorldJson.IsCanceled) GameSave.SetString(StableWorldSaveKey, pendingWorldJson.Result);
            pendingWorldJson = null;
        }
#endif

        public void SaveWorld(bool includeRuntime = true, bool background = false)
        {
            if(restoringWorld||worldLoadFailed||GameSave.WorldRestoreFailed||!started||!player)return;
#if UNITY_WEBGL && !UNITY_EDITOR
            background = false;
#else
            if (background && pendingWorldJson != null) return;
            pendingWorldJson = null;
#endif
            var save=new SavedWorld{playerId=RunStateFields.Id(player),elapsed=spawnElapsedSeconds,credit=spawnCredit,overtimeCredit=overtimeCredit,godShrines=godShrines,spawnPacingVersion=1,spawnKills=spawnKills,initialMonsterSpawned=initialMonsterSpawned,playerPosition=player.transform.position,day=SpawnDayNumber,thiefDay=thiefDay,thieves=spawnedThieves};
            save.pendingStageSpawns = pendingStageSpawns;
            save.directorStage = CurrentStage;
            save.directorMinibossMask = minibossMask;
            save.directorDifficultyBonus = difficultyBonus;
            save.bossCurses = bossCurses;
            save.pendingPortalBosses = pendingPortalBosses;
            save.cursedEncounter = cursedEncounter;
            CaptureFoeEncounter(save);
            save.challenges = (ChallengeWave[])challenges.Clone();
            save.hostileHealthScale = CoopRoom.HostileHealthScale;
            save.directorRunComplete = StageRunComplete;
            save.stageExitReady = StageExitReady;
            save.hasBossShrinePosition = bossShrinePosition.HasValue;
            save.bossShrinePosition = bossShrinePosition.GetValueOrDefault();
            save.eliteChestDropped = eliteChestDropped;
            if(additionalRoster&&skullNights.TryGetValue(additionalRoster,out var roll)){save.skullRolled=roll.IsRolledFor(save.day);save.skullPending=roll.Pending;}
            save.monsters.AddRange(suspendedRoster);
            if (nativeHorde) nativeHorde.Capture(save.monsters);
            if (skullBoss)
            {
                save.skullRunSeconds = skullRunSeconds;
                save.skullClearSeconds = skullClearSeconds;
                save.skullDefeated = skullDefeated;
                save.skullFight = CaptureSkullFight();
                save.monsters.RemoveAll(IsSkullRecord);
            }
            foreach (var bridge in horde)
                if (bridge && bridge.IsTargetable)
                {
                    var record = new SavedMonster { prefab = hordeMushroomPrefab.name, speciesId = SavedSpeciesId(bridge.SpeciesData) };
                    bridge.Capture(record);
                    save.monsters.Add(record);
                }
            foreach (var m in alive)
                if (m && m.Health && m.Health.Health > 0 && !m.IsDespawning && liveSpecies.TryGetValue(m, out var entry))
                {
                    var record = m.CaptureWorld(entry.prefab.name);
                    record.speciesId = SavedSpeciesId(entry.prefab.SpeciesData);
                    save.monsters.Add(record);
                }
            foreach (var god in GetComponentsInChildren<GodBossController>())
            {
                if (!god.Health || god.Health.Health <= 0f) continue;
                var record = new SavedMonster { kind = 2, day = god.EncounterDay, appearance = god.AppearanceNumber,
                    godShrineStrength = god.ShrineStrength, directorVariant = portalGodBosses.Contains(god) ?
                        StageEnemyVariant.PortalBoss : StageEnemyVariant.Normal };
                record.CaptureHealth(god.Health);
                save.monsters.Add(record);
            }
            if (includeRuntime)
            {
                if (playerStats) playerStats.SaveProgress(checkpoint: true);
                if (dayNight) dayNight.SaveClock(checkpoint: true);
                save.runtime = RunCheckpoint.Capture(player);
            }
            if (!background)
            {
                GameSave.SetString(StableWorldSaveKey, JsonUtility.ToJson(save));
                return;
            }

#if !UNITY_WEBGL || UNITY_EDITOR
            // These two records belong to live world systems. The remaining data is a detached capture.
            save.godShrines = new List<GodShrineState>(godShrines.Count);
            foreach (var shrine in godShrines) save.godShrines.Add(new GodShrineState { point = shrine.point, used = shrine.used });
            pendingWorldJson = Task.Run(() => JsonUtility.ToJson(save));
#endif
        }
        private void StartWorldRestore()
        {
            if (!GameSave.Store.Writable)
            {
                ReportWorldRestoreFailure(GameSave.Store.LastError ?? "Save is unavailable.");
                return;
            }
            // Upgrade old profiles once: already-unlocked normal species are not new discoveries.
            const string migration="Survivor.DiscoveryMigrated.v1";
            if(GameSave.GetInt(migration)==0){if(playerStats&&playerStats.Level>1)foreach(var e in monsters)if(e?.prefab&&e.RequiredPlayerLevel<=playerStats.Level&&e.RequiredSpawnDay<=SpawnDayNumber)SurvivorMonsterDiscovery.Remember(e.prefab);GameSave.SetInt(migration,1);}
            string key = WorldSaveKey;
            if (!GameSave.HasKey(key)) return;
            string json = GameSave.GetString(key);
            SavedWorld saved;
            try{saved=JsonUtility.FromJson<SavedWorld>(json);if(saved==null||saved.version!=1||saved.monsters==null)throw new Exception("Unsupported monster world save");}
            catch (Exception e) { ReportWorldRestoreFailure(e.Message); return; }
            restoringWorld = true;
            StartCoroutine(RestoreWorldSafely(saved));
        }
        private IEnumerator RestoreWorldSafely(SavedWorld saved)
        {
            var restore = RestoreWorld(saved);
            try
            {
                while (true)
                {
                    bool advanced = false;
                    try { advanced = restore.MoveNext(); }
                    catch (Exception e) { ReportWorldRestoreFailure(e.ToString()); }
                    if (!advanced) yield break;
                    yield return restore.Current;
                }
            }
            finally { (restore as IDisposable)?.Dispose(); }
        }

        private IEnumerator RestoreWorld(SavedWorld saved)
        {
            // Replace only the replicated crowd. Keep local shrine bosses, challenges and allies.
            if (CoopRoom.Guest)
                saved.monsters.RemoveAll(record => record == null ||
                    (record.kind != FoeSaveKind && record.kind != 2 && record.kind != 4 &&
                     !record.directorVariant.IsPersonalEncounter()));
            // A disconnect can save the local encounter at solo HP. Restore the
            // original damage fraction under the party size at re-entry.
            if (CoopRoom.Guest && saved.hostileHealthScale > 0f)
            {
                float ratio = CoopRoom.HostileHealthScale / saved.hostileHealthScale;
                foreach (var record in saved.monsters)
                {
                    if (record.kind != 3 || !record.directorVariant.IsPersonalEncounter()) continue;
                    record.health *= ratio;
                    record.maxHealth *= ratio;
                }
            }
            bool restoreRuntime = saved.runtime != null;
            var pauseCoordinator = uiCoordinator && uiCoordinator.isActiveAndEnabled ? uiCoordinator : null;
            float fallbackScale = Time.timeScale;
            TerrainGenerator terrain = null;
            try
            {
                if (restoreRuntime)
                {
                    RunCheckpoint.IsRestoring = true;
                    // Share the pause with the menu so closing it can't release an unfinished restore.
                    if (pauseCoordinator) pauseCoordinator.SyncCheckpointPause();
                    else Time.timeScale = 0f;
                }
                double startedAt = Time.realtimeSinceStartupAsDouble, advancedAt = startedAt;
                float lastProgress = -1f;
                while (!WorldNavigationGrid.Instance || !WorldNavigationGrid.Instance.HasBaked)
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    float progress = WorldNavigationGrid.Instance ? WorldNavigationGrid.Instance.BuildProgress : 0f;
                    if (progress > lastProgress) { lastProgress = progress; advancedAt = now; }
                    if (now - advancedAt >= 15 || now - startedAt >= 60)
                    {
                        ReportWorldRestoreFailure("Navigation grid did not finish baking.");
                        yield break;
                    }
                    yield return null;
                }
                if (GameSave.WorldRestoreFailed) yield break;
                if(player&&!string.IsNullOrEmpty(saved.playerId))player.WorldSaveId=saved.playerId;
                terrain = FindAnyObjectByType<TerrainGenerator>();
                if (terrain && terrain.MigratesLegacyRun)
                {
                    saved.playerPosition = terrain.RegroundActor(saved.playerPosition);
                    foreach (var record in saved.monsters)
                        if (record != null)
                        {
                            record.position = terrain.RegroundActor(record.position);
                            record.crowdClimbHeight = 0f;
                            record.cliffTraversal = default;
                        }
                    if (saved.skullFight != null)
                    {
                        saved.skullFight.position = terrain.RegroundActor(saved.skullFight.position);
                        saved.skullFight.meteorTarget = terrain.RegroundActor(saved.skullFight.meteorTarget);
                    }
                    RunCheckpoint.RegroundOnNewTerrain(saved.runtime, terrain);
                }
                ClearHordeTrial(dispose: false);
                ResetGodEncounter();
                ReturnLegacyEnemies();
                RestoredMonsterCount = 0;
                var navigation = WorldNavigationGrid.Instance;
                if (player && navigation)
                {
                    var capsule = player.GetComponent<CapsuleCollider>();
                    var scale = player.transform.lossyScale;
                    float radius = capsule ? capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) : .5f;
                    float height = capsule ? capsule.height * Mathf.Abs(scale.y) : 1.8f;
                    Vector3 spot = navigation.ResolvePortalSpawn(saved.playerPosition, radius, height);
                    if (spot != saved.playerPosition)
                    {
                        saved.playerPosition = spot;
                        RunCheckpoint.MoveSavedActor(saved.runtime, saved.playerId, spot);
                    }
                }
                if(player){var rb=player.GetComponent<Rigidbody>();if(rb){rb.position=saved.playerPosition;rb.linearVelocity=Vector3.zero;}player.transform.position=saved.playerPosition;}
                spawnElapsedSeconds=Mathf.Max(0,saved.elapsed);
                skullRunSeconds = Mathf.Max(saved.skullRunSeconds, spawnElapsedSeconds);
                skullClearSeconds = Mathf.Max(0f, saved.skullClearSeconds);
                skullDefeated = saved.skullDefeated;
                skullFight = saved.skullFight;
                skullHandle = default;
                RestoreDirector(saved);
                overtimeCredit=Mathf.Max(0,saved.overtimeCredit);
                godShrines.Clear();
                if (saved.godShrines != null)
                    godShrines.AddRange(saved.godShrines.FindAll(shrine => shrine != null));
                else if (saved.godShrinePlaced || saved.godShrineUsed)
                    godShrines.Add(new GodShrineState { point = saved.godShrinePoint, used = saved.godShrineUsed });
                if(saved.spawnPacingVersion==1){spawnKills=Mathf.Max(0,saved.spawnKills);initialMonsterSpawned=saved.initialMonsterSpawned;spawnCredit=Mathf.Clamp(saved.credit,0,CurrentSpawnInterval);}
                else{initialMonsterSpawned=saved.monsters.Count>0||saved.elapsed>0;spawnKills=initialMonsterSpawned&&saved.monsters.Count==0?1:0;spawnCredit=0;} // Older saves keep their monsters, discard old burst credits.
                thiefDay=saved.thiefDay;spawnedThieves=saved.thieves;
                pendingStageSpawns = StagePhase is { } phase ? Mathf.Clamp(saved.pendingStageSpawns, 0, Mathf.Max(1, phase.batchSize)) : 0;
                if(saved.day==SpawnDayNumber){scheduledDay=saved.day;if(additionalRoster&&saved.skullRolled){var roll=new SkullclawNightRoll();roll.Roll(saved.day,saved.skullPending?100:0,0);skullNights[additionalRoster]=roll;}}
                var roster = BuildSavedRoster();
                foreach(var record in saved.monsters){
                    if(record==null||record.health<=0)continue;
                    if (TryRestoreHordeRecord(record)) continue;
                    if (record.kind == FoeSaveKind)
                    {
                        if (RestoreFoeEncounter(record, saved, navigation)) RestoredMonsterCount++;
                        else worldLoadFailed = true;
                        continue;
                    }
                    if(record.kind==2){
                        if(!godBossData||!godBossData.prefab){worldLoadFailed=true;continue;}
                        var godMotor = godBossData.prefab.GetComponent<CharacterController>();
                        ResolvePortalRecord(record, saved.runtime, navigation, godMotor);
                        var god=RentEnemy(godBossData.prefab,record.position,record.rotation,loading:true);if(!god){worldLoadFailed=true;continue;}god.Initialize(this,player,record.day,Mathf.Max(1,record.appearance),record.godShrineStrength);record.RestoreHealth(god.Health);god.transform.localScale=Vector3.Scale(record.scale,new Vector3(1/transform.lossyScale.x,1/transform.lossyScale.y,1/transform.lossyScale.z));if (record.directorVariant == StageEnemyVariant.PortalBoss) BindPortalGod(god);
                        else { god.Defeated += OnGodDefeated; godBoss = god; }
                        RestoredMonsterCount++;
                        continue;
                    }
                    MonsterSpawnEntry entry = FindSavedEntry(roster, record);
                    if(entry==null){worldLoadFailed=true;continue;}
                    if (record.kind == 0 && terrain && (record.cliffTraversal.mode != 0 || record.crowdClimbHeight > .01f))
                        record.position = terrain.RegroundActor(record.position);
                    ResolvePortalRecord(record, saved.runtime, navigation, entry.prefab.GetComponent<CharacterController>());
                    if (NativeSpeciesFor(entry.prefab) is { } nativeData && PrepareNativeHorde())
                    {
                        if (nativeHorde.Restore(record, nativeData)) RestoredMonsterCount++;
                        else worldLoadFailed = true;
                        continue;
                    }
                    var m = RentEnemy(entry.prefab, record.position, record.rotation, loading: true);
                    if (!m) { worldLoadFailed = true; continue; }
                    m.Initialize(this, player, record.boss, record.summon);
                    m.RestoreWorld(record);
                    alive.Add(m);
                    liveSpecies[m] = entry;
                    if (record.summon) godSummons.Add(m);
                    RestoredMonsterCount++;
                }
                if (worldLoadFailed)
                {
                    ReportWorldRestoreFailure("One or more saved enemies could not be restored.");
                    yield break;
                }
                restoringWorld=false;
                if (restoreRuntime)
                {
                    yield return null;
                    double zoneDeadline = Time.realtimeSinceStartupAsDouble + 60;
                    while (HasWorldRestoreInProgress && !GameSave.WorldRestoreFailed)
                    {
                        if (Time.realtimeSinceStartupAsDouble >= zoneDeadline)
                        {
                            ReportWorldRestoreFailure("Another world zone did not finish restoring.");
                            yield break;
                        }
                        yield return null;
                    }
                    if (GameSave.WorldRestoreFailed) yield break;
                    try { RunCheckpoint.Restore(saved.runtime, player); }
                    catch (Exception e)
                    {
                        ReportWorldRestoreFailure(e.ToString());
                    }
                }
            }
            finally
            {
                restoringWorld = false;
                if (restoreRuntime)
                {
                    RunCheckpoint.IsRestoring = false;
                    if (pauseCoordinator) pauseCoordinator.SyncCheckpointPause();
                    else if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = fallbackScale;
                }
            }
            nextTimedRetry=Time.time+1;
            if (!worldLoadFailed && terrain && terrain.MigratesLegacyRun)
            {
                terrain.SaveSeed();
                SaveWorld();
                GameSave.Save();
            }
            ForecastChanged?.Invoke();
        }

        private void ReportWorldRestoreFailure(string detail)
        {
            worldLoadFailed = true;
            if (GameSave.WorldRestoreFailed) return;
            GameSave.BlockWorldWrites();
            Debug.LogError("Run restore stopped; original save preserved: " + detail, this);
            FindAnyObjectByType<GameMainMenu>(FindObjectsInactive.Include)?.OpenFromGameplay();
            var notifier = unlockNotifier ? unlockNotifier : FindAnyObjectByType<MiningUnlockNotifier>();
            if (notifier) notifier.ShowToast(GameSave.WorldRestoreError);
        }

        private List<MonsterSpawnEntry> BuildSavedRoster()
        {
            var entries = new List<MonsterSpawnEntry>();
            var seen = new HashSet<MushroomMonster>();
            void Add(MonsterSpawnEntry entry)
            {
                if (entry?.prefab && seen.Add(entry.prefab)) entries.Add(entry);
            }
            foreach (var entry in RegularEntries) Add(entry);
            foreach (var entry in monsters) Add(entry);
            if (additionalRoster)
            {
                Add(additionalRoster.nightThief);
                Add(additionalRoster.nightSkullclaw);
            }
            if (spawnSettings)
                foreach (var prefab in new[] { spawnSettings.firstMiniboss, spawnSettings.secondMiniboss, spawnSettings.stageBoss })
                    if (prefab) Add(DirectorEntry(prefab));
            Add(GetOvertimeEntry());
            return entries;
        }

        private static MonsterSpawnEntry FindSavedEntry(List<MonsterSpawnEntry> roster, SavedMonster record)
        {
            MonsterSpawnEntry match = null;
            bool ambiguous = false;
            foreach (var entry in roster)
            {
                if (string.IsNullOrEmpty(record.speciesId))
                {
                    if (entry.prefab.name == record.prefab) return entry;
                    continue;
                }
                if (SavedSpeciesId(entry.prefab.SpeciesData) != record.speciesId) continue;
                if (entry.prefab.name == record.prefab) return entry;
                if (match != null) ambiguous = true;
                else match = entry;
            }
            return ambiguous ? null : match;
        }

        private static void ResolvePortalRecord(SavedMonster record, RunCheckpoint.State runtime,
            WorldNavigationGrid navigation, CharacterController motor)
        {
            if (!navigation || !motor) return;
            float radius = motor.radius * Mathf.Max(Mathf.Abs(record.scale.x), Mathf.Abs(record.scale.z));
            float height = motor.height * Mathf.Abs(record.scale.y);
            Vector3 position = navigation.ResolvePortalSpawn(record.position, radius, height);
            if (position == record.position) return;
            record.position = position;
            RunCheckpoint.MoveSavedActor(runtime, record.id, position);
        }
    }
}



