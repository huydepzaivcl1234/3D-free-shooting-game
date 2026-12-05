using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        private float overtimeCredit;
        private float? pendingOvertimeMusicPosition;
        private AudioClip FirstOvertimeTrack => UsesStageDirector && CurrentStage == 1 ? spawnSettings.firstOvertimeTrack : null;
        private Canvas stageCanvas;
        private TMP_Text shrinePrompt;
        private Camera stageCamera;
        private GameMainMenu stageMenu;
        private GameData.Player.Script.SurvivorDailyLoot stageLoot;
        private WorldProximityLabel chestWorldLabel, shrineWorldLabel;
        private MonsterSpawnEntry overtimeEntry;
        public event System.Action OnFinalSwarmStarted;
        internal int HudEnemyCount => LivingCountOnField();
        internal int HudEnemyCap => !HordeOnly && !IsOvertime && StagePhase is { } phase
            ? StageRosterLimit(phase)
            : LivingMonsterLimit;

        internal float OvertimeMinutes => Mathf.Max(0f, (spawnElapsedSeconds - CurrentStageDuration) / 60f);
        internal static readonly MonsterSpawnSettings.GhostSettings DefaultGhostSettings = new();
        internal MonsterSpawnSettings.GhostSettings GhostTuning => (spawnSettings ? spawnSettings.ghost : null) ?? DefaultGhostSettings;
        internal float GhostControlCap => GhostTuning.controlCapSeconds *
            (1f - Mathf.Clamp01((OvertimeMinutes - GhostTuning.surgeAtMinute) / Mathf.Max(.01f, GhostTuning.controlDecayMinutes)));
        internal float GhostSurgeSpeed => OvertimeMinutes >= GhostTuning.surgeAtMinute ? GhostTuning.surgeSpeedMultiplier : 1f;

        public bool IsOvertime => spawnSettings && !StageRunComplete && spawnElapsedSeconds >= CurrentStageDuration;

        private void InitializeStage()
        {
            if (!PlayerHuntMode || !spawnSettings) return;
            stageMenu = FindAnyObjectByType<GameMainMenu>(FindObjectsInactive.Include);
            stageCamera = Camera.main;
            PrepareSkullVisuals();
            stageLoot = FindAnyObjectByType<GameData.Player.Script.SurvivorDailyLoot>(FindObjectsInactive.Include);
            var hud = new GameObject("Survivor Stage HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            hud.transform.SetParent(transform, false);
            stageCanvas = hud.GetComponent<Canvas>();
            stageCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            stageCanvas.sortingOrder = 95;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = .5f;
            shrinePrompt = CreateStageLabel("Stage portal prompt", -92, 520, 38, 21);
            chestWorldLabel = new WorldProximityLabel(transform, "Chest price (world)");
            shrineWorldLabel = new WorldProximityLabel(transform, "Boss shrine (world)");
            var combatHud = FindAnyObjectByType<HordeHudController>();
            if (combatHud)
            {
                combatHud.Bind(this, player ? player.GetComponent<PlayerStats>() : null, wallet, stageCanvas);
                FloatingDamagePoolManager.Instance?.Bind(stageCanvas);
            }
            hud.AddComponent<SurvivorPlayHud>().Initialize(this, player, wallet, (RectTransform)stageCanvas.transform, combatHud);
            shrinePrompt.transform.parent.SetAsLastSibling();
        }

        private TMP_Text CreateStageLabel(string name, float y, float width, float height, float fontSize, bool showBackground = true)
        {
            var root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(stageCanvas.transform, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, 1);
            root.anchoredPosition = new Vector2(0,y);
            root.sizeDelta = new Vector2(width,height);
            if (showBackground)
            {
                var background = root.gameObject.AddComponent<Image>();
                background.color = new Color(.06f,.08f,.11f,.87f);
                background.raycastTarget = false;
            }
            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            label.transform.SetParent(root, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.sizeDelta = Vector2.zero;
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            if (!showBackground)
            {
                label.fontStyle = FontStyles.Bold;
                label.outlineColor = new Color32(12, 18, 26, 255);
                label.outlineWidth = .22f;
            }
            return label;
        }

        internal bool ShowsEnemyWorldBars => !restoringWorld && (!stageMenu || !stageMenu.IsOpen) &&
            (!uiCoordinator || !uiCoordinator.BlocksGameplay);
        private HordeHealthBarRenderer legacyHealthBars;

        private void LateUpdate()
        {
            if (!nativeHorde && ShowsEnemyWorldBars && !RunCheckpoint.IsRestoring &&
                (CharacterHealth.HostileWorldBarActors.Count > 0 || CharacterHealth.ActiveSupportAllies.Count > 0))
            {
                if (!stageCamera || !stageCamera.isActiveAndEnabled) stageCamera = Camera.main;
                if (stageCamera)
                {
                    legacyHealthBars ??= new HordeHealthBarRenderer(256);
                    legacyHealthBars.Draw(stageCamera, new Bounds(stageCamera.transform.position, Vector3.one * 74f),
                        null, default, default, gameObject.scene);
                }
            }
            if (skullFight != null && skullFight.meteorRemaining > 0f) DrawSkullMeteor();
            if (!stageCanvas) return;
            stageCanvas.enabled = (!stageMenu || !stageMenu.IsOpen) && (!uiCoordinator || !uiCoordinator.BlocksGameplay);
            if (!stageCanvas.enabled || RunCheckpoint.IsRestoring || restoringWorld)
            {
                chestWorldLabel.Hide();
                shrineWorldLabel.Hide();
                return;
            }
            TickWorldPrompts();
            string prompt = StagePortalPrompt();
            shrinePrompt.transform.parent.gameObject.SetActive(prompt != null);
            if (prompt != null && shrinePrompt.text != prompt) shrinePrompt.text = prompt;
        }

        private void TickWorldPrompts()
        {
            if (!stageCamera || !stageCamera.isActiveAndEnabled) stageCamera = Camera.main;
            if (!stageCamera)
            {
                chestWorldLabel.Hide();
                shrineWorldLabel.Hide();
                return;
            }

            var chest = stageLoot ? stageLoot.NearbyChest() : null;
            if (chest)
                chestWorldLabel.Show(chest.transform, stageCamera, stageLoot.WorldPriceText(),
                    stageLoot.CanAffordNext ? new Color32(255, 218, 125, 255) : new Color32(255, 142, 121, 255));
            else chestWorldLabel.Hide();

            var shrine = !IsOvertime && !StageRunComplete && !RuneStation.PlayerUsesRuneTime &&
                (!UsesStageBossShrines || CanActivateStagePortal)
                ? FindNearbyShrine() : null;
            if (shrine != null)
                shrineWorldLabel.Show(shrine.instance.transform, stageCamera,
                    godBoss ? MiningLocalization.TextKey("SURVIVOR_GOD_ALREADY_ACTIVE", "Boss is already active") :
                        MiningLocalization.TextKey("SURVIVOR_SUMMON_BOSS_WORLD", "Summon Boss"),
                    new Color32(255, 226, 179, 255));
            else shrineWorldLabel.Hide();
        }

        private void TickOvertime(float dt)
        {
            float firstGhost = GhostTuning.startAtMinute * 60f;
            if (!IsOvertime || !spawnSettings.overtimeEnemy || dt <= 0 || spawnElapsedSeconds < firstGhost) return;
            float minutes = OvertimeMinutes;
            float interval = Mathf.Max(Mathf.Max(.1f, spawnSettings.overtimeMinimumInterval),
                spawnSettings.overtimeInterval / (SpawnDifficulty * Mathf.Pow(1.15f, Mathf.Floor(minutes * 4f))));
            overtimeCredit += spawnElapsedSeconds - dt < firstGhost ? interval : dt;
            if (overtimeCredit < interval) return;
            overtimeCredit = 0;
            var entry = GetOvertimeEntry();
            if (entry == null) return;

            int count = ScaledBatchSize(spawnSettings.overtimeBatchSize);
            for (int i = 0; i < count; i++)
                if (!SpawnOne(entry, overtime: true)) break;
        }

        private MonsterSpawnEntry GetOvertimeEntry()
        {
            if (!spawnSettings || !spawnSettings.overtimeEnemy) return null;
            if (overtimeEntry?.prefab != spawnSettings.overtimeEnemy)
                overtimeEntry = monsters.Find(candidate => candidate?.prefab == spawnSettings.overtimeEnemy)
                    ?? new MonsterSpawnEntry { prefab = spawnSettings.overtimeEnemy };
            return overtimeEntry;
        }

        private bool TryGetOvertimeCandidate(out Vector3 position)
        {
            float min = spawnSettings.overtimeMinDistance;
            float max = Mathf.Max(min, spawnSettings.overtimeMaxDistance);
            float angle = Random.Range(0, 2 * Mathf.PI);
            float radius = Mathf.Sqrt(Random.Range(min * min, max * max));
            position = player.transform.position + new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle)) * radius;
            return true;
        }

        private bool IsOffscreen(Vector3 position)
        {
            if (!stageCamera) return true;
            var screen = stageCamera.WorldToViewportPoint(position + Vector3.up * 1.5f);
            return screen.z <= 0 || screen.x < -.03f || screen.x > 1.03f || screen.y < -.03f || screen.y > 1.03f;
        }
    }
}
