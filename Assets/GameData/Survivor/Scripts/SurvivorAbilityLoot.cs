using System;
using System.Collections.Generic;
using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [DisallowMultipleComponent]
    public sealed class SurvivorAbilityLoot : MonoBehaviour
    {
        private const string SaveKey = "Survivor.AbilityLoot.v1";
        private const int MaxBoxes = 50;
        private const float Clearance = .75f;
        private float Spacing => features.LootSpacing;
        private int DesiredBoxCount => Mathf.Clamp(features.InteractableSettings?.abilityLootBoxes ??
            woodLoot.data.startingAbilityBoxCount, 0, MaxBoxes);
        private const int PathChecksPerSearch = 16;

        [Serializable]
        private sealed class Record
        {
            public Vector3 position;
            public float yaw;
            public bool shiny;
            public bool collected;
            public bool reward;
        }

        [Serializable]
        private sealed class Progress
        {
            public int version = 1;
            public int seed;
            public int count;
            public List<Record> boxes = new();
        }

        private SurvivorDailyLoot woodLoot;
        private MiningCardSystem cards;
        private MapFeaturePopulator features;
        private Progress progress;
        private readonly List<Vector3> route = new();
        private readonly List<Vector3> pathAttempts = new(PathChecksPerSearch);
        private readonly List<Vector3> lootPositions = new();
        private readonly List<SurvivorLootBox> live = new();
        internal IReadOnlyList<SurvivorLootBox> CurrentBoxes => live;
        private int nextIndex, failedPlacements, rewardBoxCount;
        private bool loadBlocked;

        internal static SurvivorAbilityLoot Attach(SurvivorDailyLoot owner)
        {
            if (!owner || !owner.data || !owner.data.abilityBoxPrefab) return null;
            if (!owner.TryGetComponent<SurvivorAbilityLoot>(out var loot))
                loot = owner.gameObject.AddComponent<SurvivorAbilityLoot>();
            loot.woodLoot = owner;
            loot.cards = FindAnyObjectByType<MiningCardSystem>();
            loot.features = FindAnyObjectByType<MapFeaturePopulator>();
            return loot;
        }

        internal bool PrepareStartupStep()
        {
            PrepareLayoutStep();
            return progress == null || nextIndex >= progress.boxes.Count &&
                (MapBoxCount >= progress.count || failedPlacements >= 3);
        }

        private void LateUpdate()
        {
            if (Time.timeScale <= 0f) return;
            PrepareLayoutStep();
        }

        private bool PrepareLayoutStep()
        {
            if (!woodLoot || !woodLoot.isActiveAndEnabled || !cards || !cards.Player ||
                !features || !features.PopulationReady || features.Arena is not { HasLayout: true } arena ||
                RunCheckpoint.IsRestoring) return false;

            var grid = WorldNavigationGrid.Instance;
            if (!grid || !grid.HasBaked || GameSave.SuppressWrites || !GameSave.Store.Writable || loadBlocked) return false;

            if (progress == null || progress.seed != arena.Seed)
                LoadLayout(arena.Seed);

            if (progress == null) return false;
            if (nextIndex < progress.boxes.Count)
            {
                var record = progress.boxes[nextIndex];
                if (!record.collected)
                {
                    features.CaptureLootPositions(lootPositions);
                    if (!record.reward && !FitsDensity(record.position, arena.Center))
                    {
                        if (!TryPlace(arena, grid, nextIndex, out var replacement))
                        {
                            live.Add(null);
                            nextIndex++;
                            return true;
                        }
                        record.position = replacement;
                        Save();
                    }
                }
                Spawn(nextIndex++);
            }
            else if (MapBoxCount < progress.count && failedPlacements < 3)
            {
                features.CaptureLootPositions(lootPositions);
                if (TryPlace(arena, grid, MapBoxCount, out var position))
                {
                    var random = new System.Random(unchecked(arena.Seed * 397 ^ nextIndex ^ 0x2B10E));
                    progress.boxes.Add(new Record
                    {
                        position = position,
                        yaw = (float)random.NextDouble() * 360,
                        shiny = random.NextDouble() * 100 < woodLoot.data.shinyChancePercent
                    });
                    Spawn(nextIndex++);
                    failedPlacements = 0;
                    Save();
                }
                else if (++failedPlacements == 3)
                    Debug.LogWarning($"Placed {progress.boxes.Count}/{progress.count} blue Ability Loot Boxes.", this);
            }

            return true;
        }

        private int FindNearbyBoxIndex()
        {
            if (!isActiveAndEnabled || Time.timeScale <= 0f || !woodLoot || !woodLoot.data ||
                !woodLoot.isActiveAndEnabled || progress == null || !cards || !cards.CanCollect ||
                RunCheckpoint.IsRestoring) return -1;

            float bestDistance = woodLoot.data.pickupRadius * woodLoot.data.pickupRadius;
            Vector3 player = cards.Player.transform.position;
            int nearest = -1;
            for (int i = 0; i < live.Count; i++)
            {
                var box = live[i];
                if (!box || !box.ReadyToOpen) continue;
                float distance = (box.transform.position - player).sqrMagnitude;
                if (distance > bestDistance) continue;
                nearest = i;
                bestDistance = distance;
            }
            return nearest;
        }

        internal void CollectNearby()
        {
            int slot = FindNearbyBoxIndex();
            if (slot < 0) return;

            var box = live[slot];
            float rarity = box.Shiny ? 1f + Mathf.Max(0, woodLoot.data.shinyRarityBonusPercent) * .01f : 1f;
            var record = progress.boxes[slot];
            bool granted = record.reward
                ? cards.QueueRewardLootDraft(woodLoot, rarity + .5f)
                : cards.QueueLootDraft(rarity);
            if (!granted) return;

            record.collected = true;
            if (record.reward) box.MarkChestOpened();
            else
            {
                live[slot] = null;
                box.gameObject.SetActive(false);
                Destroy(box.gameObject);
            }
            Save();
            MonsterSpawnZone.CaptureWorldsIfDue(force: true);
        }

        private void LoadLayout(int seed)
        {
            foreach (var box in live)
            {
                if (!box) continue;
                box.gameObject.SetActive(false);
                Destroy(box.gameObject);
            }
            live.Clear();
            nextIndex = failedPlacements = rewardBoxCount = 0;
            string json = GameSave.GetString(SaveKey, "");
            progress = null;
            if (!string.IsNullOrEmpty(json))
            {
                try { progress = JsonUtility.FromJson<Progress>(json); }
                catch (ArgumentException) { }
                if (progress == null || progress.version != 1 || progress.count < 0 ||
                    progress.count > MaxBoxes || progress.boxes == null ||
                    progress.boxes.Exists(box => box == null || !float.IsFinite(box.position.sqrMagnitude) ||
                        !float.IsFinite(box.yaw)))
                {
                    progress = null;
                    loadBlocked = true;
                    Debug.LogWarning("Saved blue Ability Loot Boxes could not be read. Original records were preserved.", this);
                    return;
                }
                if (progress.seed == seed)
                {
                    foreach (var box in progress.boxes) if (box.reward) rewardBoxCount++;
                    if (MapBoxCount <= progress.count)
                    {
                        int desiredCount = DesiredBoxCount;
                        if (desiredCount > progress.count)
                        {
                            progress.count = desiredCount;
                            Save();
                        }
                        return;
                    }
                    progress = null;
                    loadBlocked = true;
                    Debug.LogWarning("Saved Ability Loot Box count exceeds the map layout. Original records were preserved.", this);
                    return;
                }
            }

            progress = new Progress
            {
                seed = seed,
                count = DesiredBoxCount
            };
            Save();
        }

        private int MapBoxCount => progress.boxes.Count - rewardBoxCount;

        internal void DropReward(Vector3 position)
        {
            if (!woodLoot || !features || !features.PopulationReady ||
                features.Arena is not { HasLayout: true } arena || GameSave.SuppressWrites ||
                !GameSave.Store.Writable || loadBlocked) return;
            if (progress == null || progress.seed != arena.Seed) LoadLayout(arena.Seed);
            if (progress == null) return;

            var grid = WorldNavigationGrid.Instance;
            if (grid && grid.TryGetGroundPoint(position, out var ground)) position = ground;
            progress.boxes.Add(new Record
            {
                position = position + Vector3.up * .04f,
                yaw = UnityEngine.Random.Range(0f, 360f),
                reward = true
            });
            rewardBoxCount++;
            Save();
        }

        private void Save() => GameSave.SetString(SaveKey, JsonUtility.ToJson(progress));

        private void Spawn(int index)
        {
            live.Add(null);
            var record = progress.boxes[index];
            if (record.collected) return;

            Vector3 position = record.position;
            if (features && features.Arena is TerrainGenerator terrain &&
                terrain.TrySample(position, out var ground, out _))
                position.y = ground.y + (record.reward ? .04f : 0f);
            var go = Instantiate(woodLoot.data.abilityBoxPrefab, position,
                Quaternion.Euler(0f, record.yaw, 0f), transform);
            if (!go.TryGetComponent(out SurvivorLootBox box)) box = go.AddComponent<SurvivorLootBox>();
            if (record.reward)
            {
                var model = SurvivorChestVisual.CreateDroppedModel(woodLoot.data.prefab, new Color(.71f, .86f, 1f));
                if (model)
                {
                    foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>())
                        renderer.enabled = false;
                    model.transform.SetParent(go.transform, false);
                }
            }
            box.Configure(woodLoot, record.shiny);
            WorldActorVisibility.Attach(go);
            live[index] = box;
        }

        private bool FitsDensity(Vector3 point, Vector3 origin) =>
            features.FitsInteractablePlacement(lootPositions, point, origin);

        private bool TryPlace(IProceduralArena arena, WorldNavigationGrid grid, int index, out Vector3 point)
        {
            var data = woodLoot.data;
            Vector3 origin = arena.Center;
            bool near = index < data.nearBoxCount;
            bool mid = !near && index - data.nearBoxCount < data.midBoxCount;
            float min = near ? data.minimumDistance : mid ? data.midMinimumDistance : data.farMinimumDistance;
            float max = near ? data.maximumDistance : mid ? data.midMaximumDistance : data.farMaximumDistance;
            pathAttempts.Clear();
            bool Fits(Vector3 p)
            {
                if (pathAttempts.Count >= PathChecksPerSearch ||
                    (cards.Player.transform.position - p).sqrMagnitude < 9f ||
                    !FitsDensity(p, origin) || grid.IsPortalSpawnExcluded(p, Clearance) ||
                    !grid.IsCapsulePlacementClear(p, Clearance, 1.25f)) return false;
                if (arena is TerrainGenerator island) return island.IsOnConnectedGround(p);
                // Adjacent samples usually fail on the same wall. Spend the search budget across distinct areas.
                if (!MapFeaturePopulator.HasLootClearance(pathAttempts, p, 8f)) return false;
                pathAttempts.Add(p);
                if (grid.IsSegmentClear(origin, p, Clearance, 1.25f)) return true;
                return grid.TryFindPath(origin, p, route);
            }

            if (arena.TryGetFlatSpot(0, arena.MaxTier, Clearance, Spacing,
                p => PlanarDistanceSquared(p, origin) >= min * min &&
                     PlanarDistanceSquared(p, origin) <= max * max && Fits(p), out point, out _))
                return true;

            pathAttempts.Clear();
            return arena.TryGetFlatSpot(0, arena.MaxTier, Clearance, Spacing,
                Fits, out point, out _);
        }

        private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 delta = a - b;
            return delta.x * delta.x + delta.z * delta.z;
        }
    }
}
