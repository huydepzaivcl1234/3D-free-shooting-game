using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        [Header("Horde Mushroom trial")]
        [SerializeField] private HordeEnemyBridge hordeMushroomPrefab;
        [SerializeField, Min(.1f)] private float hordeSpawnInterval = 2f;

        private readonly List<HordeEnemyBridge> horde = new();
        private readonly List<SavedMonster> suspendedRoster = new();
        private float hordeSpawnCredit;
        private MiningCardSystem hordeCards;
        private GameObject directKillSource;
        private static HordeSpeciesData[] nativeRoster;
        private static HordeSpeciesData defaultNativeSpecies;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetNativeRoster()
        {
            nativeRoster = null;
            defaultNativeSpecies = null;
        }

        private static HordeSpeciesData NativeSpeciesFor(MushroomMonster prefab)
        {
            LoadNativeRoster();
            if (!prefab) return null;
            foreach (var data in nativeRoster)
                if (data.rewards == prefab.SpeciesData && data.vat) return data;
            return null;
        }

        private static void LoadNativeRoster()
        {
            if (nativeRoster != null) return;
            nativeRoster = Resources.LoadAll<HordeSpeciesData>("");
            defaultNativeSpecies = Resources.Load<HordeSpeciesData>("Native Horde Mushroom");
        }
        [Header("Native Horde")]
        [SerializeField, Min(0)] private float hordeDespawnRadius = 65f;
        [SerializeField, Min(0)] private float hordeRenderDistance = 120f;
        private NativeHordeRuntime nativeHorde;
        private bool nativeInitFailed;
        internal NativeHordeRuntime NativeHorde => nativeHorde && !nativeHorde.IsBenchmark && nativeHorde.EnemyCount > 0
            ? nativeHorde : null;

        private bool PrepareNativeHorde()
        {
            if (nativeHorde) return nativeHorde.Species != null;
            if (nativeInitFailed) return false;
            if (!HordeIndirectBatch.SupportsDefaultShader())
            {
                nativeInitFailed = true;
                return false;
            }
            LoadNativeRoster();
            if (!defaultNativeSpecies) return false;
            var terrain = FindAnyObjectByType<TerrainGenerator>();
            if (!terrain || !terrain.HasLayout) return false;
            var runtime = gameObject.AddComponent<NativeHordeRuntime>();
            try
            {
                runtime.DespawnRadius = hordeDespawnRadius;
                runtime.MaxRenderDistance = hordeRenderDistance;
                var roster = nativeRoster;
                if (skullBoss && skullBoss.species)
                {
                    roster = new HordeSpeciesData[nativeRoster.Length + 1];
                    nativeRoster.CopyTo(roster, 0);
                    roster[^1] = skullBoss.species;
                }
                runtime.Begin(defaultNativeSpecies, terrain, this, player, roster: roster);
                if (playerStats) XPGemManager.For(playerStats).PrepareNativePickups();
                legacyHealthBars?.Dispose();
                legacyHealthBars = null;
                nativeHorde = runtime;
                return true;
            }
            catch (System.Exception error)
            {
                nativeInitFailed = true;
                Debug.LogWarning("Native Horde unavailable: " + error.Message, this);
                runtime.DisposeRun();
                Destroy(runtime);
                return false;
            }
        }

        [SerializeField, Min(1)] private int legacyPrewarmPerPrefab = 6;
        private EnemyGameObjectPool legacyPool;

        private void PrewarmLegacyEnemies()
        {
            legacyPool = gameObject.AddComponent<EnemyGameObjectPool>();
            foreach (var entry in monsters) Warm(entry?.prefab);
            foreach (var entry in RegularEntries) Warm(entry?.prefab);
            if (spawnSettings)
            {
                foreach (MonsterSpawnWorld world in System.Enum.GetValues(typeof(MonsterSpawnWorld)))
                    foreach (var entry in spawnSettings.EntriesFor(world)) Warm(entry?.prefab);
                Warm(spawnSettings.firstMiniboss);
                Warm(spawnSettings.secondMiniboss);
                Warm(spawnSettings.stageBoss);
                Warm(spawnSettings.overtimeEnemy);
            }
            Warm(godBossData ? godBossData.prefab : null);
            if (HasFoeShrines) legacyPool.Prewarm(FoeData.prefab.gameObject, 2);
            Warm(hordeMushroomPrefab);

            void Warm(Component enemy)
            {
                if (enemy) legacyPool.Prewarm(enemy.gameObject, legacyPrewarmPerPrefab);
            }
        }

        private T RentEnemy<T>(T prefab, Vector3 point, Quaternion rotation, bool loading = false) where T : Component
        {
            if (!prefab || !legacyPool || (!loading && SkullCutoffReached)) return null;
            var instance = legacyPool.Spawn(prefab.gameObject, point, rotation);
            if (!instance && loading)
            {
                legacyPool.Prewarm(prefab.gameObject, 1);
                instance = legacyPool.Spawn(prefab.gameObject, point, rotation);
            }
            return instance ? instance.GetComponent<T>() : null;
        }

        internal void ForgetPooledEnemy(MushroomMonster enemy)
        {
            alive.Remove(enemy);
            supportAllies.Remove(enemy);
            godSummons.Remove(enemy);
            liveSpecies.Remove(enemy);
        }

        internal void ForgetPooledBoss(GodBossController enemy)
        {
            if (godBoss == enemy) godBoss = null;
            portalGodBosses.Remove(enemy);
        }

        private void ReturnLegacyEnemies()
        {
            if (legacyPool) legacyPool.ReturnAll();
            alive.Clear();
            liveSpecies.Clear();
            supportAllies.Clear();
            godSummons.Clear();
        }

        private bool HordeOnly => hordeMushroomPrefab != null;

        internal static bool HasHordeOnlyRoster(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var zone in activeZones)
                if (zone && zone.HordeOnly && zone.gameObject.scene == scene) return true;
            return false;
        }

        private void TickHordeTrial(float deltaTime)
        {
            if (deltaTime <= 0f || !EnemyManager.Instance) return;
            EnemyManager.Instance.PlayerTarget = player.transform;
            for (int i = horde.Count - 1; i >= 0; i--)
                if (!horde[i]) RemoveHordeAt(i);
            bool useNative = PrepareNativeHorde();
            if (LivingCountOnField() >= LivingMonsterLimit) return;
            hordeSpawnCredit += deltaTime;
            if (hordeSpawnCredit < hordeSpawnInterval) return;
            if (!TryGetSpawnCandidate(out var candidate) || !TryFindGround(candidate, out var ground) ||
                !IsValidSpawnDistance(ground.point)) return;
            hordeSpawnCredit = 0f;
            var point = ground.point + Vector3.up * .04f;
            if (useNative) nativeHorde.Spawn(point);
            else SpawnHorde(point, Quaternion.identity);
        }

        private HordeEnemyBridge SpawnHorde(Vector3 point, Quaternion rotation)
        {
            var bridge = RentEnemy(hordeMushroomPrefab, point, rotation, restoringWorld);
            if (!bridge) return null;
            bridge.Bind(this, player);
            bridge.Slot = horde.Count;
            horde.Add(bridge);
            return bridge;
        }

        private void RemoveHordeAt(int index)
        {
            int last = horde.Count - 1;
            if (horde[index]) horde[index].Slot = -1;
            if (index != last)
            {
                horde[index] = horde[last];
                if (horde[index]) horde[index].Slot = index;
            }
            horde.RemoveAt(last);
        }

        private void ClearHordeTrial(bool dispose = true)
        {
            if (nativeHorde && !dispose) nativeHorde.ResetEncounter();
            else if (nativeHorde)
            {
                nativeHorde.DisposeRun();
                Destroy(nativeHorde);
                nativeHorde = null;
            }
            nativeInitFailed = false;
            foreach (var bridge in horde)
                if (bridge)
                {
                    legacyPool.Return(bridge.gameObject);
                }
            horde.Clear();
            suspendedRoster.Clear();
            hordeSpawnCredit = 0f;
        }

        internal CharacterHealth FindHordeTarget(HordeEnemyBridge bridge, CharacterHealth fallback)
        {
            var origin = bridge.transform.position;
            if (bridge.IsSupportAlly)
            {
                var manager = EnemyManager.Instance;
                var nearest = manager ? manager.GetNearestEnemy(origin, AllyTuning.allySearchRange) : null;
                return nearest ? nearest.Bridge?.Health : null;
            }

            float range = AllyTuning.enemyAggroRange;
            var scene = gameObject.scene;
            var ally = MushroomMonster.NearestSupportAlly(origin, scene, range);
            if (MushroomMonster.IsAllyCloser(origin, scene, ally, fallback, range)) return ally;
            return fallback && fallback.IsTargetable && fallback.isActiveAndEnabled ? fallback : null;
        }

        internal void HandleHordeDefeat(HordeEnemyBridge bridge, GameObject killer)
        {
            if (!bridge.IsSupportAlly)
            {
                var species = bridge.SpeciesData;
                Vector3 location = bridge.transform.position;
                var credited = ResolveSupportKillPlayer(killer);
                NotifyDefeated(location);
                MonsterKillCredit.Notify(killer, species, false, species ? MonsterLootSettings.RewardsFor(species).experience : 0f);
                if (species)
                {
                    if (!hordeCards) hordeCards = FindAnyObjectByType<MiningCardSystem>();
                    if (hordeCards) hordeCards.TryDrop(location, false, species);
                    GrantRewards(species, location + Vector3.up * .6f, creditedPlayer: credited);
                }
                TryDropStaminaPotion(location, StageEnemyVariant.Normal);
                if (TryRollSupportRevive(credited, out int level, out var tuning))
                {
                    var ally = SpawnHorde(location, bridge.transform.rotation);
                    if (ally) ally.ReviveAsAlly(level, tuning);
                }
            }
            if (bridge.Slot >= 0) RemoveHordeAt(bridge.Slot);
        }

        internal void HandleNativeHordeDefeat(Vector3 location, float facing, GameObject killer, HordeSpeciesData data,
            int level, StageEnemyVariant variant, int challengeId, byte ghostAppearance)
        {
            if (data.skullBoss)
            {
                OnSkullDefeated(killer, location, data.rewards);
                return;
            }
            var species = data.rewards;
            bool direct = directKillSource && (ReferenceEquals(killer, directKillSource) || killer == directKillSource);
            var credited = direct ? player : ResolveSupportKillPlayer(killer);
            NotifyDefeated(location);
            bool elite = variant != StageEnemyVariant.Normal;
            float encounterReward = elite ? ForestBossRewardMultiplier(variant) : 1f;
            float xpMultiplier = elite ? VariantExperience(variant) * encounterReward : 1f;
            GhostTier? ghostTier = ghostAppearance > 0 ? (GhostTier)(ghostAppearance - 1) : null;
            var (baseGold, baseXp) = elite || ghostTier.HasValue
                ? EncounterRewardOverrides(species, variant, ghostTier) : default;
            var rewards = MonsterLootSettings.RewardsFor(species);
            float killXp = baseXp ?? (rewards.experience * xpMultiplier);
            if (direct) MonsterKillCredit.NotifyPlayerKill(species, false, killXp);
            else MonsterKillCredit.Notify(killer, species, false, killXp);
            if (hordeCards || (hordeCards = FindAnyObjectByType<MiningCardSystem>()))
                hordeCards.TryDrop(location, false, species);
            float goldMultiplier = elite && spawnSettings ? Mathf.Max(1f, spawnSettings.eliteGoldMultiplier) : 1f;
            var dropPoint = location + Vector3.up * .6f;
            GrantRewardsCore(species, dropPoint, goldMultiplier * encounterReward, xpMultiplier, level, credited,
                dropGold: true, baseGoldOverride: baseGold, baseXpOverride: killXp, resolvedRewards: rewards,
                shareRewards: !variant.IsPersonalEncounter());
            if (elite && variant != StageEnemyVariant.Challenge)
                TryDropEliteFreeChest(variant, dropPoint);
            if (elite) OnDirectorEnemyDefeated(variant, location, dropReward: false, challengeId: challengeId);
            TryDropStaminaPotion(location, variant);
            if (nativeHorde && TryRollSupportRevive(credited, out int reviveLevel, out var tuning))
                nativeHorde.SpawnCompanion(location, reviveLevel, tuning, data);
        }

        private bool SpawnNativeRegular(MonsterSpawnEntry entry, HordeSpeciesData data, Vector3 point,
            StageEnemyVariant variant, bool overtime, bool summon = false, float summonHP = 1f, float summonDamage = 1f, float sizeMultiplier = 1f, int challengeId = 0)
        {
            if ((CoopRoom.Guest && !variant.IsPersonalEncounter()) || SkullCutoffReached || !PrepareNativeHorde()) return false;
            var rewards = data.rewards;
            int level = rewards.RollSpawnLevel(Random.value, playerStats ? playerStats.Level : 1, SpawnDayNumber);
            float multiplier = rewards.StatMultiplier(level);
            float low = Mathf.Max(.01f, Mathf.Min(rewards.randomStatMultiplier.x, rewards.randomStatMultiplier.y));
            float high = Mathf.Max(low, Mathf.Max(rewards.randomStatMultiplier.x, rewards.randomStatMultiplier.y));
            float hp = Random.Range(low, high) * multiplier;
            float damage = Random.Range(low, high) * (rewards is BreadMonsterData ? 1f : multiplier);
            if (UsesStageDirector && !overtime && !summon)
            {
                hp *= StageHealthMultiplier;
                damage *= Difficulty;
            }
            byte ghostAppearance = 0;
            float? baseHealth = null;
            if (overtime)
            {
                float minutes = OvertimeMinutes;
                var ghost = GhostTuning;
                var tier = ghost.TierAt(spawnElapsedSeconds / 60f);
                ghostAppearance = (byte)((int)tier + 1);
                baseHealth = ghost.BaseHealthFor(tier);
                float tierDamage = ghost.DamageFor(tier);
                hp *= Difficulty * (1 + minutes * spawnSettings.overtimeHealthPercentPerMinute * .01f);
                damage *= tierDamage * Difficulty * (1 + minutes * spawnSettings.overtimeDamagePercentPerMinute * .01f);
                if (data.flies) point.y += ghost.hoverHeight;
            }
            if (nativeHorde.Spawn(point, data, VariantSize(variant) * sizeMultiplier, level, hp * summonHP, damage * summonDamage, summon, variant, ghostAppearance, challengeId, baseHealth).generation == 0) return false;
            if (!summon) periodSpawns++;
            GameData.Player.Script.SurvivorMonsterDiscovery.AnnouncePrefab(entry.prefab, entry,
                variant is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss or StageEnemyVariant.EliteBoss);
            ForecastChanged?.Invoke();
            return true;
        }

        private bool TryRestoreHordeRecord(SavedMonster record)
        {
            bool isHorde = record.kind is 3 or 4;
            if (HordeOnly && !isHorde)
            {
                suspendedRoster.Add(record);
                return true;
            }
            if (!isHorde) return false;
            if (PrepareNativeHorde() && nativeHorde.Restore(record))
            {
                RestoredMonsterCount++;
                return true;
            }
            if (!hordeMushroomPrefab)
            {
                worldLoadFailed = true;
                Debug.LogError("Missing Horde species for saved enemy: " + record.prefab, this);
                return true;
            }
            var bridge = SpawnHorde(record.position, record.rotation);
            if (!bridge) { worldLoadFailed = true; return true; }
            bridge.Restore(record);
            RestoredMonsterCount++;
            return true;
        }
    }
}
