using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using MiningSimulator.Ores;
namespace GameData.Player.Script
{
    [DisallowMultipleComponent]
    public sealed partial class SurvivorDailyLoot : MonoBehaviour
    {
        public SurvivorLootData data;
        private DayNightSystem clock;
        private MiningCardSystem cards;
        private SurvivorAbilityLoot abilityLoot;
        private PlayerWallet wallet;
        private bool opening;
        private int interactionFrame = -1;
        private MapFeaturePopulator mapFeatures;
        private float retryAt;
        private int startupSlot;
        private bool saveBlocked;
        private const string Key="Survivor.DailyLoot.v1";
        [Serializable] private sealed class BoxProgress {public Shipment shipment;public bool shiny,collected,bonus;public SurvivorLootBox.SavedBox runtime;}
        [Serializable] private sealed class Progress {
            public int phoneCalls, phoneSeed;
            public List<Vector3> phoneSpots;
            public bool courierReward;public float courierCooldown;public int courierOrderSize,courierUnitCents;public int version=5,day=-1,rerollsUsed,paidOpenCount,pendingSupportReward,queuedFreeRewards;public uint supportBanishMask;public bool shiny,collected,exhaustionRolled;public Vector3 origin;public float layoutAngle;public List<BoxProgress> boxes=new();public List<SurvivorUpgradeId> chestBanishes=new();}
        private Progress progress=new();
        internal IReadOnlyList<SurvivorUpgradeId> ChestBanishes => progress.chestBanishes;
        internal void BanishChestAbility(SurvivorUpgradeId id)
        {
            progress.chestBanishes ??= new List<SurvivorUpgradeId>();
            if (progress.chestBanishes.Contains(id)) return;
            progress.chestBanishes.Add(id);
            Save();
        }
        private readonly RaycastHit[] groundHits=new RaycastHit[32];
        private readonly Collider[] obstacles=new Collider[32];
        private readonly List<Vector3> placementPath = new();
        private readonly List<Vector3> lootPositions = new();
        internal int RerollsRemaining => data && !saveBlocked ? Mathf.Max(0, data.rerollsPerRun - progress.rerollsUsed) : 0;
        internal bool SpendReroll()
        {
            if (RerollsRemaining == 0) return false;
            progress.rerollsUsed++;
            Save();
            return true;
        }
        private readonly List<SurvivorLootBox> boxes=new();
        public IReadOnlyList<SurvivorLootBox> CurrentBoxes=>boxes;
        internal int TotalBoxCount => progress.boxes.Count;
        internal int CollectedBoxCount
        {
            get
            {
                int count = 0;
                foreach (var box in progress.boxes) if (box.collected) count++;
                return count;
            }
        }
        public SurvivorLootBox CurrentBox {get {foreach(var box in boxes)if(box && !box.ChestOpened)return box;return null;}}
        public int SpawnedDay=>progress.day;
        public bool CollectedToday {get {if(progress.day<0)return false;foreach(var box in progress.boxes)if(!box.collected)return false;return true;}}
        public int BoxesSpawned{get;private set;}
        private void Awake()
        {
            clock = GetComponent<DayNightSystem>();
            if (!clock) clock = FindAnyObjectByType<DayNightSystem>();
            cards = FindAnyObjectByType<MiningCardSystem>();
            Load();
        }

