using System;
using System.Collections;
using System.Collections.Generic;
using GameData.Player.Script;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    public sealed class MapFeaturePopulator : MonoBehaviour
    {
        [SerializeField] private MapFeatureRule[] featureRules = Array.Empty<MapFeatureRule>();
        [SerializeField] private PhysicsMaterial obstacleMaterial;
        [Serializable]
        private sealed class Decoration
        {
            public GameObject prefab;
            [Min(0)] public int count;
            [Min(.1f)] public float clearance = 1;
            [Min(0)] public float spacing = 3;
            public Vector2 scale = new(.85f, 1.15f);
            public bool solidTrunk;
            public bool staticBoulder;
            [Tooltip("Keep long, multipart props on level ground. Respect all authored root box colliders.")]
            public bool wideFootprint;
            [Min(1f)] public float verticalScale = 1f;
        }

        [SerializeField] private Decoration[] decorations = Array.Empty<Decoration>();
        [SerializeField] private GameObject forestGroundCover, forestArch;
        [SerializeField] private Material forestArchMaterial;
        [SerializeField] private GameObject chargeShrine, greedShrine, challengeShrine, bloodyShrine, succShrine;
        private readonly List<SupportUpgradePillar> forestShrines = new(26);
        private CharacterHealth shrinePlayer;
        private Vector3? forestArchPoint;
        internal SupportUpgradePillar NearbyForestShrine { get; private set; }
        [SerializeField] private string overtimeFeature = "BossPortalGate";

        private IProceduralArena terrain;
        internal IProceduralArena Arena => terrain;
        private MonsterSpawnZone stage;
        private Transform featureRoot;
        private StagePortalVisual stagePortal;
        internal StagePortalVisual StagePortal => stagePortal;
        private StagePortalAudio stagePortalAudio;
        private MiningAudioManager portalAudioSettings;

        internal void GetChargeShrines(List<SupportUpgradePillar> results)
        {
            if (foliageRoot) foliageRoot.GetComponentsInChildren(false, results);
            else results.Clear();
            for (int i = results.Count - 1; i >= 0; i--)
                if (results[i].Kind != ForestShrineKind.Charge) results.RemoveAt(i);
        }
        private Vector3 stagePortalOrigin;
        private Coroutine population;
        private readonly Dictionary<string, List<GameObject>> delayed = new();
        private readonly HashSet<string> activated = new();
        private bool overtimeActivated;
        private readonly HashSet<Mesh> combinedMeshes = new();
        public bool PopulationReady { get; private set; }

        internal SurvivorIslandSettings.Interactables InteractableSettings => (terrain as TerrainGenerator)?.InteractableSettings;
        internal float LootSpacing => Mathf.Max(4f, InteractableSettings?.minimumSpacing ?? 20f);

        internal void CaptureLootPositions(List<Vector3> points)
        {
            points.Clear();
            foreach (var box in FindObjectsByType<SurvivorLootBox>())
                if (box.gameObject.scene == gameObject.scene)
                    points.Add(box.transform.position);
            if (foliageRoot)
                foreach (var pillar in foliageRoot.GetComponentsInChildren<SupportUpgradePillar>())
                    points.Add(pillar.transform.position);
            if (stage) stage.AppendBossShrinePositions(points);
        }

        internal bool FitsInteractablePlacement(List<Vector3> points, Vector3 candidate, Vector3 origin, float spacing = 0f)
        {
            float minimum = Mathf.Max(spacing, LootSpacing);
            if (!HasLootClearance(points, candidate, minimum)) return false;

            var settings = InteractableSettings;
            float startRadius = settings?.startAreaRadius ?? 20f;
            int startLimit = settings?.startAreaLimit ?? 2;
            if (startRadius > 0f && PlanarDistanceSquared(candidate, origin) <= startRadius * startRadius)
            {
                int count = 0;
                foreach (var point in points)
                    if (PlanarDistanceSquared(point, origin) <= startRadius * startRadius) count++;
                if (count >= startLimit) return false;
            }

            float localRadius = settings?.localAreaRadius ?? 0f;
            int localLimit = settings?.localAreaLimit ?? 0;
            if (localRadius > 0f && localLimit > 0)
            {
                int count = 0;
                foreach (var point in points)
                    if (PlanarDistanceSquared(point, candidate) <= localRadius * localRadius && ++count >= localLimit)
                        return false;
            }
            return true;
        }

        private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }

        internal static bool HasLootClearance(List<Vector3> points, Vector3 candidate, float spacing)
        {
            float minimumSquared = spacing * spacing;
            foreach (var point in points)
            {
                float x = point.x - candidate.x;
                float z = point.z - candidate.z;
                if (x * x + z * z < minimumSquared) return false;
            }
            return true;
        }

        public MapFeatureRule LootRule
        {
            get
            {
                foreach (var rule in featureRules)
                    if (rule && rule.managedBySurvivorLoot && rule.prefab) return rule;
                return null;
            }
        }

        private void OnEnable()
        {
            terrain = GetComponent<IProceduralArena>();
            if (terrain == null) return;
            terrain.OnMapGenerated += SchedulePopulation;
            stage = FindAnyObjectByType<MonsterSpawnZone>();
            if (Application.isPlaying && terrain.HasLayout) SchedulePopulation();
        }

        private void OnDisable()
        {
            StopForestChargeSounds();
            if (terrain != null) terrain.OnMapGenerated -= SchedulePopulation;
            if (population != null) StopCoroutine(population);
            population = null;
        }

        private void SchedulePopulation()
        {
            if (!Application.isPlaying) return;
            if (population != null) StopCoroutine(population);
            PopulationReady = false;
            overtimeActivated = false;
            activated.Clear();
            delayed.Clear();
            BuildFeatureRoot();
            PopulateDecoration();
            population = StartCoroutine(Populate());
        }

        private void BuildFeatureRoot()
        {
            RemoveGenerated(featureRoot ? featureRoot : transform.Find("Generated Map Features"));
            featureRoot = new GameObject("Generated Map Features").transform;
            featureRoot.SetParent(transform, false);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(featureRoot.gameObject, "Generate stage portal");
#endif
            PlaceStagePortal();
        }

        public void PopulatePreview()
        {
            if (Application.isPlaying) return;
            terrain ??= GetComponent<IProceduralArena>();
            if (terrain == null || !terrain.HasLayout) return;
            BuildFeatureRoot();
            PopulateDecoration();
        }

        private IEnumerator Populate()
        {
            // Wait until the collider is baked by the actual Survivor A* grid before placing features.
            yield return null;
            var grid = WorldNavigationGrid.Instance;
            while (grid && !grid.HasBaked) yield return null;
            var route = new List<Vector3>();
            var changedObstacles = new List<Collider>();
            foreach (var rule in featureRules)
            {
                if (!rule || !rule.prefab || rule.managedBySurvivorLoot || rule.reservesPortalSpawnArea) continue;
                int placed = 0;
                for (; placed < rule.spawnCount; placed++)
                {
                    if (!terrain.TryGetFlatSpot(rule.minTier, terrain is TerrainGenerator ? terrain.MaxTier : rule.maxTier,
                        rule.clearance, rule.spacing,
                        p => !grid || (grid.IsCapsulePlacementClear(p, rule.clearance, 2f) &&
                            (terrain is TerrainGenerator island ? island.IsOnConnectedGround(p) :
                                grid.TryFindPath(terrain.Center, p, route))), out Vector3 point, out Vector3 normal)) break;

                    var anchor = new GameObject(rule.featureName);
                    anchor.transform.SetParent(featureRoot, false);
                    anchor.transform.SetPositionAndRotation(point,
                        rule.alignToSurfaceNormal ? Quaternion.FromToRotation(Vector3.up, normal) : Quaternion.identity);
                    bool isDelayed = rule.spawnTiming == MapFeatureTiming.DelayedEvent;
                    anchor.SetActive(!isDelayed || activated.Contains(rule.featureName));
                    var instance = Instantiate(rule.prefab, point, anchor.transform.rotation, anchor.transform);
                    int layer = GetSingleLayer(rule.obstacleLayer);
                    if (layer >= 0)
                        foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                        {
                            if (collider.isTrigger) continue;
                            collider.gameObject.layer = layer;
                            if (!collider.sharedMaterial && obstacleMaterial) collider.sharedMaterial = obstacleMaterial;
                            if (collider.enabled && collider.gameObject.activeInHierarchy) changedObstacles.Add(collider);
                        }
                    if (!isDelayed) continue;
                    if (!delayed.TryGetValue(rule.featureName, out var anchors))
                        delayed.Add(rule.featureName, anchors = new List<GameObject>());
                    anchors.Add(anchor);
                }
                if (placed < rule.spawnCount)
                    Debug.LogWarning($"Placed {placed}/{rule.spawnCount} {rule.featureName}. Review its tier and clearance settings.", rule);
            }

            Physics.SyncTransforms();
            if (grid) foreach (var obstacle in changedObstacles) grid.MarkDirty(obstacle.bounds);
            PopulationReady = true;
        }

        private void PlaceStagePortal()
        {
            stagePortal = null;
            stagePortalAudio = null;
            var grid = WorldNavigationGrid.Instance;
            if (grid) grid.SetPortalSpawnArea(null, 0f);
            foreach (var rule in featureRules)
            {
                if (!rule || !rule.reservesPortalSpawnArea || !rule.prefab) continue;
                float radius = rule.clearance;
                Vector3 center = terrain.Center;
                bool AwayFromPlayerStart(Vector3 point)
                {
                    Vector2 offset = new Vector2(point.x - center.x, point.z - center.z);
                    float distance = radius + 5f;
                    return offset.sqrMagnitude >= distance * distance;
                }
                if (!terrain.TryGetFlatSpot(rule.minTier, terrain.MaxTier, radius, rule.spacing,
                    AwayFromPlayerStart, out var spot, out _) &&
                    !terrain.TryGetFlatSpot(0, terrain.MaxTier, radius, radius, AwayFromPlayerStart, out spot, out _))
                {
                    Debug.LogWarning($"No flat portal area for map seed {terrain.Seed}.", this);
                    break;
                }
                var instance = Instantiate(rule.prefab, spot, Quaternion.identity, featureRoot);
                stagePortal = instance.GetComponent<StagePortalVisual>();
                instance.TryGetComponent(out stagePortalAudio);
                stagePortalOrigin = spot;
                if (stage && stage.UsesStageBossShrines) instance.SetActive(false);
                else if (grid) grid.SetPortalSpawnArea(instance.transform, radius);
                break;
            }
        }

        private Transform foliageRoot;

        public void PopulateDecoration()
        {
            terrain ??= GetComponent<IProceduralArena>();
            if (terrain == null) return;
            var oldFoliage = foliageRoot ? foliageRoot : transform.Find("Arena Foliage");
            var grid = WorldNavigationGrid.Instance;
            var dirtyBounds = Application.isPlaying && grid && grid.CellCount > 0 ? new List<Bounds>() : null;
            if (dirtyBounds != null && oldFoliage)
                foreach (var obstacle in oldFoliage.GetComponentsInChildren<Collider>())
                    if (obstacle.enabled && !obstacle.isTrigger) dirtyBounds.Add(obstacle.bounds);
            RemoveGenerated(oldFoliage);
            if (terrain is TerrainGenerator generator) generator.ClearDecorationReservations();
            ReleaseCombinedMeshes();

            var parent = new GameObject("Arena Foliage").transform;
            foliageRoot = parent;
            parent.SetParent(transform, false);
            var boulders = new GameObject("Static Boulders").transform;
            boulders.SetParent(parent, false);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(parent.gameObject, "Generate arena foliage");
#endif
            var random = new System.Random(terrain.Seed ^ 81319);
            var wideRandom = new System.Random(terrain.Seed ^ 0x1A2D63);
            int lanternSlot = 140;
            forestShrines.Clear();
            forestArchPoint = null;
            CharacterHealth player = null;
            UiPanelCoordinator coordinator = null;
            GameMainMenu menu = null;
            if (Application.isPlaying)
            {
                var stats = FindAnyObjectByType<PlayerStats>(FindObjectsInactive.Include);
                if (stats) player = stats.GetComponent<CharacterHealth>();
                coordinator = FindAnyObjectByType<UiPanelCoordinator>(FindObjectsInactive.Include);
                menu = FindAnyObjectByType<GameMainMenu>(FindObjectsInactive.Include);
            }
            Vector3 spawnOrigin = terrain.Center;
            PlaceForestArch(parent, random, spawnOrigin);
            var lootPositions = new List<Vector3>();
            CaptureLootPositions(lootPositions);
            shrinePlayer = player;
            var counts = InteractableSettings;
            if (player && chargeShrine)
            {
                LanternPillarSettings tuning = null;
                foreach (var decoration in decorations)
                    if (decoration?.prefab && decoration.prefab.TryGetComponent<SupportUpgradePillar>(out var authored))
                    { tuning = authored.Settings; break; }
                PlaceShrines(chargeShrine, ForestShrineKind.Charge, counts?.chargeShrines ?? 9, 0);
                PlaceShrines(greedShrine, ForestShrineKind.Greed, counts?.greedShrines ?? 3, 100);
                PlaceShrines(challengeShrine, ForestShrineKind.Challenge, counts?.challengeShrines ?? 2, 110);
                PlaceShrines(bloodyShrine, ForestShrineKind.Bloody, counts?.bloodyShrines ?? 2, 120);
                PlaceShrines(succShrine ? succShrine : chargeShrine, ForestShrineKind.Succ, counts?.succShrines ?? 1, 130);

                void PlaceShrines(GameObject prefab, ForestShrineKind kind, int count, int saveSlot)
                {
                    if (!prefab) return;
                    bool Fits(Vector3 point) =>
                        FitsInteractablePlacement(lootPositions, point, spawnOrigin) &&
                        (!forestArchPoint.HasValue || HasHorizontalClearance(point, forestArchPoint.Value, 8f)) &&
                        (!stagePortal || HasHorizontalClearance(point, stagePortalOrigin, 12f)) &&
                        HasHorizontalClearance(point, spawnOrigin, 7f);
                    count = Mathf.Clamp(count, 0, SurvivorIslandSettings.Interactables.MaximumPerType);
                    int placed = 0;
                    for (; placed < count; placed++)
                    {
                        int preferredTier = kind == ForestShrineKind.Bloody ? Mathf.Max(0,terrain.MaxTier-1) : 0;
                        if (!terrain.TryGetFlatSpot(preferredTier,terrain.MaxTier,kind == ForestShrineKind.Charge ? 3.6f : 1.15f,
                            LootSpacing,Fits,out var point,out _) &&
                            !terrain.TryGetFlatSpot(0,terrain.MaxTier,kind == ForestShrineKind.Charge ? 3.6f : 1.15f,
                            LootSpacing,Fits,out point,out _)) break;
                        var visual = Instantiate(prefab, point, Quaternion.Euler(0f,(float)random.NextDouble()*360f,0f), parent);
                        visual.name = kind + " Shrine";
                        visual.transform.localScale *= 3f;
                        if (kind == ForestShrineKind.Charge && visual.transform.childCount > 0)
                            visual.transform.GetChild(0).localScale /= 3f;
                        AddShrineBody(visual);
                        var interaction = visual.AddComponent<SupportUpgradePillar>();
                        // Preserve the existing save slots, then use disjoint ranges for extra shrines.
                        int legacySlots = kind == ForestShrineKind.Charge ? 100 : 10;
                        int key = placed < legacySlots ? saveSlot + placed : 1000 + (int)kind * 100 + placed;
                        interaction.Initialize(terrain,key,player,stage,coordinator,menu,kind,tuning);
                        if (kind == ForestShrineKind.Challenge && chargeShrine && chargeShrine.transform.childCount > 0)
                            interaction.BindShockwave(chargeShrine.transform.GetChild(0).gameObject);
                        forestShrines.Add(interaction);
                        lootPositions.Add(point);
                    }
                    if (placed < count)
                        Debug.LogWarning($"Placed {placed}/{count} {kind} shrines. Check usable terrain and Interactables spacing.", this);
                }
            }
            var opalTree = OpalBiomeGraphics.Tree;
            var opalStone = OpalBiomeGraphics.Stone;
            var opalBark = OpalBiomeGraphics.Bark;
            var opalSlate = OpalBiomeGraphics.Slate;
            foreach (var decoration in decorations)
            {
                if (decoration == null || !decoration.prefab) continue;
                var pillarPrefab = decoration.prefab.GetComponent<SupportUpgradePillar>();
                var pillarSettings = pillarPrefab ? pillarPrefab.Settings : null;
                var authoredBox = decoration.prefab.GetComponent<BoxCollider>();
                float clearance = decoration.clearance;
                float spacing = decoration.spacing;
                if (pillarPrefab)
                {
                    clearance = Mathf.Max(clearance, pillarPrefab.Radius + .1f);
                    spacing = Mathf.Max(pillarSettings ? pillarSettings.minimumSpacing : spacing, pillarPrefab.Radius * 2f + .1f);
                }
                else if (authoredBox && authoredBox.enabled && !authoredBox.isTrigger)
                {
                    Vector3 extents = authoredBox.size * .5f;
                    Vector3 center = authoredBox.center;
                    float footprint = new Vector2(extents.x + Mathf.Abs(center.x), extents.z + Mathf.Abs(center.z)).magnitude;
                    footprint *= Mathf.Max(decoration.scale.x, decoration.scale.y);
                    clearance = Mathf.Max(clearance, footprint);
                    spacing = Mathf.Max(spacing, footprint * 2f);
                }
                int count = pillarPrefab
                    ? Mathf.Clamp(counts?.lanterns ?? (pillarSettings ? pillarSettings.spawnCount : decoration.count),
                        0, SurvivorIslandSettings.Interactables.MaximumPerType)
                    : decoration.count;
                var placementRandom = decoration.wideFootprint ? wideRandom : random;
                bool AcceptSpot(Vector3 candidate)
                {
                    if (pillarPrefab) return FitsInteractablePlacement(lootPositions, candidate, spawnOrigin, spacing);
                    if (!decoration.wideFootprint) return true;
                    if (!HasHorizontalClearance(candidate, spawnOrigin, clearance + 8f) ||
                        (stagePortal && !HasHorizontalClearance(candidate, stagePortalOrigin, clearance + 10f)) ||
                        (forestArchPoint.HasValue && !HasHorizontalClearance(candidate, forestArchPoint.Value, clearance + 6f)))
                        return false;

                    // A flat spot permits 18 cm of relief. Require an even bed under the whole fallen prop.
                    for (int i = 0; i < 12; i++)
                    {
                        float angle = i * (Mathf.PI / 6f);
                        var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * clearance;
                        if (!terrain.TrySample(candidate + offset, out var edge, out var normal) ||
                            Mathf.Abs(edge.y - candidate.y) > .015f || normal.y < .999f) return false;
                    }
                    return true;
                }
                int placed = 0;
                for (; placed < count; placed++)
                {
                    Vector3 point;
                    bool found = pillarPrefab
                        ? terrain.TryGetFlatSpot(0, terrain.MaxTier, clearance, Mathf.Max(spacing, LootSpacing), AcceptSpot, out point, out _)
                        : terrain.TryGetDecorationSpot(placementRandom, clearance, spacing, AcceptSpot, out point);
                    if (!found) break;
                    var prop = Instantiate(decoration.prefab, point,
                        Quaternion.Euler(0, (float)placementRandom.NextDouble() * 360, 0),
                        decoration.staticBoulder ? boulders : parent);
                    var variation = pillarSettings ? pillarSettings.sizeVariation : decoration.scale;
                    float scale = Mathf.Lerp(variation.x, variation.y, (float)placementRandom.NextDouble());
                    if (pillarSettings)
                    {
                        float width = Mathf.Max(.1f, pillarSettings.widthMultiplier);
                        float height = Mathf.Max(.1f, pillarSettings.heightMultiplier);
                        prop.transform.localScale = Vector3.Scale(prop.transform.localScale, new Vector3(width, height, width)) *
                            Mathf.Max(.1f, scale);
                    }
                    else prop.transform.localScale *= pillarPrefab ? scale * SupportUpgradePillar.LegacySizeMultiplier : scale;
                    if (decoration.verticalScale > 1f)
                        prop.transform.localScale = Vector3.Scale(prop.transform.localScale, new Vector3(1f, decoration.verticalScale, 1f));
                    PrepareDecoration(prop, decoration);
                    if (!pillarPrefab && !decoration.wideFootprint)
                    {
                        if (decoration.solidTrunk)
                            OpalBiomeGraphics.ReplaceVisual(prop.transform, opalTree, opalBark, terrain, tree: true);
                        else if (decoration.staticBoulder || decoration.prefab.name == "Meadow Pebble")
                            OpalBiomeGraphics.ReplaceVisual(prop.transform, opalStone, opalSlate, terrain, tree: false);
                    }
                    if (pillarPrefab)
                    {
                        var interaction = prop.GetComponent<SupportUpgradePillar>();
                        interaction.Initialize(terrain, lanternSlot++, player, stage, coordinator, menu, ForestShrineKind.Lantern);
                        forestShrines.Add(interaction);
                        lootPositions.Add(point);
                    }
                }
                if (pillarPrefab && placed < count)
                    Debug.LogWarning($"Placed {placed}/{count} lanterns. Check usable terrain and Interactables spacing.", this);
            }
            if (player && terrain is TerrainGenerator)
            {
                parent.gameObject.AddComponent<ForestPots>().Initialize(terrain, player, random, forestArchPoint);
                var cover = parent.gameObject.AddComponent<OpalBiomeGraphics>();
                CaptureLootPositions(lootPositions);
                if (!cover.PlaceReeds(terrain, lootPositions) && forestGroundCover)
                    parent.gameObject.AddComponent<ForestGroundCover>().Initialize(forestGroundCover, terrain, random);
            }
            if (dirtyBounds != null)
            {
                Physics.SyncTransforms();
                foreach (var obstacle in parent.GetComponentsInChildren<Collider>())
                    if (obstacle.enabled && !obstacle.isTrigger) dirtyBounds.Add(obstacle.bounds);
                foreach (var bounds in dirtyBounds) grid.MarkDirty(bounds);
            }
            if (Application.isPlaying && boulders.childCount > 0)
            {
                var filters = boulders.GetComponentsInChildren<MeshFilter>();
                var originals = new HashSet<Mesh>();
                foreach (var filter in filters) originals.Add(filter.sharedMesh);
                StaticBatchingUtility.Combine(boulders.gameObject);
                foreach (var filter in filters)
                    if (filter.sharedMesh && !originals.Contains(filter.sharedMesh))
                        combinedMeshes.Add(filter.sharedMesh);
            }
        }

        private void PlaceForestArch(Transform parent, System.Random random, Vector3 center)
        {
            if (!forestArch || !forestArchMaterial || !terrain.TryGetDecorationSpot(random, 2.8f, 9f,
                p => p.y >= center.y + 4f && (p-center).sqrMagnitude >= 400f, out var point)) return;
            forestArchPoint = point;
            var root = new GameObject("Ancient stone arch");
            root.transform.SetParent(parent, false);
            root.transform.position = point;
            Vector3 direction = center - point;
            direction.y = 0f;
            root.transform.rotation = Quaternion.LookRotation(direction);
            var model = Instantiate(forestArch, root.transform);
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return;
            Bounds meshBounds = GetDecorationBounds(root.transform, renderers);
            if (meshBounds.size.y <= .01f) return;
            float size = 4.2f / meshBounds.size.y;
            model.transform.localScale *= size;
            model.transform.localPosition -= new Vector3(meshBounds.center.x, meshBounds.min.y, meshBounds.center.z) * size;
            for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterial = forestArchMaterial;
            float span = meshBounds.size.x * size;
            float depth = meshBounds.size.z * size;
            root.layer = LayerMask.NameToLayer("MapObstacle");
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var foot = root.AddComponent<BoxCollider>();
                foot.center = new Vector3(sign * span * .40f, 1.25f, 0f);
                foot.size = new Vector3(span * .20f, 2.5f, Mathf.Max(.2f, depth));
                foot.sharedMaterial = obstacleMaterial;
            }
        }

        private void PrepareDecoration(GameObject prop, Decoration decoration)
        {
            var authoredBox = prop.GetComponent<BoxCollider>();
            if (authoredBox && (!authoredBox.enabled || authoredBox.isTrigger)) authoredBox = null;
            foreach (var collider in prop.GetComponentsInChildren<Collider>(true))
            {
                if (collider == authoredBox) continue;
                if (decoration.wideFootprint && authoredBox && collider is BoxCollider &&
                    collider.gameObject == prop && collider.enabled && !collider.isTrigger)
                {
                    if (!collider.sharedMaterial) collider.sharedMaterial = obstacleMaterial;
                    continue;
                }
                collider.enabled = false;
                if (Application.isPlaying) Destroy(collider);
#if UNITY_EDITOR
                else UnityEditor.Undo.DestroyObjectImmediate(collider);
#endif
            }

            var renderers = prop.GetComponentsInChildren<MeshRenderer>(true);
            float height = 0f;
            foreach (var renderer in renderers) height = Mathf.Max(height, renderer.bounds.size.y);
            bool solid = authoredBox || decoration.staticBoulder || (height >= 1.5f && decoration.solidTrunk);
            foreach (var renderer in renderers)
                if (!solid || renderer.bounds.size.y < 1.5f)
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (!solid) return;
            prop.layer = LayerMask.NameToLayer("MapObstacle");
            Collider obstacle = authoredBox;
            if (!obstacle && decoration.staticBoulder && renderers.Length > 0)
            {
                var rock = prop.AddComponent<BoxCollider>();
                Bounds bounds = GetDecorationBounds(prop.transform, renderers);
                rock.size = bounds.size;
                rock.center = bounds.center;
                obstacle = rock;
            }
            if (!obstacle && decoration.solidTrunk)
            {
                var trunk = prop.AddComponent<CapsuleCollider>();
                trunk.radius = .24f;
                trunk.height = 2f;
                trunk.center = Vector3.up;
                obstacle = trunk;
            }
            if (obstacle && !obstacle.sharedMaterial) obstacle.sharedMaterial = obstacleMaterial;
        }

        private void AddShrineBody(GameObject shrine)
        {
            shrine.layer = LayerMask.NameToLayer("MapObstacle");
            if (shrine.TryGetComponent<Collider>(out _)) return;

            var mesh = shrine.GetComponent<MeshFilter>().sharedMesh;
            Bounds bounds = mesh.bounds;
            var body = shrine.AddComponent<CapsuleCollider>();
            float maxRadius = 1.8f / Mathf.Abs(shrine.transform.lossyScale.x);
            body.radius = Mathf.Min(maxRadius, Mathf.Max(bounds.extents.x, bounds.extents.z));
            body.height = Mathf.Max(bounds.size.y, body.radius * 2f);
            body.center = new Vector3(bounds.center.x, bounds.min.y + body.height * .5f, bounds.center.z);
            body.sharedMaterial = obstacleMaterial;
        }

        private static Bounds GetDecorationBounds(Transform root, MeshRenderer[] renderers)
        {
            var bounds = new Bounds(root.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
            foreach (var renderer in renderers)
            {
                Bounds local = renderer.localBounds;
                Matrix4x4 toRoot = root.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z);
                    bounds.Encapsulate(toRoot.MultiplyPoint3x4(corner));
                }
            }
            return bounds;
        }

        private void RemoveGenerated(Transform root)
        {
            if (!root) return;
            root.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(root.gameObject);
#if UNITY_EDITOR
            else UnityEditor.Undo.DestroyObjectImmediate(root.gameObject);
#endif
        }

        private void OnDestroy() => ReleaseCombinedMeshes();

        private void ReleaseCombinedMeshes()
        {
            foreach (var mesh in combinedMeshes)
                if (mesh) Destroy(mesh);
            combinedMeshes.Clear();
        }

        internal int CopyShrineObstacles(HordeObstacle[] circles)
        {
            int count = 0;
            foreach (var shrine in forestShrines)
            {
                if (!shrine || count == circles.Length) continue;
                if (!shrine.TryGetComponent<Collider>(out var body) || !body.enabled) continue;
                circles[count++] = ShrineObstacle(body);
            }
            return count;
        }

        internal static HordeObstacle ShrineObstacle(Collider body)
        {
            Bounds bounds = body.bounds;
            float radius = body is CapsuleCollider
                ? Mathf.Max(bounds.extents.x, bounds.extents.z)
                : new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            return new HordeObstacle
            {
                circle = new Vector4(bounds.center.x, bounds.min.y, bounds.center.z, radius),
                top = bounds.max.y
            };
        }

        private static bool HasHorizontalClearance(Vector3 a, Vector3 b, float radius)
        {
            float x = a.x-b.x, z = a.z-b.z;
            return x*x+z*z >= radius*radius;
        }

        private void StopForestChargeSounds()
        {
            foreach (var shrine in forestShrines)
                if (shrine) shrine.StopChargeSound();
        }

        private void LateUpdate()
        {
            NearbyForestShrine = null;
            if (!shrinePlayer || shrinePlayer.Health <= 0f)
            {
                StopForestChargeSounds();
                return;
            }
            Vector3 position = shrinePlayer.transform.position;
            float best = float.MaxValue;
            foreach (var shrine in forestShrines)
            {
                if (!shrine || !shrine.isActiveAndEnabled || !shrine.NeedsActivation) continue;
                Vector3 delta = shrine.transform.position-position;
                float distance = delta.x*delta.x+delta.z*delta.z;
                float radius = shrine.ChargesOnEnter ? shrine.Radius : shrine.Kind == ForestShrineKind.Succ ? 2.2f : 2.5f;
                if (distance <= radius*radius && distance < best && Mathf.Abs(delta.y) <= 2f &&
                    stage && stage.CanUseForestShrine(shrine.Kind))
                {
                    best = distance;
                    NearbyForestShrine = shrine;
                }
            }
            bool pressed = NearbyForestShrine && stage &&
                UnityEngine.InputSystem.Keyboard.current?.eKey.wasPressedThisFrame == true &&
                stage.ForestShrineHasFocus;
            foreach (var shrine in forestShrines)
                if (shrine) shrine.TickInteraction(pressed && shrine == NearbyForestShrine);
        }

        private void Update()
        {
            bool restoringPortal = RunCheckpoint.IsRestoring || (stage && stage.IsRestoringWorld);
            if (stagePortal && stage && !restoringPortal)
            {
                if (stage.UsesStageBossShrines) stage.TickShrineExit(stagePortal, stagePortalOrigin);
                else
                {
                    if (stage.StageExitReady) stage.TickShrineExit(stagePortal, stagePortalOrigin);
                    else stage.TickStagePortal(stagePortal.transform.position);
                    stagePortal.SetOpen(stage.StagePortalEnergyActive);
                }
            }
            if (stage && !stage.IsOvertime) overtimeActivated = false;
            if (stagePortalAudio && stagePortalAudio.isActiveAndEnabled)
            {
                if (!portalAudioSettings) portalAudioSettings = FindAnyObjectByType<MiningAudioManager>();
                stagePortalAudio.Sample(stagePortal.IsOpeningOrOpen, restoringPortal, shrinePlayer, portalAudioSettings);
            }
            if (!PopulationReady || overtimeActivated || !stage || !stage.IsOvertime ||
                RunCheckpoint.IsRestoring || string.IsNullOrEmpty(overtimeFeature)) return;
            ActivateFeature(overtimeFeature);
            overtimeActivated = true;
        }

        public bool ActivateFeature(string featureName)
        {
            if (string.IsNullOrWhiteSpace(featureName)) return false;
            activated.Add(featureName);
            if (!delayed.TryGetValue(featureName, out var anchors)) return false;
            bool changed = false;
            foreach (var anchor in anchors)
            {
                if (!anchor || anchor.activeSelf) continue;
                anchor.SetActive(true);
                changed = true;
            }
            if (changed && WorldNavigationGrid.Instance)
            {
                Physics.SyncTransforms();
                foreach (var anchor in anchors)
                    if (anchor)
                        foreach (var obstacle in anchor.GetComponentsInChildren<Collider>())
                            if (obstacle.enabled && !obstacle.isTrigger)
                                WorldNavigationGrid.Instance.MarkDirty(obstacle.bounds);
            }
            return true;
        }

        private static int GetSingleLayer(LayerMask layer)
        {
            uint mask = unchecked((uint)layer.value);
            if (mask == 0 || (mask & (mask - 1)) != 0) return -1;
            int index = 0;
            while ((mask >>= 1) != 0) index++;
            return index;
        }
    }
}

