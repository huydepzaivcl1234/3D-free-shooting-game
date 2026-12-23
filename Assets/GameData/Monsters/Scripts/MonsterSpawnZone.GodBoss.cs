using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        [Header("God Boss encounter")]
        [SerializeField] private GodBossData godBossData;
        private GodBossController godBoss;
        private float godRetry;
        private readonly List<MushroomMonster> godSummons = new();
        private const string GodAppearanceKey = "World.GodBoss.Appearance.v2";
        [SerializeField, Min(-1), Tooltip("-1 uses this world's count from Monster Spawn Settings. 0 disables shrine placement on this map.")]
        private int bossShrineCountOverride = -1;

        [System.Serializable]
        private sealed class GodShrineState
        {
            public Vector3 point;
            public bool used;
            [System.NonSerialized] public GameObject instance;
        }

        private readonly List<GodShrineState> godShrines = new();
        private readonly List<Vector3> bossShrinePlacement = new();
        private MapFeaturePopulator bossShrineFeatures;

        internal void AppendBossShrinePositions(List<Vector3> points)
        {
            int count = Mathf.Min(godShrines.Count, BossShrineCount);
            for (int i = 0; i < count; i++) points.Add(godShrines[i].point);
        }
        public GodBossController ActiveGodBoss => portalGodBosses.Count > 0 ? portalGodBosses[0] : godBoss;
        internal int TotalShrines => godShrines.Count;

        internal Transform ShrineMarker(int index)
        {
            var instance = godShrines[index].instance;
            return instance && instance.activeInHierarchy ? instance.transform : null;
        }
        internal int UsedShrines
        {
            get
            {
                int used = 0;
                foreach (var shrine in godShrines) if (shrine.used) used++;
                return used;
            }
        }
        private int BossShrineCount
        {
            get
            {
                if (!bossShrineFeatures) bossShrineFeatures = FindAnyObjectByType<MapFeaturePopulator>();
                int count = bossShrineFeatures?.InteractableSettings?.bossShrines ??
                    (bossShrineCountOverride >= 0 ? bossShrineCountOverride : spawnSettings ? spawnSettings.BossShrinesFor(spawnWorld) : 4);
                return Mathf.Clamp(count, 0, SurvivorIslandSettings.Interactables.MaximumPerType);
            }
        }

        private int stageInteractFrame = -1;

        // Portals, boss shrines and map shrines are polled by different components.
        // Resolve the same priority for both the visible prompt and the E key.
        private bool CanFocusShrine => stageInteractFrame != Time.frameCount && Time.timeScale > 0f &&
            !RunCheckpoint.IsRestoring && !restoringWorld && !RuneStation.PlayerUsesRuneTime &&
            (!uiCoordinator || !uiCoordinator.BlocksGameplay) && (!stageMenu || !stageMenu.IsOpen) &&
            (!stageLoot || !stageLoot.ClaimsInteract) && StagePortalPrompt() == null;

        // The stage-exit variant keeps its old rules. The independent encounter
        // stays available through overtime until the final Skull cleanup begins.
        private bool GodShrineWindowOpen => !StageRunComplete && !SkullCutoffReached &&
            (!IsOvertime || !UsesStageBossShrines || HasFoeShrines);

        private GodShrineState FocusedBossShrine() =>
            GodShrineWindowOpen && !DebugSpawningPaused && !HordeOnly &&
            (HasFoeShrines || !UsesStageBossShrines || CanActivateStagePortal) ? FindNearbyShrine() : null;

        internal bool ForestShrineHasFocus => CanFocusShrine && FocusedBossShrine() == null;

        private GodShrineState FindNearbyShrine()
        {
            if (!godBossData || !player || player.Health <= 0) return null;
            GodShrineState nearest = null;
            float best = godBossData.shrineInteractionRange * godBossData.shrineInteractionRange;
            foreach (var shrine in godShrines)
            {
                if (shrine.used || !shrine.instance) continue;
                float distance = (player.transform.position - shrine.point).sqrMagnitude;
                if (distance > best) continue;
                best = distance;
                nearest = shrine;
            }
            return nearest;
        }

        private void TickGodEncounter()
        {
            if (!PlayerHuntMode || !godBossData || !godBossData.prefab || Time.deltaTime <= 0) return;
            if (Time.time >= godRetry)
            {
                godRetry = Time.time + 1;
                int count = godBossData.shrinePrefab ? BossShrineCount : 0;
                for (int i = 0; i < godShrines.Count && i < count; i++)
                {
                    var saved = godShrines[i];
                    if (!saved.used && !saved.instance) CreateGodShrine(saved);
                }
                if (godShrines.Count < count) PopulateGodShrines(count);
            }

            if (UnityEngine.InputSystem.Keyboard.current?.eKey.wasPressedThisFrame == true &&
                CanFocusShrine && FocusedBossShrine() is { } shrine)
            {
                stageInteractFrame = Time.frameCount;
                bool activated = HasFoeShrines ? TrySummonFoe(shrine) :
                    UsesStageBossShrines ? TryStartShrineBoss(shrine) : !godBoss && TrySummonGod(shrine);
                if (activated && audioManager)
                    audioManager.PlayBossShrineSfx(shrine.point + Vector3.up);
            }
        }

        private void PopulateGodShrines(int count)
        {
            var features = bossShrineFeatures;
            var arena = features ? features.Arena : null;
            if (features && !features.PopulationReady) return;
            if (features) features.CaptureLootPositions(bossShrinePlacement);
            var grid = WorldNavigationGrid.Instance;

            bool Clear(Vector3 point)
            {
                if (grid && grid.IsPortalSpawnExcluded(point, 2f)) return false;
                if (Physics.CheckSphere(point + Vector3.up * .75f, .65f, ~0, QueryTriggerInteraction.Ignore))
                    return false;
                if (features && arena != null)
                    return features.FitsInteractablePlacement(bossShrinePlacement, point, arena.Center);
                foreach (var shrine in godShrines)
                    if (Vector3.ProjectOnPlane(shrine.point - point, Vector3.up).sqrMagnitude < 144f)
                        return false;
                return true;
            }

            for (int attempt = 0; attempt < 16 && godShrines.Count < count; attempt++)
            {
                Vector3 point;
                if (arena != null)
                {
                    if (!arena.TryGetFlatSpot(0, arena.MaxTier, UsesStageBossShrines ? 3.25f : 1.25f, 6f, Clear, out point, out _)) break;
                }
                else
                {
                    float distance = Random.Range(godBossData.shrineMinDistance,
                        Mathf.Max(godBossData.shrineMinDistance, godBossData.shrineMaxDistance));
                    var offset = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * distance;
                    if (!TryFindGround(player.transform.position + offset, out var ground) || !Clear(ground.point))
                        continue;
                    point = ground.point;
                }
                var shrine = new GodShrineState { point = point };
                godShrines.Add(shrine);
                bossShrinePlacement.Add(point);
                CreateGodShrine(shrine);
            }
        }

        private void CreateGodShrine(GodShrineState shrine)
        {
            if (!godBossData.shrinePrefab) return;
            var instance = Instantiate(godBossData.shrinePrefab, shrine.point, Quaternion.identity, transform);
            instance.name = HasFoeShrines ? "Boss Shrine" : "God Boss Shrine";
            shrine.instance = instance;
        }

        private bool TrySummonGod(GodShrineState shrine)
        {
            if (!GodShrineWindowOpen || HordeOnly || shrine == null || shrine.used || godBoss) return false;
            int living = LivingCountOnField();
            if (living > LivingMonsterLimit) return false;

            var motor = godBossData.prefab.GetComponent<CharacterController>();
            if (!motor) return false;
            float radius = motor.radius;
            float height = Mathf.Max(radius * 2, godBossData.height);
            for (int i = 0; i < 16; i++)
            {
                Vector3 offset = Quaternion.Euler(0, Random.Range(0,360f), 0) * Vector3.forward * godBossData.spawnDistance;
                if (!TryFindGround(shrine.point + offset, out var ground)) continue;
                if (Physics.CheckCapsule(ground.point + Vector3.up * (radius + .15f),
                    ground.point + Vector3.up * Mathf.Max(radius + .15f, height - radius), radius * .95f,
                    ~LayerMask.GetMask("Ragdoll"), QueryTriggerInteraction.Ignore)) continue;

                int appearance = Mathf.Max(1, GameSave.GetInt(GodAppearanceKey) + 1);
                var summoned = RentEnemy(godBossData.prefab, ground.point + Vector3.up * .1f, Quaternion.identity);
                if (!summoned) return false;
                // At saturation the ghost refill otherwise wins every available slot.
                // Recycle only after both placement and renting succeeded; no kill or loot.
                if (living == LivingMonsterLimit &&
                    (!nativeHorde || nativeHorde.Enemies == null ||
                     !nativeHorde.Enemies.TryRecycleForGodShrine(player.transform.position)))
                {
                    legacyPool.Return(summoned.gameObject);
                    return false;
                }
                godBoss = summoned;
                godBoss.Initialize(this, player, SpawnDayNumber, appearance, godBossData.ShrineMultiplier(spawnElapsedSeconds));
                godBoss.Defeated += OnGodDefeated;
                shrine.used = true;
                if (shrine.instance) shrine.instance.SetActive(false);
                GameSave.SetInt(GodAppearanceKey, appearance);
                CaptureWorldsIfDue(force: true);
                GameSave.Save();
                GameData.Player.Script.SurvivorMonsterDiscovery.Announce(godBoss, godBossData.prefab, MiningLocalization.TextKey("SURVIVOR_BOSS_LABEL", "Boss"), true);
                ForecastChanged?.Invoke();
                return true;
            }
            return false;
        }
        private void OnGodDefeated(GodBossController boss)
        {
            boss.Defeated -= OnGodDefeated;
            var cards = FindAnyObjectByType<MiningCardSystem>();
            if (cards) cards.TryDrop(boss.transform.position, true);
            if(godBossData&&godBossData.lootAndRewards){
                var loot=godBossData.lootAndRewards;
                float xpMultiplier = MonsterLootSettings.BossExperience(loot.boss.experienceMultiplier) * boss.ExperienceMultiplier;
                MonsterKillCredit.Notify(boss.Health.LastDamageSource,loot,true,MonsterLootSettings.RewardsFor(loot).experience*xpMultiplier);
                GrantRewards(loot,boss.transform.position,MonsterLootSettings.BossGold(loot.boss.goldMultiplier),
                    xpMultiplier,boss.AppearanceNumber,ResolveSupportKillPlayer(boss.Health.LastDamageSource));
            }
            NotifyDefeated(boss.transform.position);
            if (godBoss == boss) godBoss = null;
            ForecastChanged?.Invoke();
        }
        public void SummonGodMinions(GodBossController boss, float missingHealth)
        {
            if (DebugSpawningPaused) return;
            if (!boss || (boss != godBoss && !portalGodBosses.Contains(boss)) || !godBossData) return;
            godSummons.RemoveAll(m => !m || !m.Health || m.Health.Health <= 0 || m.IsDespawning);
            var entries = new List<MonsterSpawnEntry>(monsters);
            if (additionalRoster)
            { entries.Add(additionalRoster.nightThief); entries.Add(additionalRoster.nightSkullclaw); }
            var seen = new HashSet<MushroomMonster>();
            foreach (var entry in entries)
            {
                if (entry == null || !entry.prefab || !seen.Add(entry.prefab)) continue;
                for (int variant = 0; variant < (godBossData.summonBossVariants ? 2 : 1); variant++)
                {
                    if (godSummons.Count + (nativeHorde ? nativeHorde.SummonCount : 0) >= godBossData.maxLivingSummons || LivingCountOnField() >= LivingMonsterLimit) return;
                    if (variant == 1 && (entry.prefab.RewardData == null || entry.prefab.RewardData.boss == null)) continue;
                    for (int attempt = 0; attempt < 12; attempt++)
                    {
                        Vector3 point = boss.transform.position + Quaternion.Euler(0,Random.Range(0,360),0) * Vector3.forward * Random.Range(Mathf.Max(0,godBossData.summonMinimumDistance),Mathf.Max(godBossData.summonMinimumDistance,godBossData.summonMaximumDistance));
                        if (!TryFindGround(point, out var hit)) continue;
                        if ((player.transform.position-hit.point).sqrMagnitude < godBossData.summonMinimumPlayerDistance * godBossData.summonMinimumPlayerDistance) continue;
                        var capsule = entry.prefab.GetComponent<CharacterController>();
                        if (!capsule) continue;
                        Vector3 scale = Vector3.Scale(entry.prefab.transform.lossyScale, transform.lossyScale);
                        if (variant == 1) scale *= entry.prefab.RewardData.boss.ScaleMultiplier;
                        float radius = entry.prefab.EnvironmentRadius(capsule) * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                        float height = Mathf.Max(radius * 2f, entry.prefab.EnvironmentHeight(capsule) * Mathf.Abs(scale.y));
                        var grid = WorldNavigationGrid.Instance;
                        if (grid && !grid.IsSpawnPlacementClear(hit.point, radius, height)) continue;
                        Vector3 bottom = hit.point + Vector3.up * (radius + .1f);
                        Vector3 top = hit.point + Vector3.up * Mathf.Max(radius + .1f, height - radius);
                        if (Physics.CheckCapsule(bottom, top, radius, ~LayerMask.GetMask("Ragdoll"), QueryTriggerInteraction.Ignore)) continue;
                        if (variant == 0 && NativeSpeciesFor(entry.prefab) is { } data)
                        {
                            if (SpawnNativeRegular(entry, data, hit.point + Vector3.up * .05f, StageEnemyVariant.Normal,
                                overtime: false, summon: true,
                                summonHP: Mathf.Lerp(1, godBossData.summonHealthAtZeroBossHP, missingHealth),
                                summonDamage: Mathf.Lerp(1, godBossData.summonDamageAtZeroBossHP, missingHealth))) break;
                            continue;
                        }
                        var minion = RentEnemy(entry.prefab, hit.point + Vector3.up * .05f, Quaternion.identity);
                        if (!minion) break;
                        minion.Initialize(this, player, variant == 1, true);
                        GameData.Player.Script.SurvivorMonsterDiscovery.Announce(minion,entry,variant==1);
                        minion.ApplyEncounterModifiers(1, Mathf.Lerp(1, godBossData.summonDamageAtZeroBossHP, missingHealth),
                            Mathf.Lerp(1, godBossData.summonHealthAtZeroBossHP, missingHealth));
                        alive.Add(minion); liveSpecies[minion] = entry; godSummons.Add(minion);
                        break;
                    }
                }
            }
            ForecastChanged?.Invoke();
        }
        private void ResetGodEncounter()
        {
            ResetFoeAndPortalEncounters();
            if (godBoss) { godBoss.Defeated -= OnGodDefeated; legacyPool.Return(godBoss.gameObject); }
            foreach (var shrine in godShrines)
            {
                if (!shrine.instance) continue;
                if (shrine.instance) shrine.instance.SetActive(false);
                Destroy(shrine.instance);
            }
            godShrines.Clear();
            StageExitReady = false;
            bossShrinePosition = null;
            godBoss = null; godRetry = 0; godSummons.Clear();
        }
    }
}