        private void Start()
        {
            phoneData = Resources.Load<KitePhoneBoothData>("KitePhone/Kite Phone Booth");
            mapFeatures = FindAnyObjectByType<MapFeaturePopulator>();
            wallet = cards && cards.Player ? cards.Player.GetComponent<PlayerWallet>() : null;
            if (!wallet) wallet = FindAnyObjectByType<PlayerWallet>();
            SurvivorChestRewardPanel.Warm();
            abilityLoot = SurvivorAbilityLoot.Attach(this);
            if (Time.timeScale > 0f) RefreshMorning();
        }
        private bool freeRewardNeedsSave;
        private void Update()
        {
            if (UpdateCourierOffer()) return;
            if (!saveBlocked && Time.timeScale > 0f && Time.time >= retryAt &&
                (progress.version < 4 || !CollectedToday || !progress.exhaustionRolled)) RefreshMorning();

            if (Time.timeScale <= 0f) return;
            if (!HasPendingSupportReward && progress.queuedFreeRewards == 0) TickCourier();
            if (kite) PlacePhones();
            if (progress.queuedFreeRewards > 0 && TryPrepareFreeSupportReward(1))
                progress.queuedFreeRewards--;
            if (HasPendingSupportReward)
            {
                CommitFreeSupportPickup();
                if (!CoopRoom.Playing) SurvivorChestRewardPanel.ShowPending(this);
                return;
            }
            var keyboard = Keyboard.current;
            if (abilityLoot) abilityLoot.CollectNearby();
            if (keyboard?.qKey.wasPressedThisFrame == true && cards && cards.CanOpenStoredAbility &&
                cards.OpenQueued(true)) return;

            if (interactionFrame == Time.frameCount || keyboard?.eKey.wasPressedThisFrame != true) return;
            var target = NearbyChest();
            if (!target)
            {
                if (ClaimsNearbyFreeChest) return;
                if (NearbyPhone()) OpenPhone();
                else if (CanTalkToCourier) OpenCourierOffer();
                return;
            }
            interactionFrame = Time.frameCount;
            if (CoopRoom.Playing) TryOpen(target);
            else SurvivorChestRewardPanel.Show(this, target);
        }

        internal float NextGoldPrice => data ? PaidChestGoldPrice(data, progress.paidOpenCount) : 0f;

        internal static float PaidChestGoldPrice(SurvivorLootData data, int paidOpenCount)
        {
            int increases = Mathf.Clamp(paidOpenCount, 0, 51);
            // The first chest has the base price; the fifth uses the fourth increase.
            int early = Mathf.Min(increases, Mathf.Max(1, data.earlyChestCount) - 1);
            double gold = Mathf.Max(0f, data.startingChestGoldPrice) *
                Math.Pow(1d + Mathf.Max(0f, data.earlyChestPriceIncreasePercent) * .01d, early) *
                Math.Pow(1d + Mathf.Max(0f, data.lateChestPriceIncreasePercent) * .01d, increases - early);
            return (float)Math.Round(gold, 2, MidpointRounding.AwayFromZero);
        }

        internal string PriceLabel => MiningMoneyFormatter.Format(NextGoldPrice);
        internal bool CanAffordNext => data && wallet && wallet.CurrentMoney >= NextGoldPrice;
        internal PlayerStats RewardPlayer => cards ? cards.Player : null;
        internal bool HasSupportChestReward => RewardPlayer && RewardPlayer.Support &&
            RewardPlayer.Support.HasChestReward(progress.supportBanishMask);
        internal bool TryGrantLanternReward(PlayerSupportUpgrades upgrades, string pillarKey)
        {
            return !saveBlocked && !HasPendingSupportReward && cards && cards.CanCollect &&
                RewardPlayer && upgrades && !upgrades.HasClaimedPillar(pillarKey) &&
                upgrades.TryRollReward(1.5f + Mathf.Max(0f, RewardPlayer.LuckBonus), progress.supportBanishMask, out var reward) &&
                upgrades.TryGrantReward(reward, pillarKey);
        }

        private bool CanPrepareFreeSupportReward => isActiveAndEnabled && Time.timeScale > 0f &&
            !HasPendingSupportReward && !saveBlocked && cards && cards.CanCollect && RewardPlayer && RewardPlayer.Support &&
            RewardPlayer.Support.CanReceiveReward;

        internal bool TryPrepareFreeSupportReward(int rewards)
        {
            if (!CanPrepareFreeSupportReward ||
                !RewardPlayer.Support.TryRollReward(1.5f + Mathf.Max(0f, RewardPlayer.LuckBonus), progress.supportBanishMask, out var reward))
                return false;
            progress.pendingSupportReward = (int)reward + 1;
            progress.queuedFreeRewards = (int)Math.Min(int.MaxValue, (long)progress.queuedFreeRewards + Mathf.Max(0, rewards - 1));
            freeRewardNeedsSave = true;
            return true;
        }

        internal void CommitFreeSupportPickup()
        {
            // Resolve only after the pickup has left the world, including courier deliveries.
            if (CoopRoom.Playing && HasPendingSupportReward)
            {
                interactionFrame = Time.frameCount;
                if (TryResolveSupportReward(false)) freeRewardNeedsSave = false;
            }
            if (!freeRewardNeedsSave) return;
            freeRewardNeedsSave = false;
            Save();
            // Keep the removed world chest and the pending reward in the same save snapshot.
            GameSaveHost.RequestCheckpoint();
        }

