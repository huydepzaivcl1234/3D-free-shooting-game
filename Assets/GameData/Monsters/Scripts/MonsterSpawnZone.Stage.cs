using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class MonsterSpawnZone
    {
        private float overtimeCredit;
        private Canvas stageCanvas;
        private TMP_Text shrinePrompt;
        private Camera stageCamera;
        private GameMainMenu stageMenu;
        private GameData.Player.Script.SurvivorDailyLoot stageLoot;
        private WorldProximityLabel chestWorldLabel, shrineWorldLabel;
        private MonsterSpawnEntry overtimeEntry;
        public event System.Action OnFinalSwarmStarted;
        internal int HudEnemyCount => LivingCountOnField();
        internal int HudEnemyCap => !HordeOnly && RegularStageWavesActive && StagePhase is { } phase
            ? StageRosterLimit(phase)
            : LivingMonsterLimit;

        internal float OvertimeMinutes => Mathf.Max(0f, (spawnElapsedSeconds - CurrentStageDuration) / 60f);
        internal static readonly MonsterSpawnSettings.GhostSettings DefaultGhostSettings = new();
        internal MonsterSpawnSettings.GhostSettings GhostTuning => (spawnSettings ? spawnSettings.ghost : null) ?? DefaultGhostSettings;
        internal float GhostControlCap => GhostTuning.controlCapSeconds *
            (1f - Mathf.Clamp01((OvertimeMinutes - GhostTuning.surgeAtMinute) / Mathf.Max(.01f, GhostTuning.controlDecayMinutes)));
        internal float GhostSurgeSpeed => OvertimeMinutes >= GhostTuning.surgeAtMinute ? GhostTuning.surgeSpeedMultiplier : 1f;

        public bool IsOvertime => spawnSettings && !StageRunComplete && spawnElapsedSeconds >= CurrentStageDuration;
        private float GhostWaveStartSeconds => Mathf.Max(CurrentStageDuration, GhostTuning.startAtMinute * 60f);
        private bool IsPreGhostRegularWave => UsesStageDirector && IsOvertime && spawnSettings.overtimeEnemy &&
            spawnElapsedSeconds < GhostWaveStartSeconds;
        private bool RegularStageWavesActive => !StageRunComplete && (!IsOvertime || IsPreGhostRegularWave);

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
            chestWorldLabel = new WorldProximityLabel(transform, "Chest price (world)", withBubble: true);
            shrineWorldLabel = new WorldProximityLabel(transform, "Shrine interaction (world)");
            bossShrineFeatures = FindAnyObjectByType<MapFeaturePopulator>();
            var combatHud = FindAnyObjectByType<HordeHudController>();
            if (combatHud)
            {
                combatHud.Bind(this, player ? player.GetComponent<PlayerStats>() : null, wallet, stageCanvas);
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
            if (stageLoot && stageLoot.CourierReplying)
                chestWorldLabel.Show(stageLoot.CourierAnchor, stageCamera,
                    MiningLocalization.TextKey("KITE_GOING", "I'm going!"), new Color32(138, 255, 250, 255), reply: true);
            else if (chest)
                chestWorldLabel.Show(chest.transform, stageCamera, stageLoot.WorldPriceText(chest),
                    chest.Prepaid || stageLoot.CanAffordNext ? new Color32(255, 218, 125, 255) : new Color32(255, 142, 121, 255));
            else if (stageLoot && stageLoot.NearbyFreeChestVisual() is { } freeChest)
                chestWorldLabel.Show(freeChest, stageCamera,
                    MiningLocalization.TextKey("SURVIVOR_CHEST_VIEW_PROMPT", "[E]  View chest"),
                    new Color32(255, 218, 125, 255));
            else if (stageLoot && stageLoot.NearbyPhone() is { } booth)
                chestWorldLabel.Show(booth, stageCamera, stageLoot.PhonePrompt(),
                    new Color32(154, 255, 242, 255), centered: true);
            else if (stageLoot && stageLoot.CanTalkToCourier)
                chestWorldLabel.Show(stageLoot.CourierAnchor, stageCamera,
                    MiningLocalization.TextKey("KITE_TALK", "[E] Courier"), new Color32(255, 218, 125, 255));
            else chestWorldLabel.Hide();

            var forest = bossShrineFeatures ? bossShrineFeatures.NearbyForestShrine : null;
            var boss = FocusedBossShrine();
            Transform target = boss != null ? boss.instance.transform :
                forest && forest.NeedsActivation ? forest.transform : null;
            if (target && CanFocusShrine)
                shrineWorldLabel.Show(target, stageCamera,
                    boss != null && HasActiveShrineBoss ? MiningLocalization.TextKey("SURVIVOR_GOD_ALREADY_ACTIVE", "Boss is already active") :
                        MiningLocalization.TextKey("FOREST_SHRINE_ACTIVATE", "[E] Activate"),
                    new Color32(255, 226, 179, 255), centered: true);
            else shrineWorldLabel.Hide();
        }

        private const int BlackGhostSpawnsPerFrame = 24;
        private const float BlackGhostSpawnsPerSecond = 300f;
        private const float GhostSpawnsPerMinuteRamp = 35f;
        private const float GhostRefillTargetSeconds = 4f;

        private bool OvertimeSaturatesField => spawnElapsedSeconds >= GhostTuning.blackAtMinute * 60f;

        private float GhostRate
        {
            get
            {
                if (!spawnSettings || !spawnSettings.overtimeEnemy || !IsOvertime || SkullCutoffReached ||
                    spawnElapsedSeconds < GhostWaveStartSeconds) return 0f;

                float whiteRate = spawnSettings.GhostsPerSecond((spawnElapsedSeconds - GhostWaveStartSeconds) / 60f, SpawnDifficulty);
                if (!OvertimeSaturatesField) return whiteRate;

                float minutesSinceBlack = spawnElapsedSeconds / 60f - GhostTuning.blackAtMinute;
                return Mathf.Max(whiteRate, (BlackGhostSpawnsPerSecond + minutesSinceBlack * GhostSpawnsPerMinuteRamp) * SpawnDifficulty);
            }
        }

        private int PlanOvertimeSpawns(float dt, int room, out float period)
        {
            period = 0f;
            float rate = GhostRate;
            if (dt <= 0f || rate <= 0f) return 0;
            if (room <= 0) { overtimeCredit = 0f; return 0; }

            bool refill = OvertimeSaturatesField;
            int perFrame = refill ? BlackGhostSpawnsPerFrame : StageSpawnsPerFrame;
            if (refill) rate = Mathf.Max(rate, room / GhostRefillTargetSeconds);
            period = 1f / rate;

            // Keep the white opening batch and discard any debt beyond one frame of work.
            int burst = Mathf.Min(StageSpawnsPerFrame, ScaledBatchSize(spawnSettings.overtimeBatchSize));
            overtimeCredit = !refill && spawnElapsedSeconds - dt < GhostWaveStartSeconds
                ? burst * period : Mathf.Min(overtimeCredit + dt, perFrame * period);

            return Mathf.Min(Mathf.Min(room, perFrame), Mathf.FloorToInt(overtimeCredit * rate + .00001f));
        }

        private void TickOvertime(float dt)
        {
            int count = PlanOvertimeSpawns(dt, LivingMonsterLimit - LivingCountOnField(), out float period);
            if (count <= 0) return;
            var entry = GetOvertimeEntry();
            for (int i = 0; i < count; i++)
            {
                if (!SpawnOne(entry, overtime: true)) break;
                overtimeCredit = Mathf.Max(0f, overtimeCredit - period);
            }
        }

        private MonsterSpawnEntry GetOvertimeEntry()
        {
            if (!spawnSettings || !spawnSettings.overtimeEnemy) return null;
            if (overtimeEntry?.prefab != spawnSettings.overtimeEnemy)
                overtimeEntry = monsters.Find(candidate => candidate?.prefab == spawnSettings.overtimeEnemy)
                    ?? new MonsterSpawnEntry { prefab = spawnSettings.overtimeEnemy };
            return overtimeEntry;
        }

        private bool TryGetOvertimeCandidate(out Vector3 position, bool widenSearch)
        {
            float min = spawnSettings.overtimeMinDistance;
            float max = Mathf.Max(min, spawnSettings.overtimeMaxDistance);
            if (widenSearch)
            {
                // Give a blocked late wave more valid ground without spawning outside the recycle radius.
                float outer = max + 18f;
                if (hordeDespawnRadius > 0f) outer = Mathf.Min(outer, hordeDespawnRadius - 4f);
                max = Mathf.Max(max, outer);
            }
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
