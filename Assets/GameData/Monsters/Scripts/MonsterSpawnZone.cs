using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace MiningSimulator.Ores
{
    [Serializable]
    public sealed class MonsterSpawnEntry
    {
        public MushroomMonster prefab;
        public Sprite icon;
        [Tooltip("Optional localized name used by unlock notifications. Empty uses the prefab name.")]
        public string displayName;
        [Tooltip("Relative spawn weight. With entries 75 and 25 the probabilities are 75% and 25%. 0 disables this species.")]
        [Min(0f)] public float chance = 100f;
        [Tooltip("This species enters the daily spawn pool at this player level. Boss rules still apply separately.")]
        [HideInInspector,Min(1)] public int minimumPlayerLevel = 1;
        [Min(0f), Tooltip("Elapsed stage seconds before this species joins the world spawn pool.")]
        public float firstSpawnSecond;
        public int RequiredSpawnDay=>prefab&&prefab.SpeciesData?Mathf.Max(1,prefab.SpeciesData.minimumSpawnDay):1;
        public int RequiredPlayerLevel=>Mathf.Max(Mathf.Max(1,minimumPlayerLevel),prefab&&prefab.SpeciesData?prefab.SpeciesData.minimumPlayerLevelToSpawn:1);
    }
    public sealed class DailyMonsterForecast
    {
        public MonsterSpawnEntry Entry { get; internal set; }
        public int Planned { get; internal set; }
        public int Spawned { get; internal set; }
        public int Skipped { get; internal set; }
        public int Remaining => Mathf.Max(0, Planned - Spawned - Skipped);
    }
    // Retain the script identity/GUID so existing scenes keep their spawn table.
    // This is a mining encounter spawner, not a bounded spawn zone anymore.
    [AddComponentMenu("Survivor/Monster Spawner")]
    public sealed partial class MonsterSpawnZone : MonoBehaviour
    {
        internal bool RoomChest(Vector3 point) => playerStats && RewardPickups.DropPickup(PickupType.FreeChest, point, 1f);
        internal void RoomDrop(Vector3 p, float xp, float gold) => RewardPickups.DropRewards(p, ref xp, ref gold);
        private static readonly HashSet<MonsterSpawnZone> activeZones = new();
        public static bool DebugSpawningPaused { get; set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveZones() { activeZones.Clear(); DebugSpawningPaused = false; }

        public static bool AreEncountersCleared(DayNightSystem clock)
        {
            if (DebugSpawningPaused) return false;
            bool found = false;
            foreach (var zone in activeZones)
            {
                if (!zone || zone.dayNight != clock) continue;
                found = true;
                if (!zone.IsCurrentPeriodCleared) return false;
            }
            if (!found) return false;
            // Include summoned/independently spawned enemies, not only the wave budget.
            foreach (var monster in MushroomMonster.Monsters)
                if (monster && monster.isActiveAndEnabled && !monster.IsDespawning &&
                    monster.Health && monster.Health.Health > 0f) return false;
            return true;
        }

        public bool IsCurrentPeriodCleared
        {
            get
            {
                if (!started || dayNight == null || scheduledDay != dayNight.DayNumber) return false;
                if ((godBoss && godBoss.Health && godBoss.Health.Health > 0f) || shrineFoes.Count > 0 || portalGodBosses.Count > 0 ||
                (nativeHorde && nativeHorde.HostileCount > 0)) return false;
                foreach (var monster in alive)
                    if (monster && monster.isActiveAndEnabled && !monster.IsDespawning &&
                        monster.Health && monster.Health.Health > 0f) return false;
                if (dayNight.CurrentPeriod == SpawnPeriod && nextWave < waves.Count) return false;
                if (dayNight.CurrentPeriod == MiningTimePeriod.Night &&
                    additionalRoster != null && !RuneStation.PlayerUsesRuneTime)
                {
                    if (CanSpawnSpecies(additionalRoster.nightThief) &&
                        spawnedThieves < additionalRoster.thievesPerNight) return false;
                    var skull = additionalRoster.nightSkullclaw;
                    if (CanSpawnSpecies(skull) && skull.prefab.SpeciesData is SkullclawData)
                        if (!skullNights.TryGetValue(additionalRoster, out var roll) ||
                            !roll.IsRolledFor(dayNight.DayNumber) || roll.Pending) return false;
                }
                return true;
            }
        }
        [SerializeField] private List<MonsterSpawnEntry> monsters = new();
        [Tooltip("Additional species. Authored scene entries take precedence if the prefab already exists.")]
        [SerializeField] private MonsterSpawnRoster additionalRoster;
        [SerializeField] private NavMeshSurface miningSurface;
        [Header("Encounter objective")]
        [Tooltip("Disable for player-hunt scenes: no chest is created or required; spawn around this zone instead.")]
        [SerializeField] private bool requireTreasureChest = true;
        [HideInInspector,Min(.5f), SerializeField] private float minimumSpawnDistance = 4f;
        [HideInInspector,Min(.5f), SerializeField] private float maximumSpawnDistance = 7f;
        [SerializeField] private MonsterSpawnSettings spawnSettings;
        public MonsterSpawnSettings SpawnSettings => spawnSettings;
        [SerializeField] private MonsterSpawnWorld spawnWorld;
        private bool UsesWorldSchedule => PlayerHuntMode && spawnSettings && spawnSettings.HasWorldSchedules;
        private IReadOnlyList<MonsterSpawnEntry> RegularEntries => UsesWorldSchedule ? spawnSettings.EntriesFor(spawnWorld) : monsters;
        public Vector3 SpawnCenter => requireTreasureChest && TreasureChest.Active ? TreasureChest.Active.transform.position : spawnSettings && spawnSettings.followPlayer && player ? player.transform.position : transform.position;
        public float SpawnMinimumDistance => Mathf.Max(.5f, requireTreasureChest && TreasureChest.Active ? TreasureChest.Active.Data.monsterSpawnMinimumDistance : spawnSettings ? spawnSettings.minimumDistance : minimumSpawnDistance);
        public float SpawnMaximumDistance => Mathf.Max(SpawnMinimumDistance, requireTreasureChest && TreasureChest.Active ? TreasureChest.Active.Data.monsterSpawnMaximumDistance : spawnSettings ? spawnSettings.maximumDistance : maximumSpawnDistance);
        private float PlayerClearance => Mathf.Max(0,spawnSettings ? spawnSettings.minimumPlayerDistance : minimumPlayerDistance);
        public bool PlayerHuntMode => !requireTreasureChest;
        [HideInInspector,Min(0f), SerializeField] private float minimumPlayerDistance = 3f;
        [SerializeField] private DayNightSystem dayNight;
        public MiningTimePeriod SpawnPeriod => MiningTimePeriod.Day;
        // Preserve serialized daily-wave settings for older scenes and editor probes.
        [HideInInspector, SerializeField] internal int minimumPerDay = 3;
        [HideInInspector, SerializeField] internal int maximumPerDay = 12;
        [Tooltip("Extra daily monsters per current day number. 1 means roll + current day.")]
        [HideInInspector, SerializeField] internal int extraMonstersPerDayNumber = 1;
        [Tooltip("Total daily cap across every species, including boss variants.")]
        [HideInInspector, SerializeField] internal int dailyMonsterCap = 50;
        [Range(1, 12), SerializeField] internal int maximumPerWave = 3;
        [Range(0.01f, 0.99f), SerializeField] internal float largerWaveRelativeWeight = 0.35f;
        [HideInInspector, SerializeField] internal bool showDailyForecast = false;
        [HideInInspector, SerializeField] internal int maximumAlive = 6;
        public const int MaximumLivingMonsters = 3000; // Default fallback; Game Data owns the live limit.
        public int LivingMonsterLimit=>spawnSettings?Mathf.Clamp(spawnSettings.maximumLivingMonsters, 1, MaximumLivingMonsters):MaximumLivingMonsters;
        [Min(0.1f), SerializeField] private float minimumSpacing = 2f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private CharacterHealth player;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private MiningItemSystem inventory;
        [SerializeField] private EconomyUpgradeSystem upgradeSystem;
        [SerializeField] private CurrencyRewardPopup moneyPopupPrefab;
        [SerializeField] private GameUiData moneyPopupUiData;
        [Header("Monster unlock notifications")]
        [SerializeField] private bool showUnlockNotifications = true;
        [SerializeField] private MiningUnlockNotifier unlockNotifier;
        [Header("Debug - opt-in only")]
        [Tooltip("Test species before their unlock day without changing the world day. Does not bypass boss gates.")]
        [SerializeField] private bool debugIgnoreSpeciesLevel;
        private PlayerStats playerStats;
        private XPGemManager rewardPickups;
        internal PickupManager.RewardScope BatchHordeRewards() => rewardPickups ? rewardPickups.BatchRewards() : default;
        private XPGemManager RewardPickups => rewardPickups ? rewardPickups :
            rewardPickups = XPGemManager.For(playerStats);
        private int lastKnownPlayerLevel;
        private readonly HashSet<MushroomMonster> announcedSpecies = new();
        private readonly HashSet<MushroomMonster> announcedBosses = new();
        private MiningAudioManager audioManager;
        private readonly List<MushroomMonster> alive = new();
        private readonly Dictionary<MushroomMonster, MonsterSpawnEntry> liveSpecies = new();
        private UiPanelCoordinator uiCoordinator;
        private readonly RaycastHit[] groundHits = new RaycastHit[64];
        private bool started;
        private readonly List<DailyMonsterForecast> forecast = new();
        private readonly List<SpawnWave> waves = new();
        private int scheduledDay = -1, nextWave;
        private int thiefDay = -1, spawnedThieves;
        private float nextThiefRetry;
        private sealed class SpawnWave
        {
            public float Progress;
            public readonly List<DailyMonsterForecast> Members = new();
            public int Completed;
        }
        public IReadOnlyList<DailyMonsterForecast> DailyForecast => forecast;
        public int ForecastDay => scheduledDay;
        public int SpawnDayNumber => dayNight != null ? Mathf.Max(1, dayNight.DayNumber) : 1;
        public event Action ForecastChanged;
        public event Action<Vector3> PeriodCleared;
        private int rewardDay=-1, periodSpawns;private MiningTimePeriod rewardPeriod;
        private bool periodRewarded, periodHasKill;private Vector3 lastKillPoint;
        public void NotifyDefeated(Vector3 point){if(spawnKills<int.MaxValue)spawnKills++;if(spawnKills==1)spawnCredit=0;periodHasKill=true;lastKillPoint=point;}
        internal static float StaminaPotionChance(StageEnemyVariant variant, bool isBoss) =>
            !isBoss && (variant is StageEnemyVariant.Normal or StageEnemyVariant.Elite or StageEnemyVariant.Challenge) ? .05f : 0f;

        internal void TryDropStaminaPotion(Vector3 location, StageEnemyVariant variant, bool isBoss = false)
        {
            if (!Application.isPlaying || !playerStats) return;
            float chance = StaminaPotionChance(variant, isBoss);
            if (chance > 0f && UnityEngine.Random.value < chance)
                RewardPickups.DropStaminaPotion(location);
        }

        public bool IsPeriodClearForReward
        {
            get
            {
                if(dayNight==null||periodSpawns==0||!periodHasKill||AliveCount>0)return false;
                if(dayNight.CurrentPeriod==SpawnPeriod&&nextWave<waves.Count)return false;
                if(dayNight.CurrentPeriod==MiningTimePeriod.Night&&additionalRoster!=null)
                {
                    if(CanSpawnSpecies(additionalRoster.nightThief)&&spawnedThieves<additionalRoster.thievesPerNight)return false;
                    var skull=additionalRoster.nightSkullclaw;
                    if(CanSpawnSpecies(skull)&&skull.prefab.SpeciesData is SkullclawData)
                        if(!skullNights.TryGetValue(additionalRoster,out var roll)||!roll.IsRolledFor(dayNight.DayNumber)||roll.Pending)return false;
                }
                return true;
            }
        }
        public int AliveCount => alive.Count + (nativeHorde ? nativeHorde.HostileCount : 0);
        public DayNightSystem DayNight => dayNight;
        public bool HasForecastBoss
        {
            get
            {
                foreach (var monster in alive)
                    if (monster != null && monster.IsBoss && !monster.IsDespawning &&
                        monster.Health != null && monster.Health.Health > 0f) return true;
                return false;
            }
        }
        public IReadOnlyList<MonsterSpawnEntry> MonsterEntries => monsters;
        public int GetAliveCount(MonsterSpawnEntry entry)
        {
            int count = 0;
            foreach (var monster in alive)
                if (monster != null && !monster.IsDespawning && monster.Health != null && monster.Health.Health > 0f &&
                    liveSpecies.TryGetValue(monster, out var species) && species == entry) count++;
            return count;
        }
        private bool TryGetMineSurface(out NavMeshSurface surface)
        {
            if (miningSurface == null && WorldNavigationBootstrap.Instance != null)
                miningSurface = WorldNavigationBootstrap.Instance.GetComponent<NavMeshSurface>();
            surface = miningSurface;
            // Use the authored mining bake, never a separate monster rectangle.
            return surface != null && surface.isActiveAndEnabled && surface.navMeshData != null &&
                surface.collectObjects == CollectObjects.Volume;
        }

        private static NavMeshQueryFilter MineFilter(NavMeshSurface surface) =>
            new NavMeshQueryFilter { agentTypeID = surface.agentTypeID, areaMask = NavMesh.AllAreas };

public bool IsInsideMine(Vector3 point)
        {
            if (miningSurface == null && WorldNavigationBootstrap.Instance != null)
                miningSurface = WorldNavigationBootstrap.Instance.GetComponent<NavMeshSurface>();
            if (miningSurface == null) return true;
            Vector3 local = miningSurface.transform.InverseTransformPoint(point) - miningSurface.center;
            return Mathf.Abs(local.x) <= miningSurface.size.x * .5f &&
                Mathf.Abs(local.z) <= miningSurface.size.z * .5f;
        }

public bool TryGetMineEntryPoint(Vector3 origin, out Vector3 point)
        {
            point = origin;
            var grid = WorldNavigationGrid.Instance;
            if (grid == null || !grid.HasBaked) return false;
            if (miningSurface == null && WorldNavigationBootstrap.Instance != null)
                miningSurface = WorldNavigationBootstrap.Instance.GetComponent<NavMeshSurface>();
            if (miningSurface == null) return grid.TryProject(origin, grid.StandProjectionRadius, out point);
            Vector3 local = miningSurface.transform.InverseTransformPoint(origin) - miningSurface.center;
            local.x = Mathf.Clamp(local.x, -miningSurface.size.x * .45f, miningSurface.size.x * .45f);
            local.z = Mathf.Clamp(local.z, -miningSurface.size.z * .45f, miningSurface.size.z * .45f);
            return grid.TryProject(miningSurface.transform.TransformPoint(local + miningSurface.center),
                grid.StandProjectionRadius, out point);
        }

private bool TryGetSpawnCandidate(out Vector3 position, bool preferAhead = false)
        {
            position = default;
            var chest = TreasureChest.Active;
            var grid = WorldNavigationGrid.Instance;
            if (grid == null || !grid.isActiveAndEnabled || !grid.HasBaked) return false;
            if (requireTreasureChest && (chest == null || !chest.IsAlive || chest.Data == null)) return false;
            float min = SpawnMinimumDistance;
            float max = SpawnMaximumDistance;
            float radius = Mathf.Sqrt(UnityEngine.Random.Range(min * min, max * max));
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            if (preferAhead && player && player.TryGetComponent<Rigidbody>(out var body))
            {
                Vector3 travel = body.linearVelocity;
                if (travel.x * travel.x + travel.z * travel.z > .25f)
                    angle = Mathf.Atan2(travel.z, travel.x) + UnityEngine.Random.Range(-1.1f, 1.1f);
            }
            position = SpawnCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            return true;
        }

private bool IsValidSpawnDistance(Vector3 position)
        {
            var chest = TreasureChest.Active;
            var grid = WorldNavigationGrid.Instance;
            if (grid == null || !grid.isActiveAndEnabled || !grid.HasBaked || !grid.Contains(position)) return false;
            if (requireTreasureChest && (chest == null || chest.Data == null)) return false;
            Vector3 offset = position - SpawnCenter;
            offset.y = 0f;
            float min = SpawnMinimumDistance;
            float max = SpawnMaximumDistance;
            return offset.sqrMagnitude >= min * min && offset.sqrMagnitude <= max * max;
        }


public bool TryGetPatrolPoint(Vector3 origin,out Vector3 point)
        {
            point=origin;
            var grid=WorldNavigationGrid.Instance;
            if(grid==null || !grid.HasBaked)return false;
            Vector3 start=grid.AreaBounds.min,size=grid.AreaBounds.size;
            for(int attempt=0;attempt<12;attempt++)
            {
                var candidate=start+new Vector3(UnityEngine.Random.Range(size.x*.1f,size.x*.9f),0,UnityEngine.Random.Range(size.z*.1f,size.z*.9f));
                if(grid.TryProject(candidate,grid.StandProjectionRadius,out point))return true;
            }
            return false;
        }


        private void Start()
        {
            if(WorldNavigationGrid.Instance==null) gameObject.AddComponent<WorldNavigationGrid>();
            var chestData=Resources.Load<TreasureChestData>("TreasureChestData");
            if(requireTreasureChest && TreasureChest.Active==null && chestData!=null && chestData.prefab!=null)
            {
                Vector3 point=chestData.spawnPosition;
                if(TryFindGround(point,out var ground))point.y=ground.point.y;
                Instantiate(chestData.prefab,point,Quaternion.identity);
            }
            additionalRoster ??= Resources.Load<MonsterSpawnRoster>("MonsterSpawnRoster");
            if (additionalRoster != null)
                foreach (var entry in additionalRoster.Entries)
                    if (entry != null && entry.prefab != null && !monsters.Exists(e => e != null && e.prefab == entry.prefab))
                        monsters.Add(entry);
            PrewarmLegacyEnemies();
            if (player == null)
            {
                var stats = FindAnyObjectByType<PlayerStats>();
                if (stats != null) player = stats.GetComponent<CharacterHealth>();
            }
            if (player != null)
            {
                playerStats = player.GetComponent<PlayerStats>();
                rewardPickups = player.GetComponent<XPGemManager>();
                hordeCards = FindAnyObjectByType<MiningCardSystem>();
                directKillSource = playerStats && MonsterKillCredit.IsPlayerOwned(player.gameObject)
                    ? player.gameObject : null;
            }
            // Loaded progression is the baseline, not a new unlock on every launch.
            lastKnownPlayerLevel = playerStats != null ? playerStats.Level : 1;
            if (unlockNotifier == null) unlockNotifier = FindAnyObjectByType<MiningUnlockNotifier>();
            uiCoordinator = FindAnyObjectByType<UiPanelCoordinator>(FindObjectsInactive.Include);
            if (wallet == null) wallet = FindAnyObjectByType<PlayerWallet>();
            if (inventory == null) inventory = FindAnyObjectByType<MiningItemSystem>();
            if (upgradeSystem == null) upgradeSystem = FindAnyObjectByType<EconomyUpgradeSystem>();
            audioManager = FindAnyObjectByType<MiningAudioManager>();
            if (dayNight == null) dayNight = FindAnyObjectByType<DayNightSystem>();
            lastKnownSpawnDay=SpawnDayNumber;
            BuildDailySchedule();
            started = true;
            InitializeStage();
            StartWorldRestore();

        }
        private void OnEnable()
        {
            activeZones.Add(this);
            // Start runs once; refresh scheduling after re-enabling the zone.
            if (!started) return;
            CheckMonsterUnlocks();
            if (dayNight != null && scheduledDay != dayNight.DayNumber) BuildDailySchedule();
        }
        internal CharacterHealth ResolveSupportKillPlayer(GameObject source)
        {
            if (!source) return null;
            var stats = source.GetComponentInParent<PlayerStats>();
            if (stats && stats.TryGetComponent<CharacterHealth>(out var creditedPlayer)) return creditedPlayer;
            return MonsterKillCredit.IsTowerOwned(source) ? player : null;
        }

        public void GrantRewards(MonsterRewardData data, Vector3 origin, float goldMultiplier = 1,
            float experienceMultiplier = 1, int monsterLevel = 1, CharacterHealth creditedPlayer = null) =>
            GrantRewardsCore(data, origin, goldMultiplier, experienceMultiplier, monsterLevel, creditedPlayer, false);

        internal void GrantRewardsCore(MonsterRewardData data, Vector3 origin, float goldMultiplier,
            float experienceMultiplier, int monsterLevel, CharacterHealth creditedPlayer, bool dropGold,
            float? baseGoldOverride = null, float? baseXpOverride = null, MonsterRewardData resolvedRewards = null, bool shareRewards = true)
        {
            if (data == null) return;
            var rewards = resolvedRewards ?? MonsterLootSettings.RewardsFor(data);
            float xp = Mathf.Max(0f, baseXpOverride ?? (rewards.experience * Mathf.Max(0f, experienceMultiplier)));
            float money = wallet && (!wallet.GameData || wallet.GameData.GoldFromMonsterKills)
                ? Mathf.Max(0f, baseGoldOverride ?? (rewards.gold * Mathf.Max(0f, goldMultiplier) * rewards.GoldMultiplier(monsterLevel))) : 0f;
            float difficultyReward = MonsterRewardMultiplier;
            xp *= difficultyReward;
            money *= difficultyReward;
            if (upgradeSystem != null)
            {
                xp = upgradeSystem.CalculatePlayerExperienceReward(xp);
                money = upgradeSystem.CalculateMonsterMoneyReward(money);
            }
            if (dropGold && playerStats && PlayerHuntMode && Application.isPlaying && (xp > 0f || money > 0f))
            {
                if (shareRewards && CoopRoom.Playing && !CoopRoom.Guest) CoopRoom.Current.Reward(origin, xp, money);
                RewardPickups.DropRewards(origin, ref xp, ref money);
            }
            if (xp > 0f && playerStats != null)
            {
                if (Application.isPlaying && PlayerHuntMode) RewardPickups.Drop(origin, xp);
                else playerStats.AddExperience(xp);
            }
            if (money > 0f && wallet != null &&
                (!dropGold || !playerStats || !RewardPickups.DropPickup(PickupType.Gold, origin, money)))
            {
                float previousMoney = wallet.CurrentMoney;
                wallet.AddMoney(money * (playerStats ? playerStats.GoldGainMultiplier : 1f));
                float awarded = wallet.CurrentMoney - previousMoney;
                if (awarded > 0f && moneyPopupPrefab != null && moneyPopupUiData != null)
                    Instantiate(moneyPopupPrefab).Initialize(awarded, origin, moneyPopupUiData);
            }
            if (!inventory || !inventory.isActiveAndEnabled) return;
            var loot = MonsterLootSettings.DropsFor(data);
            var support = (ReferenceEquals(creditedPlayer, player) || creditedPlayer == player) && playerStats ? playerStats.Support : PlayerSupportUpgrades.For(creditedPlayer);
            int supportLevel = support ? support.Level(SupportUpgradeId.ItemDrop) : 0;
            float noDropProbability = 1f;
            float totalWeight = 0f;
            bool dropped = false;
            if (loot.drops != null)
            {
                foreach (var drop in loot.drops)
                {
                    float probability = ItemDropProbability(drop);
                    if (probability <= 0f) continue;
                    if (supportLevel > 0)
                    {
                        noDropProbability *= 1f - probability;
                        totalWeight += probability;
                    }
                    if (probability < 1f && UnityEngine.Random.value >= probability) continue;
                    SpawnItemDrop(loot, drop, origin);
                    dropped = true;
                }
            }

            if (dropped || supportLevel <= 0) return;
            // Apply the stated percentage points to the chance of at least one item per kill.
            float bonus = .01f + .0025f * (supportLevel - 1);
            if (UnityEngine.Random.value * noDropProbability >= bonus) return;
            if (totalWeight <= 0f)
            {
                loot = MonsterLootSettings.Current ? MonsterLootSettings.Current.shared : null;
                if (!loot || loot.drops == null) return;
                foreach (var drop in loot.drops) totalWeight += ItemDropProbability(drop);
            }

            float roll = UnityEngine.Random.value * totalWeight;
            MonsterItemDrop lastValid = null;
            foreach (var drop in loot.drops)
            {
                float probability = ItemDropProbability(drop);
                if (probability <= 0f) continue;
                lastValid = drop;
                roll -= probability;
                if (roll < 0f) break;
            }
            if (lastValid != null) SpawnItemDrop(loot, lastValid, origin);
        }

        private static float ItemDropProbability(MonsterItemDrop drop) =>
            drop != null && drop.item ? Mathf.Clamp01(drop.chancePercent * .01f) : 0f;

        private void SpawnItemDrop(MonsterRewardData loot, MonsterItemDrop drop, Vector3 origin)
        {
            int min = Mathf.Clamp(drop.minimumAmount, 1, 10000);
            int max = Mathf.Clamp(drop.maximumAmount, min, 10000);
            int count = UnityEngine.Random.Range(min, max + 1);
            MonsterItemPickup.Spawn(loot, drop, count, origin, player, inventory, groundLayers, audioManager);
        }

        private readonly List<MushroomMonster> supportAllies = new();

        internal bool TryReviveSupportAlly(MushroomMonster fallen, CharacterHealth creditedPlayer)
        {
            if (!fallen || fallen.IsSupportAlly || fallen.TryGetComponent<GodBossController>(out _) || !creditedPlayer)
                return false;

            if (!TryRollSupportRevive(creditedPlayer, out int level, out _)) return false;

            var prefab = SupportAllyPrefab(fallen);
            if (!prefab) return false;
            supportAllies.RemoveAll(removeInactiveMonster ??= RemoveInactiveMonster);
            var ally = RentEnemy(prefab, fallen.transform.position, fallen.transform.rotation);
            if (!ally) return false;
            ally.transform.localScale = fallen.transform.localScale;
            ally.InitializeSupportAlly(this, creditedPlayer, fallen, level);
            supportAllies.Add(ally);
            return true;
        }

        private bool TryRollSupportRevive(CharacterHealth creditedPlayer, out int level, out MonsterSpawnSettings.AllySettings tuning)
        {
            tuning = null;
            var support = (ReferenceEquals(creditedPlayer, player) || creditedPlayer == player) && playerStats ? playerStats.Support : PlayerSupportUpgrades.For(creditedPlayer);
            level = support ? support.Level(SupportUpgradeId.ReviveAlly) : 0;
            if (level <= 0) return false;
            tuning = AllyTuning;
            float chance = tuning.reviveChancePercent;
            return chance > 0f && (chance >= 100f || UnityEngine.Random.value * 100f < chance);
        }

        private MushroomMonster SupportAllyPrefab(MushroomMonster fallen)
        {
            if (liveSpecies.TryGetValue(fallen, out var spawned) && spawned.prefab)
                return spawned.prefab;
            var species = fallen.SpeciesData;
            if (!species) return null;

            foreach (var entry in RegularEntries)
                if (MatchesSpecies(entry, species)) return entry.prefab;
            foreach (var entry in monsters)
                if (MatchesSpecies(entry, species)) return entry.prefab;
            if (additionalRoster)
            {
                if (MatchesSpecies(additionalRoster.nightThief, species)) return additionalRoster.nightThief.prefab;
                if (MatchesSpecies(additionalRoster.nightSkullclaw, species)) return additionalRoster.nightSkullclaw.prefab;
                foreach (var entry in additionalRoster.Entries)
                    if (MatchesSpecies(entry, species)) return entry.prefab;
            }
            return null;
        }

        private static bool MatchesSpecies(MonsterSpawnEntry entry, MonsterRewardData species) =>
            entry != null && entry.prefab && entry.prefab.SpeciesData == species;

        private void ClearSupportAllies()
        {
            while (supportAllies.Count > 0)
            {
                int index = supportAllies.Count - 1;
                var ally = supportAllies[index];
                supportAllies.RemoveAt(index);
                if (ally) legacyPool.Return(ally.gameObject);
            }
        }
        private void Update()
        {
            if(restoringWorld || FortuneRun.Rolling)return;
            if (skullDefeated)
            {
                // A completed run stays ended until Play launches a fresh run.
                if (player && (skullVictoryPending || Time.timeScale > 0f) &&
                    !RunCheckpoint.IsRestoring && !MenuSceneHandoff.InTransition)
                {
                    bool animate = skullVictoryPending;
                    skullVictoryPending = false;
                    SkullVictoryPresentation.Show(player, animate);
                }
                return;
            }
            CheckMonsterUnlocks();
            if (!nativeHorde && player && !DebugSpawningPaused) PrepareNativeHorde();
            if (CoopRoom.Guest)
            {
                spawnElapsedSeconds = CoopRoom.Current.Elapsed;
                // The room owns ordinary waves. The local player owns shrine interactions.
                if (!DebugSpawningPaused && !HordeOnly && !StageRunComplete && !SkullCutoffReached &&
                    player && player.Health > 0 && !RuneStation.PlayerUsesRuneTime)
                {
                    if (UsesStageDirector) TickForestShrineSpawns();
                    if (GodShrineWindowOpen) TickGodEncounter();
                }
                return;
            }
            if (alive.Count > 0 && alive.RemoveAll(removeInactiveMonster ??= RemoveInactiveMonster) > 0)
                ForecastChanged?.Invoke();
            if (DebugSpawningPaused) return;
            if (dayNight == null || !dayNight.isActiveAndEnabled) return;
            if(rewardDay!=dayNight.DayNumber||rewardPeriod!=dayNight.CurrentPeriod){rewardDay=dayNight.DayNumber;rewardPeriod=dayNight.CurrentPeriod;periodSpawns=0;periodRewarded=periodHasKill=false;}
            if (scheduledDay != dayNight.DayNumber && (!UsesStageDirector || (!IsOvertime && !StageRunComplete))) BuildDailySchedule();
            if(!player || (player.Health<=0 && !CoopRoom.HasPartner) || RuneStation.PlayerUsesRuneTime)return;
            if (skullBoss) skullRunSeconds += Time.deltaTime;
            if (StageRunComplete && !SkullCutoffReached) return;
            float previousElapsed = spawnElapsedSeconds;
            spawnElapsedSeconds += Time.deltaTime;
            if (PlayerHuntMode && IsOvertime && previousElapsed < CurrentStageDuration)
                OnFinalSwarmStarted?.Invoke();
            if (SkullCutoffReached)
            {
                pendingStageSpawns = 0;
                TickSkullEndgame(Time.deltaTime);
                return;
            }
            if (HordeOnly)
            {
                TickHordeTrial(Time.deltaTime);
                return;
            }
            if (UsesStageDirector) TickDirectorEvents(previousElapsed);
            // Overtime replaces the ordinary waves, not the standalone God shrines.
            if (GodShrineWindowOpen) TickGodEncounter();
            if (PlayerHuntMode && IsOvertime)
            {
                if (IsPreGhostRegularWave)
                    TickTimedSpawns(Time.deltaTime);
                else
                {
                    pendingStageSpawns = surgeRemaining = 0;
                    TickOvertime(Time.deltaTime);
                }
                return;
            }
            if(spawnKills==0){TickTimedSpawns(Time.deltaTime);return;}
            if (requireTreasureChest && (TreasureChest.Active == null || !TreasureChest.Active.IsAlive)) return;
            TickNightThieves();
            if (StagePhase == null) TickNightSkullclaw();
            if(!periodRewarded&&IsPeriodClearForReward){periodRewarded=true;PeriodCleared?.Invoke(lastKillPoint);}
            TickTimedSpawns(Time.deltaTime);
        }

        private int lastKnownSpawnDay=1;
        private void CheckMonsterUnlocks()
        {
            if(playerStats==null)return;
            int level=playerStats.Level,day=SpawnDayNumber,previousLevel=lastKnownPlayerLevel,previousDay=lastKnownSpawnDay;
            if(level==previousLevel&&day==previousDay)return;
            lastKnownPlayerLevel=level;lastKnownSpawnDay=day;
            if(day<previousDay||level<previousLevel){announcedSpecies.Clear();announcedBosses.Clear();return;}
            if(!showUnlockNotifications||unlockNotifier==null)return;
            foreach(var entry in RegularEntries){
                if(entry==null||!entry.prefab||entry.chance<=0)continue;
                string key=string.IsNullOrWhiteSpace(entry.displayName)?entry.prefab.name:entry.displayName;
                string name=MiningLocalization.Text(key,key);int required=entry.RequiredSpawnDay;
                if(!UsesWorldSchedule&&previousDay<required&&day>=required)announcedSpecies.Add(entry.prefab);
                if(UsesStageDirector)continue; // Stage bosses use encounters, not level-based unlocks.
                var boss=entry.prefab.RewardData?entry.prefab.RewardData.boss:null;
                if(boss==null||!boss.enabled||boss.chancePercent<=0||!CanSpawnRegular(entry))continue;
                int bossRequired=Mathf.Max(1,boss.minimumPlayerLevel);
                if((previousLevel<bossRequired&&level>=bossRequired||!UsesWorldSchedule&&previousDay<required&&day>=required&&level>=bossRequired)&&announcedBosses.Add(entry.prefab))
                    unlockNotifier.ShowToast($"Boss unlocked: {name} (Lv. {bossRequired})");
            }
        }

        private static readonly Dictionary<MonsterSpawnRoster, SkullclawNightRoll> skullNights = new();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSkullNightRolls() => skullNights.Clear();
        private float nextSkullRetry;
        private void TickNightSkullclaw()
        {
            var entry = additionalRoster != null ? additionalRoster.nightSkullclaw : null;
            var data = entry?.prefab != null ? entry.prefab.SpeciesData as SkullclawData : null;
            if (data == null || dayNight.CurrentPeriod != MiningTimePeriod.Night ||
                RuneStation.PlayerUsesRuneTime || !CanSpawnSpecies(entry)) return;
            if (Time.time < nextSkullRetry) return;
            nextSkullRetry = Time.time + 1f;
            // Only the first enabled zone owns this special encounter, even with several spawn zones.
            foreach (var zone in FindObjectsByType<MonsterSpawnZone>())
                if (zone.isActiveAndEnabled && zone.additionalRoster?.nightSkullclaw?.prefab != null && zone.GetEntityId().CompareTo(GetEntityId()) < 0)
                return;
            if (dayNight.CurrentPeriodProgress < data.nightStartProgress) return;
            if (!skullNights.TryGetValue(additionalRoster, out var skullNight))
                skullNights.Add(additionalRoster, skullNight = new SkullclawNightRoll());
            if (!skullNight.IsRolledFor(dayNight.DayNumber))
                skullNight.Roll(dayNight.DayNumber, data.nightSpawnChance, UnityEngine.Random.value);
            if (!skullNight.Pending) return;
            if (SpawnOne(entry)) skullNight.MarkSpawned();
        }

        private void TickNightThieves()
        {
            if (additionalRoster == null || additionalRoster.nightThief == null ||
                dayNight.CurrentPeriod != MiningTimePeriod.Night || RuneStation.PlayerUsesRuneTime) return;
            if (thiefDay != dayNight.DayNumber)
            { thiefDay = dayNight.DayNumber; spawnedThieves = 0; nextThiefRetry = 0f; }
            if (spawnedThieves >= additionalRoster.thievesPerNight ||
                dayNight.CurrentPeriodProgress < additionalRoster.nightThiefStartProgress || Time.time < nextThiefRetry) return;
            nextThiefRetry = Time.time + 1f;
            if (SpawnOne(additionalRoster.nightThief)) spawnedThieves++;
        }

        public bool CanSpawnSpecies(MonsterSpawnEntry entry)
        {
            return entry != null && entry.prefab != null && (debugIgnoreSpeciesLevel ||
                SpawnDayNumber >= entry.RequiredSpawnDay);
        }

        private bool CanSpawnRegular(MonsterSpawnEntry entry)
        {
            if (!UsesWorldSchedule) return CanSpawnSpecies(entry);
            return entry?.prefab && spawnElapsedSeconds >= Mathf.Max(0f, entry.firstSpawnSecond);
        }

        private MonsterSpawnEntry RollMonsterEntry()
        {
            float total = 0f;
            foreach (MonsterSpawnEntry entry in RegularEntries)
                if (CanSpawnRegular(entry)) total += Mathf.Max(0f, entry.chance);
            if (total <= 0f) return null;
            float roll = UnityEngine.Random.value * total;
            foreach (MonsterSpawnEntry entry in RegularEntries)
                if (CanSpawnRegular(entry) && entry.chance > 0f && (roll -= entry.chance) <= 0f)
                    return entry;
            return null;
        }

        private void BuildDailySchedule()
        {
            forecast.Clear();waves.Clear();nextWave=0;
            scheduledDay=SpawnDayNumber;
            ForecastChanged?.Invoke();
        }

        private System.Predicate<MushroomMonster> removeInactiveMonster;

        private bool RemoveInactiveMonster(MushroomMonster monster)
        {
            bool remove = monster == null || monster.IsDespawning || monster.Health == null || monster.Health.Health <= 0f;
            if (remove && !ReferenceEquals(monster, null)) liveSpecies.Remove(monster);
            return remove;
        }
        private void SkipCurrentWave()
        {
            SpawnWave wave = waves[nextWave++];
            for (int i = wave.Completed; i < wave.Members.Count; i++) wave.Members[i].Skipped++;
            ForecastChanged?.Invoke();
        }

        public int CalculateDailyMonsterCount(int rolled, int day)
        {
            // Keep the legacy signature; daily quota and simultaneous living limit are separate.
            return Mathf.Max(1,day);
        }
        private void SkipWavesBefore(float progress)
        {
            while (nextWave < waves.Count && waves[nextWave].Progress <= progress) SkipCurrentWave();
        }
        private void OnDisable()
        {
            SkullVictoryPresentation.Dismiss(player);
            activeZones.Remove(this);
            legacyHealthBars?.Dispose();
            legacyHealthBars = null;
            ReleaseSkullVisuals();
            ClearHordeTrial();
            ClearSupportAllies();
            // The spawned monsters are owned by this spawner. Destroy without combat
            // rewards so no invisible Ground enemies survive the world switch.
            ReturnLegacyEnemies();
        }
        public bool DebugSpawnBoss(MushroomMonster prefab)
        {
            if (!Application.isPlaying || prefab == null) return false;
            var entry = monsters.Find(m => m != null && m.prefab == prefab);
            return entry != null && SpawnOne(entry, true);
        }
        private static int? spawnMask;
        private static int SpawnBlockers => spawnMask ??= ~LayerMask.GetMask("Ragdoll");
        private bool SpawnOne(MonsterSpawnEntry entry, bool forceBoss = false, bool overtime = false, bool regular = false,
            StageEnemyVariant variant = StageEnemyVariant.Normal, Vector3? anchor = null, int challengeId = 0, float? surgeAngle = null)
        {
            if (DebugSpawningPaused || HordeOnly || SkullCutoffReached) return false;
            if (alive.Count > 0) alive.RemoveAll(removeInactiveMonster ??= RemoveInactiveMonster);
            if (entry?.prefab == null || LivingCountOnField() >= LivingMonsterLimit ||
                (!overtime && variant == StageEnemyVariant.Normal && !(regular ? CanSpawnRegular(entry) : CanSpawnSpecies(entry))))
                return false;
            MushroomMonster prefab = entry.prefab;
            var bossSettings = prefab.RewardData != null ? prefab.RewardData.boss : null;
            var tuning = MiningGameplayTuning.Current;
            bool ignoreLevel = tuning != null && tuning.IgnoreBossLevel;
            bool force = forceBoss || (tuning != null && tuning.ForceBossSpawns);
            bool boss = !overtime && variant == StageEnemyVariant.Normal && bossSettings != null && (force
                ? bossSettings.CanSpawn(playerStats != null ? playerStats.Level : 1, ignoreLevel)
                : !UsesStageDirector && bossSettings.Roll(playerStats != null ? playerStats.Level : 1, UnityEngine.Random.value, ignoreLevel));
            if (forceBoss && !boss) return false;
            float bossScale = boss ? bossSettings.ScaleMultiplier : 1f;
            var nativeData = NativeSpeciesFor(prefab);
            if (boss && nativeData)
            {
                variant = StageEnemyVariant.EliteBoss;
                bossScale = 1f;
            }
            float variantSize = VariantSize(variant);
            bossScale *= variantSize;
            bool ordinary = regular && PlayerHuntMode && !forceBoss && !overtime &&
                !anchor.HasValue && !surgeAngle.HasValue;
            if ((ordinary || surgeAngle.HasValue) && (!player || (nativeData && !PrepareNativeHorde()))) return false;
            bool refill = overtime && OvertimeSaturatesField;
            int placementAttempts = refill ? 8 : 24;
            for (int attempt = 0; attempt < placementAttempts; attempt++)
            {
                Vector3 position;
                float clusterAngle = 0f;
                if (ordinary)
                    position = OrdinaryClusterCandidate(attempt, out clusterAngle);
                else if (surgeAngle.HasValue)
                    position = SurgeCandidate(surgeAngle.Value, attempt);
                else if (anchor.HasValue)
                {
                    var offset = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(5f, attempt < 12 ? 9f : 16f);
                    position = anchor.Value + new Vector3(offset.x, 0, offset.y);
                }
                else if (!(overtime ? TryGetOvertimeCandidate(out position, refill && attempt >= 4) : TryGetSpawnCandidate(out position,
                    nativeData && nativeHorde && nativeHorde.RecycledSlotsAvailable > 0 && attempt < 12))) return false;
                if (!TryFindGround(position, out RaycastHit ground)) continue;
                if (surgeAngle.HasValue)
                {
                    // A native clamp would move this spawn off the validated ring and ground.
                    if (!IsValidSurgeDistance(ground.point) || (nativeData && nativeHorde.Enemies.WouldShiftSpawn(ground.point))) continue;
                }
                else if (ordinary)
                {
                    // Native storage clamps the position again. Reject such a point rather than
                    // spawning closer to the current player or on a support we did not validate.
                    if (!IsValidOrdinarySpawn(ground.point) ||
                        (nativeData && nativeHorde.Enemies.WouldShiftSpawn(ground.point))) continue;
                }
                else if (overtime ? !IsOffscreen(ground.point) : !anchor.HasValue && !IsValidSpawnDistance(ground.point)) continue;
                if (player != null && (player.transform.position - ground.point).sqrMagnitude <
                    PlayerClearance * PlayerClearance) continue;
                var capsule = prefab.GetComponent<CharacterController>();
                if (capsule == null) continue;
                Vector3 scale = Vector3.Scale(prefab.transform.lossyScale, transform.lossyScale);
                scale *= bossScale;
                float radius = prefab.EnvironmentRadius(capsule) * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                float height = Mathf.Max(radius * 2, prefab.EnvironmentHeight(capsule) * Mathf.Abs(scale.y));
                var grid = WorldNavigationGrid.Instance;
                if (grid && !grid.IsSpawnPlacementClear(ground.point, radius, height)) continue;
                Vector3 bottom = ground.point + Vector3.up * (radius + 0.1f);
                Vector3 top = ground.point + Vector3.up * Mathf.Max(radius + 0.1f, height - radius);
                if (Physics.CheckCapsule(bottom, top, radius, SpawnBlockers, QueryTriggerInteraction.Ignore)) continue;
                bool blocked = false;
                foreach (var other in alive)
                    if (other != null && (other.transform.position - ground.point).sqrMagnitude < minimumSpacing * minimumSpacing)
                        blocked = true;
                if (blocked) continue;
                if (nativeData)
                {
                    if (regular && variant == StageEnemyVariant.Normal && UnityEngine.Random.value < EffectiveEliteChance)
                    {
                        float eliteRadius = radius * EliteSize;
                        float eliteHeight = height * EliteSize;
                        if ((!grid || grid.IsSpawnPlacementClear(ground.point, eliteRadius, eliteHeight)) &&
                            !Physics.CheckCapsule(ground.point + Vector3.up * (eliteRadius + .1f),
                                ground.point + Vector3.up * Mathf.Max(eliteRadius + .1f, eliteHeight - eliteRadius),
                                eliteRadius, SpawnBlockers, QueryTriggerInteraction.Ignore))
                            variant = StageEnemyVariant.Elite;
                    }
                    bool spawned = SpawnNativeRegular(entry, nativeData, ground.point, variant, overtime,
                        challengeId: challengeId);
                    if (ordinary && spawned) ordinaryClusterAngle = clusterAngle;
                    return spawned;
                }
                var instance = RentEnemy(prefab, ground.point,
                    Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0));
                if (!instance) return false;
                var ghost = GhostTuning;
                var tier = overtime ? ghost.TierAt(spawnElapsedSeconds / 60f) : GhostTier.White;
                instance.Initialize(this, player, boss, baseHealth: overtime && instance.IsOvertimeGhost ? ghost.BaseHealthFor(tier) : null);
                if (overtime)
                {
                    float minutes = OvertimeMinutes;
                    instance.SetGhostTier(tier);
                    instance.ApplyEncounterModifiers(1, Difficulty * instance.GhostTierDamage *
                        (1 + minutes * spawnSettings.overtimeDamagePercentPerMinute * .01f),
                        Difficulty * (1 + minutes * spawnSettings.overtimeHealthPercentPerMinute * .01f));
                    if (instance.IsOvertimeGhost) instance.transform.position += Vector3.up * ghost.hoverHeight;
                }
                if (UsesStageDirector && !overtime)
                    instance.ApplyEncounterModifiers(variantSize, Difficulty * VariantStats(variant),
                        StageHealthMultiplier * VariantStats(variant) * (variant == StageEnemyVariant.Challenge ? 2.5f : 1f));
                instance.SetDirectorVariant(variant, challengeId);
                instance.ApplyOrdinaryDefense();
                alive.Add(instance);
                periodSpawns++;
                liveSpecies[instance] = entry;
                if (ordinary) ordinaryClusterAngle = clusterAngle;
                GameData.Player.Script.SurvivorMonsterDiscovery.Announce(instance, entry, boss || variant is StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss);
                ForecastChanged?.Invoke();
                return true;
            }
            return false;
        }

        private bool TryFindGround(Vector3 position, out RaycastHit ground)
        {
            var grid=WorldNavigationGrid.Instance;
            if (grid && grid.IsPortalSpawnExcluded(position)) { ground = default; return false; }
            // All spawn routes, including God's summons, must stay inside the playable navigation area.
            if(PlayerHuntMode && grid && grid.HasBaked){
                if(!grid.TryGetGroundPoint(position,out var support)){ground=default;return false;}
                // Probe from the sampled elevation, not the player's height (raised platforms).
                position.y=support.y;
            }
            // Use authored ground colliders; actors and steep surfaces cannot support a spawn.
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 30f,
                Vector3.down, groundHits, 60f, groundLayers.value | 1,
                QueryTriggerInteraction.Ignore);
            int best = -1;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                Collider surface = hit.collider;
                if (surface == null || !WorldNavigationGrid.IsLevelSupport(surface) || hit.normal.y < 0.7f ||
                    surface.GetComponentInParent<CharacterHealth>() != null ||
                    surface is CharacterController) continue;

                if (best >= 0 && hit.distance >= closest) continue;
                best = i;
                closest = hit.distance;
            }
            ground = best >= 0 ? groundHits[best] : default;
            return best >= 0;
        }

        private static int LivingCountOnField()
        {
            int count = 0;
            // Spawn-time only; multiple enabled spawners share the same hard field cap.
            foreach (var zone in activeZones)
            {
                if (!zone) continue;
                count += zone.nativeHorde ? zone.nativeHorde.HostileCount : 0;
                foreach (var bridge in zone.horde)
                    if (bridge && bridge.Health && bridge.Health.Health > 0f) count++;
                if (zone.godBoss && zone.godBoss.Health && zone.godBoss.Health.Health > 0f) count++;
                foreach (var foe in zone.shrineFoes)
                    if (foe && foe.Health && foe.Health.Health > 0f) count++;
                count += zone.portalGodBosses.Count;
                foreach (var monster in zone.alive)
                    if (monster != null && !monster.IsDespawning && monster.Health != null && monster.Health.Health > 0f)
                        count++;
            }
            return count;
        }
    

public static void ResetLoadedEncounters()
        {
            skullNights.Clear();
            foreach (var zone in FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include))
            {
                if (zone.started) zone.ResetEncounter();
                else zone.scheduledDay = -1;
            }
        }


public void ResetEncounter()
        {
            ResetSkullEndgame();
            ClearHordeTrial(dispose: false);
            ClearSupportAllies();
            pendingStageSpawns=surgeRemaining=0;spawnElapsedSeconds=0;spawnCredit=0;overtimeCredit=0;nextTimedRetry=0;spawnKills=0;initialMonsterSpawned=false;
            lastKnownSpawnDay=SpawnDayNumber;
            ResetGodEncounter();
            ResetForestShrines();
            // Reset can return to the same day: day-number comparison alone misses it.
            ReturnLegacyEnemies();
            announcedSpecies.Clear();
            announcedBosses.Clear();
            thiefDay = -1; spawnedThieves = 0; nextThiefRetry = 0f;
            rewardDay = -1; periodSpawns = 0; periodRewarded = periodHasKill = false; nextSkullRetry = 0f;
            lastKnownPlayerLevel = playerStats != null ? playerStats.Level : 1;
            BuildDailySchedule();
        }
}
}