        internal bool AutoRollCourier => progress.courierReward && HasPendingSupportReward;
        internal bool HasPendingSupportReward => progress.pendingSupportReward > 0;
        internal SupportUpgradeId PendingSupportReward => (SupportUpgradeId)(progress.pendingSupportReward - 1);
        internal int SupportBanishesRemaining => data ? Mathf.Max(0, data.supportBanishesPerRun -
            Unity.Mathematics.math.countbits(progress.supportBanishMask)) : 0;
        internal bool ClaimsPaidChestInteract => interactionFrame == Time.frameCount || NearbyChest();
        internal bool ClaimsInteract => ClaimsPaidChestInteract || CanTalkToCourier || ClaimsNearbyFreeChest || NearbyPhone();
        private bool ClaimsNearbyFreeChest =>
            (TryGetOpenableFreeChests(out var gems) && gems.HasNearbyFreeChest);

        internal Transform NearbyFreeChestVisual() =>
            TryGetOpenableFreeChests(out var gems) ? gems.NearbyFreeChestVisual() : null;

        private bool TryGetOpenableFreeChests(out XPGemManager gems)
        {
            gems = null;
            return CanPrepareFreeSupportReward && HasSupportChestReward && RewardPlayer.TryGetComponent(out gems);
        }

        internal SurvivorLootBox NearbyChest()
        {
            if (Time.timeScale <= 0f || saveBlocked || !data || !cards || !cards.Player || !cards.CanCollect || RunCheckpoint.IsRestoring) return null;
            Vector3 point = cards.Player.transform.position;
            float best = data.pickupRadius * data.pickupRadius;
            SurvivorLootBox nearest = null;
            foreach (var box in boxes)
            {
                if (!box || !box.ReadyToOpen) continue;
                float distance = (point - box.transform.position).sqrMagnitude;
                if (distance > best) continue;
                nearest = box;
                best = distance;
            }
            return nearest;
        }

        private int displayedChestPriceIndex = -1;
        private SurvivorLootData displayedLootData;
        private string displayedLanguage, displayedPrice;

        internal string WorldPriceText(SurvivorLootBox chest)
        {
            if (!HasSupportChestReward)
                return MiningLocalization.Text("Maxed", "Đã tối đa");
            if (chest.Prepaid) return MiningLocalization.TextKey("SURVIVOR_CHEST_VIEW_PROMPT", "[E]  View chest");
            string language = MiningLocalization.CurrentLanguageName;
            if (displayedChestPriceIndex != progress.paidOpenCount || displayedLanguage != language || displayedLootData != data)
            {
                displayedChestPriceIndex = progress.paidOpenCount;
                displayedLanguage = language;
                displayedLootData = data;
                displayedPrice = "[E] " + PriceLabel + " " + MiningLocalization.Text("gold", "vàng");
            }
            return displayedPrice;
        }
        private void Load()
        {
            string json = GameSave.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return;

            try
            {
                var saved = JsonUtility.FromJson<Progress>(json);
                if (saved == null || saved.version < 1 || saved.version > 5 || saved.day < -1 ||
                    (saved.version == 1 && saved.day < 0))
                {
                    saveBlocked = true;
                    return;
                }
                if (saved.version == 1)
                {
                    saved.boxes = new List<BoxProgress> { new() { shiny = saved.shiny, collected = saved.collected } };
                    saved.version = 2;
                }
                if (saved.pendingSupportReward < 0 || saved.pendingSupportReward > PlayerSupportUpgrades.SaveSlotCount ||
                    saved.boxes == null || saved.boxes.Count > 51 || saved.boxes.Exists(box => box == null) ||
                    (saved.boxes.Count == 51 && (!saved.exhaustionRolled || !saved.boxes[50].bonus)))
                {
                    saveBlocked = true;
                    return;
                }
                saved.queuedFreeRewards = Mathf.Max(0, saved.queuedFreeRewards);
                if (saved.pendingSupportReward > 0 &&
                    PlayerSupportUpgrades.Find((SupportUpgradeId)(saved.pendingSupportReward - 1)) == null)
                {
                    saved.pendingSupportReward = 0;
                    if (saved.queuedFreeRewards < int.MaxValue) saved.queuedFreeRewards++;
                }
                progress = saved;
            }
            catch (ArgumentException)
            {
                saveBlocked = true;
            }
        }

        private void Save()
        {
            GameSave.SetString(Key, JsonUtility.ToJson(progress));
            GameSave.Save();
        }
        private void ClearBoxes()
        {
            foreach (var box in boxes) if (box) { box.gameObject.SetActive(false); Destroy(box.gameObject); }
            boxes.Clear();
        }
        public void ResetProgress(){ResetCourier();GameSave.DeleteKey(Key);progress=new();saveBlocked=false;ClearBoxes();retryAt=0;}
        public bool RefreshMorning() => RefreshMorning(false);

        internal bool PrepareStartupStep()
        {
            if (!isActiveAndEnabled || saveBlocked || !data || !data.prefab || !clock || !cards || !cards.Player)
                return true;
            RefreshMorning(true);
            return startupSlot >= progress.boxes.Count;
        }

        private bool RefreshMorning(bool preparingStartup)
        {
            if (RunCheckpoint.IsRestoring || (!preparingStartup && Time.timeScale <= 0f)) return false;
            retryAt = Time.time + 2;
            if (saveBlocked || !data || !data.prefab || !clock || !cards || !cards.Player) return false;

            var rule = mapFeatures ? mapFeatures.LootRule : null;
            if (rule && !mapFeatures.PopulationReady) return false;
            int desiredCount = Mathf.Clamp(mapFeatures?.InteractableSettings?.woodenChests ??
                (rule ? rule.spawnCount : data.startingBoxCount), 0, 50);
            bool initializing = progress.day < 0 || progress.version < 3;
            if (initializing)
            {
                if (progress.day < 0) progress.day = clock.DayNumber;
                while (progress.boxes.Count < desiredCount)
                    progress.boxes.Add(new BoxProgress { shiny = UnityEngine.Random.value < data.shinyChancePercent * .01f });
                progress.version = 3;
            }

            bool assignLayout = initializing || progress.version < 4;
            if (assignLayout)
            {
                progress.origin = cards.Player.transform.position;
                progress.layoutAngle = UnityEngine.Random.Range(0f, 360f);
                progress.version = 4;
            }

            bool hasBonusBox = progress.boxes.Count > 0 && progress.boxes[^1].bonus;
            int baseCount = progress.boxes.Count - (hasBonusBox ? 1 : 0);
            bool countUpdated = false;
            while (baseCount < desiredCount)
            {
                int insertAt = hasBonusBox ? progress.boxes.Count - 1 : progress.boxes.Count;
                progress.boxes.Insert(insertAt, new BoxProgress
                {
                    shiny = UnityEngine.Random.value < data.shinyChancePercent * .01f
                });
                baseCount++;
                countUpdated = true;
            }
            bool exhaustionUpdated = RollExhaustionBonus();
            bool versionUpdated = progress.version < 5;
            progress.version = 5;
            bool saveNeeded = assignLayout || countUpdated || exhaustionUpdated || versionUpdated;
            while (boxes.Count < progress.boxes.Count) boxes.Add(null);
            bool spawned = false;
            var terrain = rule ? mapFeatures.Arena : null;
            Vector3 densityOrigin = terrain?.Center ?? progress.origin;
            bool capturedPositions = false;
            int first = preparingStartup ? startupSlot : 0;
            int end = preparingStartup ? Mathf.Min(first + 1, progress.boxes.Count) : progress.boxes.Count;
            for (int i = first; i < end; i++)
            {
                if (preparingStartup) startupSlot = i + 1;
                var record = progress.boxes[i];
                if (boxes[i]) continue;
                if (record.collected) continue;
                if (!capturedPositions)
                {
                    lootPositions.Clear();
                    if (mapFeatures) mapFeatures.CaptureLootPositions(lootPositions);
                    else foreach (var box in boxes) if (box) lootPositions.Add(box.transform.position);
                    capturedPositions = true;
                }
                Vector3 point;
                bool correctSavedPosition = false;
                if (record.runtime != null)
                {
                    point = record.runtime.falling ? record.runtime.landing : record.runtime.position;
                    Vector3 savedPosition = point;
                    if (terrain != null && record.shipment != Shipment.Delivered)
                    {
                        var grid = WorldNavigationGrid.Instance;
                        bool validGround = terrain.TryGetFlatSupport(point, rule.clearance, out point, out _) &&
                            (terrain is not TerrainGenerator island || (island.IsOnConnectedGround(point) &&
                                (!grid || grid.IsCapsulePlacementClear(point, rule.clearance, 1.25f))));
                        if (!validGround || !HasPlacementClearance(point, densityOrigin, rule.spacing))
                        {
                            if (TryFindPosition(i, densityOrigin, out var replacement)) point = replacement;
                            else continue;
                        }
                    }
                    correctSavedPosition = record.runtime.falling || (savedPosition - point).sqrMagnitude > .000001f;
                }
                else if (CoopRoom.Guest && !record.bonus)
                {
                    if (!CoopRoom.Current.TryChest(i, out point, out record.shiny)) continue;
                }
                else if (!TryFindPosition(i, densityOrigin, out point))
                    continue;

                if (CoopRoom.Playing && !CoopRoom.Guest && !record.bonus)
                    CoopRoom.Current.ShareChest(i, point, record.shiny);
                SpawnBox(i, point);
                lootPositions.Add(point);
                if (terrain != null)
                    boxes[i].transform.position = point;
                if (record.runtime == null || correctSavedPosition)
                {
                    record.runtime = boxes[i].CaptureRuntime();
                    saveNeeded = true;
                }
                spawned = true;
            }
            if (saveNeeded) Save();
            return spawned;
        }

        private void SpawnBox(int index, Vector3 point)
        {
            var record = progress.boxes[index];
            var rule = mapFeatures ? mapFeatures.LootRule : null;
            var go = Instantiate(rule ? rule.prefab : data.prefab, point,
                Quaternion.Euler(0, UnityEngine.Random.Range(0, 360), 0), transform);
            if (!go.TryGetComponent(out SurvivorLootBox box)) box = go.AddComponent<SurvivorLootBox>();
            boxes[index] = box;

            box.Configure(this, record.shiny);
            box.Shipping = record.shipment;
            if (record.runtime != null) box.RestoreRuntime(record.runtime);
            WorldActorVisibility.Attach(go);
            BoxesSpawned++;
        }

        private bool HasPlacementClearance(Vector3 point, Vector3 densityOrigin, float spacing) =>
            mapFeatures
                ? mapFeatures.FitsInteractablePlacement(lootPositions, point, densityOrigin, spacing)
                : MapFeaturePopulator.HasLootClearance(lootPositions, point, spacing);

        private bool TryFindPosition(int index, Vector3 densityOrigin, out Vector3 position)
        {
            position = default;
            bool bonus = progress.boxes[index].bonus;
            int boxCount = progress.boxes.Count - (progress.boxes.Count != 0 && progress.boxes[^1].bonus ? 1 : 0);
            if (bonus) boxCount = progress.boxes.Count;
            Vector3 origin = progress.origin;
            var grid = WorldNavigationGrid.Instance;
            if (grid && !grid.HasBaked) return false;
            int near = Mathf.Clamp(data.nearBoxCount, 0, boxCount);
            int mid = Mathf.Clamp(data.midBoxCount, 0, boxCount - near);
            bool isNear = index < near;
            bool isFar = index >= near + mid;
            int sector = isNear ? index : isFar ? index - near - mid : index - near;
            int sectors = isNear ? near : isFar ? boxCount - near - mid : mid;
            float min = Mathf.Max(1, isNear ? data.minimumDistance : isFar ? data.farMinimumDistance : data.midMinimumDistance);
            float max = Mathf.Max(min, isNear ? data.maximumDistance : isFar ? data.farMaximumDistance : data.midMaximumDistance);
            var rule = mapFeatures ? mapFeatures.LootRule : null;
            if (rule)
            {
                var terrain = mapFeatures.Arena;
                int tier = rule.minTier + (rule.maxTier - rule.minTier + 1) * index / boxCount;
                Vector3 reachableFrom = bonus ? cards.Player.transform.position : origin;
                int pathAttempts = 0;
                bool Fits(Vector3 p) => HasPlacementClearance(p, densityOrigin, rule.spacing) &&
                    (!grid || (!grid.IsPortalSpawnExcluded(p, rule.clearance) &&
                        grid.IsCapsulePlacementClear(p, rule.clearance, 1.25f))) &&
                    (terrain is TerrainGenerator island ? island.IsOnConnectedGround(p) :
                        !grid || (pathAttempts < 24 && CheckPath(p)));

                bool CheckPath(Vector3 p)
                {
                    pathAttempts++;
                    return grid.TryFindPath(reachableFrom, p, placementPath);
                }

                bool FitsBand(Vector3 p)
                {
                    float distance = Vector3.ProjectOnPlane(p - origin, Vector3.up).sqrMagnitude;
                    return distance >= min * min && distance <= max * max && Fits(p);
                }

                if (!bonus && terrain is TerrainGenerator native && native.TryGetLootSpawn(index, out var authoredPoint) &&
                    FitsBand(authoredPoint))
                {
                    position = authoredPoint;
                    return true;
                }
                if (bonus)
                    return terrain.TryGetFlatSpot(0, terrain.MaxTier, rule.clearance, rule.spacing, Fits, out position, out _);
                if (terrain.TryGetFlatSpot(tier, tier, rule.clearance, rule.spacing, FitsBand, out position, out _) ||
                    terrain.TryGetFlatSpot(rule.minTier, rule.maxTier, rule.clearance, rule.spacing, FitsBand, out position, out _))
                    return true;
                pathAttempts = 0;
                return terrain.TryGetFlatSpot(0, terrain.MaxTier, rule.clearance, rule.spacing,
                    p => Vector3.ProjectOnPlane(p - origin, Vector3.up).sqrMagnitude >= 36f && Fits(p),
                    out position, out _);
            }

            for (int attempt = 0; attempt < 48; attempt++)
            {
                float sectorOffset = isNear ? 0f : isFar ? .25f : .5f;
                float angle = (progress.layoutAngle + 360f * (sector + sectorOffset +
                    UnityEngine.Random.Range(-.42f, .42f)) / sectors) * Mathf.Deg2Rad;
                Vector3 direction = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                float radius = Mathf.Sqrt(UnityEngine.Random.Range(min * min, max * max));
                if (isFar && grid && attempt < 24)
                {
                    Bounds bounds = grid.AreaBounds;
                    float edgeX = ((direction.x > 0 ? bounds.max.x : bounds.min.x) - origin.x) / direction.x;
                    float edgeZ = ((direction.z > 0 ? bounds.max.z : bounds.min.z) - origin.z) / direction.z;
                    float edge = Mathf.Min(edgeX, edgeZ);
                    float preferred = edge * Mathf.Min(.97f, Mathf.Clamp01(data.farEdgeFraction) + UnityEngine.Random.Range(-.05f, .05f));
                    radius = Mathf.Clamp(preferred, min, max);
                }
                Vector3 candidate = origin + direction * radius;
                if (grid && !grid.TryGetGroundPoint(candidate, out candidate)) continue;
                bool nav=NavMesh.SamplePosition(candidate,out var walkable,1.25f,NavMesh.AllAreas);if(nav)candidate=walkable.position;
                float distance=Vector3.ProjectOnPlane(candidate-origin,Vector3.up).magnitude;if(distance<min||distance>max)continue;
                if (!HasPlacementClearance(candidate, densityOrigin, 0f)) continue;
                int count=Physics.RaycastNonAlloc(candidate+Vector3.up*8,Vector3.down,groundHits,40,data.groundLayers,QueryTriggerInteraction.Ignore);
                bool found=false;float top=float.NegativeInfinity;
                for(int i=0;i<count;i++){var hit=groundHits[i];if(hit.normal.y<.7f||hit.collider.GetComponentInParent<CharacterHealth>()||hit.collider.GetComponentInParent<SurvivorLootBox>())continue;if(nav&&Mathf.Abs(hit.point.y-candidate.y)>1.5f)continue;if(hit.point.y>top){top=hit.point.y;position=hit.point;found=true;}}
                if(!found)continue;
                int occupied=Physics.OverlapBoxNonAlloc(position+Vector3.up*.48f,new Vector3(.58f,.40f,.58f),obstacles,Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
                bool blocked=occupied>=obstacles.Length;
                for(int i=0;i<occupied&&!blocked;i++)if(obstacles[i]&&obstacles[i].bounds.max.y>position.y+.12f)blocked=true;
                foreach(var box in boxes)if(box&&(box.transform.position-position).sqrMagnitude<2.25f)blocked=true;
                if (blocked) continue;
                if (grid && (Mathf.Abs(position.y - candidate.y) > .6f ||
                    !(grid.ProceduralIsland ? grid.ProceduralIsland.IsOnConnectedGround(position) :
                        grid.TryFindPath(origin, position, placementPath)))) continue;
                position += Vector3.up * .04f;
                return true;
            }
            return false;
        }

        private bool RollExhaustionBonus()
        {
            if (HasPendingSupportReward || progress.exhaustionRolled || !CollectedToday) return false;
            progress.exhaustionRolled = true;
            if (progress.boxes.Count == 0) return true;
            int level = PlayerSupportUpgrades.For(cards.Player)?.Level(SupportUpgradeId.ExtraLootBox) ?? 0;
            if (level > 0 && UnityEngine.Random.value < (.05f + .00025f * (level - 1)))
                progress.boxes.Add(new BoxProgress { bonus = true, shiny = UnityEngine.Random.value < data.shinyChancePercent * .01f });
            return true;
        }

        public bool TryOpen(SurvivorLootBox box) =>
            Time.timeScale > 0f && cards && cards.CanCollect && TryPurchase(box, false, out _);

        internal bool TryOpenFromPanel(SurvivorLootBox box, RectTransform panel, out SupportUpgradeId reward)
        {
            reward = default;
            var coordinator = FindAnyObjectByType<UiPanelCoordinator>();
            return coordinator && coordinator.isActiveAndEnabled && !coordinator.IsMainMenuOpen &&
                coordinator.IsOpenPanel(panel) && TryPurchase(box, true, out reward);
        }

        internal bool TryResolveSupportReward(bool banish)
        {
            if (!HasPendingSupportReward || saveBlocked || !RewardPlayer || !RewardPlayer.Support ||
                !RewardPlayer.Support.CanReceiveReward) return false;
            var id = PendingSupportReward;
            if (banish && SupportBanishesRemaining == 0) return false;

            // Consume the pending offer before notifying listeners that could re-enter this method.
            progress.pendingSupportReward = 0;
            progress.courierReward = false;
            if (banish)
                progress.supportBanishMask |= 1u << (int)id;
            else if (!RewardPlayer.Support.TryGrantReward(id))
            {
                progress.pendingSupportReward = (int)id + 1;
                return false;
            }

            RollExhaustionBonus();
            Save();
            GameSaveHost.RequestCheckpoint();
            return true;
        }

        private bool TryPurchase(SurvivorLootBox box, bool deferReward, out SupportUpgradeId reward)
        {
            reward = default;
            int index = boxes.IndexOf(box);
            if (opening || HasPendingSupportReward || !box || !box.ReadyToOpen || index < 0 || index >= progress.boxes.Count ||
                progress.boxes[index].collected || !cards || !cards.Player || !data ||
                !cards.Player.TryGetComponent<CharacterHealth>(out var health) || health.Health <= 0 ||
                !wallet || saveBlocked || GameSave.SuppressWrites || !GameSave.Store.Writable || RunCheckpoint.IsRestoring)
                return false;
            if (!box.Prepaid && (cards.Player.transform.position - box.transform.position).sqrMagnitude > data.pickupRadius * data.pickupRadius)
                return false;

            opening = true;
            try
            {
                float boost = box.Shiny ? 1f + Mathf.Max(0, data.shinyRarityBonusPercent) * .01f : 1f;
                var upgrades = PlayerSupportUpgrades.For(cards.Player);
                if (!upgrades || (!box.Prepaid && !CanAffordNext) ||
                    !upgrades.TryRollReward(boost + Mathf.Max(0f, cards.Player.LuckBonus), progress.supportBanishMask, out reward) ||
                    (!box.Prepaid && !wallet.TrySpend(NextGoldPrice))) return false;

                progress.pendingSupportReward = (int)reward + 1;
                progress.boxes[index].collected = true;
                progress.paidOpenCount++;
                box.MarkChestOpened();
                if (!deferReward) return TryResolveSupportReward(false);
                Save();
                MonsterSpawnZone.CaptureWorldsIfDue(force: true);
                return true;
            }
            finally { opening = false; }
        }
    }
}
