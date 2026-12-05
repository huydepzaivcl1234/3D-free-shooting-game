using System.Collections.Generic;
using GameData.Player.Script;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(10010)]
    internal sealed class SurvivorPlayHud : MonoBehaviour
    {
        private static readonly Vector2 TopLeft = new(0, 1), TopRight = Vector2.one;
        private static readonly Color Dark = new(.08f, .07f, .11f, .86f);
        private static readonly Color HealthRed = new(.92f, .07f, .09f);
        private static readonly Color Silver = new(.61f, .86f, 1);
        private readonly Image[] loadoutIcons = new Image[8];
        private readonly TMP_Text[] loadoutLevels = new TMP_Text[8];
        private readonly TMP_Text[] loadoutNames = new TMP_Text[8];
        private readonly SurvivorUpgradeId[] displayedItems = new SurvivorUpgradeId[8];
        private readonly int[] displayedRanks = new int[8];
        private string loadoutLevelFormat;
        private int shownOrbLevel;
        private MonsterSpawnZone stage;
        private CharacterHealth health;
        private PlayerStats stats;
        private PlayerWallet wallet;
        private AnimationRunMana stamina;
        private SurvivorDailyLoot loot;
        private SurvivorAbilities shield;
        private Rigidbody playerBody;
        private TMP_FontAsset font;
        private RectTransform hud, footBar, npcQuestRow;
        private TMP_Text npcQuestText;
        private RectTransform xp, hp, hpChip, energy, shieldFill, footFill;
        private float shownHp, shownChip, previousHpTarget, hpChipHold;
        private TMP_Text elapsed, gems, gold, kills, difficulty, level, healthLabel, fps, exitState, lanterns, chests;
        private UnityEngine.UI.Image exitBackground;
        private readonly List<SupportUpgradePillar> pillars = new(32);
        private MapFeaturePopulator mapFeatures;
        private string lanternFormat, chestFormat;
        private int exitPresentation = -1;
        private Counter healthCounter, timeCounter, goldCounter, levelCounter, gemCounter, killCounter, difficultyCounter, performanceCounter;
        private Image clockIcon;
        private Sprite clockNormal, clockOvertime;
        private Counter lanternCounter, chestCounter;
        private TMP_Text forestShrinePrompt, forestShrineToast;
        private string activateShrinePrompt;
        private string greedToast, curseToast, succToast;
        private int toastKind = -1, promptMode = -1;
        private readonly MonsterSpawnZone.ChallengeMarker[] challengeMarkerTargets = new MonsterSpawnZone.ChallengeMarker[MonsterSpawnZone.MaxChallengeEnemies];
        private Canvas challengeCanvas;
        private readonly RawImage[] challengeMarkers = new RawImage[MonsterSpawnZone.MaxChallengeEnemies];
        private Texture2D challengeSkull;
        private CanvasGroup curseFlash;
        private int markerCount;
        private float nextMarkerRefresh;

        private struct Counter
        {
            private bool shown;
            private float first, second;

            internal void Set(TMP_Text label, string format, float value, float other = 0f)
            {
                if (shown && first == value && second == other) return;
                shown = true;
                first = value;
                second = other;
                label.SetText(format, value, other);
            }

            internal void Reset() => shown = false;
        }
        private StagePortalVisual portal;
        private float refreshAt, mapRefreshAt, frameTime;
        private bool exitSeen;
        private Camera view;

        private void OnEnable() => MiningLocalization.LanguageChanged += ResetOrbHud;
        private void OnDisable() => MiningLocalization.LanguageChanged -= ResetOrbHud;
        private void ResetOrbHud()
        {
            System.Array.Fill(displayedRanks, -1);
            loadoutLevelFormat = MiningLocalization.TextKey("ENERGY_ORB_HUD_LEVEL", "LV. {0}");
            lanternFormat = MiningLocalization.Text("Charge shrines   {0:0} / {1:0}", "Cột đèn   {0:0} / {1:0}");
            chestFormat = MiningLocalization.Text("Chests   {0:0} / {1:0}", "Rương   {0:0} / {1:0}");
            activateShrinePrompt = MiningLocalization.TextKey("FOREST_SHRINE_ACTIVATE", "[E] Activate");
            greedToast = MiningLocalization.TextKey("FOREST_SHRINE_GREED", "+5% DIFFICULTY");
            curseToast = MiningLocalization.TextKey("FOREST_SHRINE_CURSE", "BOSS CURSE: +1 BOSS");
            succToast = MiningLocalization.TextKey("FOREST_SHRINE_MAGNET", "SUCC! XP MAGNETIZED");
            toastKind = promptMode = -1;
            lanternCounter.Reset();
            chestCounter.Reset();
            exitPresentation = -1;
        }

        internal void Initialize(MonsterSpawnZone owner, CharacterHealth player, PlayerWallet ownerWallet, RectTransform parent,
            bool hasCombatHud)
        {
            stage = owner;
            health = player;
            wallet = ownerWallet;
            if (!health || !health.TryGetComponent(out stats)) return;
            playerBody = health.GetComponent<Rigidbody>();
            stamina = health.GetComponent<AnimationRunMana>();
            shield = health.GetComponent<SurvivorAbilities>();
            loot = FindAnyObjectByType<SurvivorDailyLoot>(FindObjectsInactive.Include);
            mapFeatures = FindAnyObjectByType<MapFeaturePopulator>(FindObjectsInactive.Include);
            ResetOrbHud();
            font = TMP_Settings.defaultFontAsset;

            hud = Rect(parent, "Play HUD", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            hud.anchorMax = Vector2.one;
            if (!hasCombatHud)
            {
                var xpTrack = Plate(Rect(hud, "XP track", TopLeft, TopLeft, Vector2.zero, new Vector2(0, 16)), new Color(.045f,.045f,.06f,.98f));
                xpTrack.rectTransform.anchorMax = Vector2.one;
                xp = Fill(xpTrack.rectTransform, new Color(.03f,.7f,.92f));
                elapsed = Label(hud, "Elapsed time", TopLeft, TopLeft, 18, -31, 143, 32, 25);
                clockNormal = SurvivorHudIcons.Load("Time");
                clockOvertime = SurvivorHudIcons.Load("Overtime");
                clockIcon = SurvivorHudIcons.Attach(elapsed, clockNormal, 25f);
                gold = Label(hud, "Gold balance", TopLeft, TopLeft, 328, -31, 155, 32, 25);
                gold.color = new Color(1f,.85f,.38f);
                SurvivorHudIcons.Attach(gold, SurvivorHudIcons.Load("Gold"), 24f);
                level = Label(hud, "Level", TopRight, TopRight, -18, -28, 180, 42, 37, TextAlignmentOptions.MidlineRight);
            }
            gems = Label(hud, "Gem balance", TopLeft, TopLeft, hasCombatHud ? 18 : 168, -31, 156, 32, 25);
            kills = Label(hud, "Kills", TopLeft, TopLeft, hasCombatHud ? 174 : 484, -31, 133, 32, 25);
            SurvivorHudIcons.Attach(kills, SurvivorHudIcons.Load("Kill"), 25f);
            difficulty = Label(hud, "Difficulty", TopLeft, TopLeft, hasCombatHud ? 298 : 618, -31, 118, 32, 22);
            SurvivorHudIcons.Attach(difficulty, SurvivorHudIcons.Load("Difficulty"), 25f);
            gems.color = Silver;

            var healthTrack = Rect(hud, "Player HP", TopLeft, TopLeft, new Vector2(18,-79), new Vector2(252,30));
            Plate(healthTrack, Dark);
            hpChip = Fill(healthTrack, new Color(.95f, .68f, .36f, 1f));
            hp = Fill(healthTrack, HealthRed);
            shownHp = shownChip = previousHpTarget = Mathf.Clamp01(health.Health / health.MaxHealth);
            shieldFill = Fill(healthTrack, Silver);
            healthLabel = Label(healthTrack, "HP text", TopLeft, TopLeft, 0, 0, 252, 30, 19, TextAlignmentOptions.Center);

            var staminaTrack = Rect(hud, "Player stamina", TopLeft, TopLeft, new Vector2(18,-116), new Vector2(252,6));
            Plate(staminaTrack, Dark);
            energy = Fill(staminaTrack, new Color(.7f,.54f,.95f));

            for (int i = 0; i < 8; i++)
            {
                var cell = Rect(hud, (i < 4 ? "Weapon slot " : "Tome slot ") + (i % 4 + 1), TopLeft, TopLeft,
                    new Vector2(18 + (i % 4) * 61, -138 - (i / 4) * 60), new Vector2(55,55));
                Plate(cell, new Color(.12f,.09f,.17f,.57f));
                var icon = Plate(Rect(cell,"Icon", TopLeft, TopLeft, new Vector2(9,-2), new Vector2(37,36)), Color.white);
                icon.preserveAspect = true;
                var name = Label(cell,"Ability",TopLeft,TopLeft,2,0,51,33,15,TextAlignmentOptions.Center);
                name.textWrappingMode = TextWrappingModes.Normal;
                name.enableAutoSizing = true;
                name.fontSizeMin = 9;
                name.fontSizeMax = 15;
                name.overflowMode = TextOverflowModes.Ellipsis;
                icon.enabled = false;
                loadoutIcons[i] = icon;
                loadoutNames[i] = name;
                loadoutLevels[i] = Label(cell,"Slot level",TopLeft,TopLeft,0,-34,55,20,14,TextAlignmentOptions.Center);
            }

            var objective = Rect(hud, "Exit objective", TopLeft, TopLeft, new Vector2(18,-264), new Vector2(300,32));
            exitBackground = Plate(objective, Dark);
            exitState = Label(objective, "Exit status", TopLeft, TopLeft, 8, 0, 286, 32, 20);

            npcQuestRow = Rect(hud, "NPC quest tracker", TopLeft, TopLeft, new Vector2(18, -302), new Vector2(300, 32));
            Plate(npcQuestRow, Dark);
            npcQuestText = Label(npcQuestRow, "Active NPC quests", TopLeft, TopLeft, 8, -4, 284, 24, 18);
            npcQuestText.textWrappingMode = TextWrappingModes.Normal;
            npcQuestRow.gameObject.SetActive(false);

            var progress = Rect(hud, "Map progress", Vector2.right, Vector2.right, new Vector2(-19,115), new Vector2(252,101));
            Plate(progress, Dark);
            lanterns = ProgressRow(progress, -6);
            chests = ProgressRow(progress, -68);
            fps = Label(hud, "Performance and speed", Vector2.zero, Vector2.zero, 18, 14, 185, 51, 20, TextAlignmentOptions.BottomLeft);
            footBar = Rect(hud,"Player foot HP",Vector2.zero,new Vector2(.5f,.5f),Vector2.zero,new Vector2(48,5));
            Plate(footBar, Dark);
            footFill = Fill(footBar, HealthRed);

            HideOldVitals();
            if (stats.Support) SupportUpgradeHud.MountPlayHud(stats.Support, hud);
            var centerTop = new Vector2(.5f,1f);
            forestShrinePrompt = Label(hud,"Forest shrine interaction",centerTop,centerTop,-160,-175,320,36,23,TextAlignmentOptions.Center);
            forestShrineToast = Label(hud,"Shrine result",centerTop,centerTop,-220,-202,440,38,26,TextAlignmentOptions.Center);
            var flash = Rect(hud,"Boss curse flash",Vector2.zero,Vector2.zero,Vector2.zero,Vector2.zero);
            flash.anchorMax = Vector2.one;
            flash.SetAsFirstSibling();
            curseFlash = flash.gameObject.AddComponent<CanvasGroup>();
            curseFlash.blocksRaycasts = false;
            curseFlash.alpha = 0f;
            var ink = new Color(.62f,.05f,.08f,.36f);
            var top = Plate(Rect(flash,"Upper edge",new Vector2(0,1),new Vector2(.5f,1),Vector2.zero,new Vector2(0,17)),ink);
            top.rectTransform.anchorMax = Vector2.one;
            var bottom = Plate(Rect(flash,"Lower edge",Vector2.zero,new Vector2(.5f,0),Vector2.zero,new Vector2(0,17)),ink);
            bottom.rectTransform.anchorMax = Vector2.right;
            var left = Plate(Rect(flash,"Left edge",Vector2.zero,new Vector2(0,.5f),Vector2.zero,new Vector2(17,0)),ink);
            left.rectTransform.anchorMax = Vector2.up;
            var right = Plate(Rect(flash,"Right edge",Vector2.right,new Vector2(1,.5f),Vector2.zero,new Vector2(17,0)),ink);
            right.rectTransform.anchorMax = Vector2.one;
            BuildChallengeMarkers();
            SurvivorMinimapHud.Attach(player.transform, hud);
            ArrangeStatsButton();
            Refresh();
        }

        private void ArrangeStatsButton()
        {
            var canvas = health.HealthBar ? health.HealthBar.GetComponentInParent<Canvas>(true) : null;
            var button = canvas ? canvas.rootCanvas.transform.Find("Player Stats Button") as RectTransform : null;
            if (!button) return;
            button.anchorMin = button.anchorMax = button.pivot = Vector2.zero;
            button.anchoredPosition = new Vector2(18f, 73f);
            button.sizeDelta = new Vector2(94f, 26f);
            if (button.TryGetComponent<UnityEngine.UI.Image>(out var graphic)) graphic.color = Dark;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                label.color = Color.white;
                label.fontSize = 15;
            }
        }

        private void HideOldVitals()
        {
            if (!health.HealthBar) return;
            var current = health.HealthBar;
            while (current.parent && current.name != "Player Vitals Panel" &&
                !current.parent.GetComponent<Canvas>()) current = current.parent;
            var group = current.TryGetComponent<CanvasGroup>(out var existing) ? existing : current.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.blocksRaycasts = false;
        }

        private void LateUpdate()
        {
            RefreshForestShrines();
            if (!hud) return;
            float dt = Time.unscaledDeltaTime;
            TickHealthBars(Time.deltaTime);
            if (dt > 0) frameTime = frameTime <= 0 ? dt : Mathf.Lerp(frameTime, dt, .1f);
            if (Time.unscaledTime >= refreshAt)
            {
                refreshAt = Time.unscaledTime + .13f;
                Refresh();
            }
            if (!view) view = Camera.main;
            if (!view) return;
            Vector3 screen = view.WorldToScreenPoint(health.transform.position + Vector3.up * .07f);
            bool visible = health.Health > 0 && screen.z > 0 && RectTransformUtility.RectangleContainsScreenPoint(hud, screen);
            if (footBar.gameObject.activeSelf != visible) footBar.gameObject.SetActive(visible);
            if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, screen, null, out var point))
                footBar.anchoredPosition = point - hud.rect.min + Vector2.down * 10f;
        }

        private void BuildChallengeMarkers()
        {
            string[] rows = { "..######..", ".########.", "##########", "##..##..##",
                "##..##..##", "##########", "..##..##..", "..######..", "...#.#...." };
            challengeCanvas = hud.GetComponentInParent<Canvas>()?.rootCanvas;
            challengeSkull = new Texture2D(10, rows.Length, TextureFormat.RGBA32, false)
            {
                name = "Challenge skull",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < 10; x++)
                    challengeSkull.SetPixel(x, rows.Length-1-y, rows[y][x] == '#' ? Color.white : Color.clear);
            challengeSkull.Apply(false,true);
            for (int i=0; i<challengeMarkers.Length; i++)
            {
                var marker = Rect(hud,"Challenge enemy marker",Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,new Vector2(24,22))
                    .gameObject.AddComponent<RawImage>();
                marker.raycastTarget = false;
                marker.texture = challengeSkull;
                marker.color = new Color(.85f,.40f,1f);
                marker.enabled = false;
                challengeMarkers[i] = marker;
            }
        }

        private void RefreshChallengeMarkers()
        {
            if (!stage.HasChallengeEnemies)
            {
                for (int i=0; i<markerCount; i++) challengeMarkers[i].enabled = false;
                markerCount = 0;
                nextMarkerRefresh = 0f;
                return;
            }
            if (!view) view = Camera.main;
            if (!view) return;
            if (Time.unscaledTime >= nextMarkerRefresh)
            {
                nextMarkerRefresh = Time.unscaledTime + .065f;
                markerCount = stage.CopyChallengeMarkers(challengeMarkerTargets);
            }
            Camera uiCamera = challengeCanvas && challengeCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? challengeCanvas.worldCamera : null;
            for (int i=0; i<challengeMarkers.Length; i++)
            {
                var marker = challengeMarkers[i];
                if (i >= markerCount || !stage.TryGetChallengeMarkerPosition(challengeMarkerTargets[i], out var world))
                {
                    if (marker.enabled) marker.enabled = false;
                    continue;
                }
                Vector3 screen = view.WorldToScreenPoint(world);
                bool visible = screen.z > 0f && view.pixelRect.Contains(screen);
                Vector2 local = default;
                visible = visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, screen, uiCamera, out local);
                if (visible) marker.rectTransform.anchoredPosition = local - hud.rect.center;
                if (marker.enabled != visible) marker.enabled = visible;
            }
        }

        private void OnDestroy()
        {
            if (challengeSkull) Destroy(challengeSkull);
        }

        private void RefreshForestShrines()
        {
            if (!stage || !forestShrinePrompt) return;
            RefreshChallengeMarkers();
            var shrine = mapFeatures ? mapFeatures.NearbyForestShrine : null;
            int mode = shrine && shrine.Kind != ForestShrineKind.Challenge && !shrine.ChargesOnEnter && !shrine.IsClaimed ? 1 : 0;
            if (mode != promptMode)
            {
                promptMode = mode;
                forestShrinePrompt.enabled = mode != 0;
                if (mode == 1) forestShrinePrompt.SetText(activateShrinePrompt);
            }
            float remaining = stage.ShrineNoticeRemaining;
            curseFlash.alpha = stage.ShrineNotice == ForestShrineKind.Bloody ? Mathf.Clamp01((remaining-1.55f)/.45f) : 0f;
            forestShrineToast.enabled = remaining > 0f;
            if (!forestShrineToast.enabled) return;
            if (toastKind != (int)stage.ShrineNotice)
            {
                toastKind = (int)stage.ShrineNotice;
                forestShrineToast.SetText(stage.ShrineNotice switch
                {
                    ForestShrineKind.Greed => greedToast,
                    ForestShrineKind.Bloody => curseToast,
                    ForestShrineKind.Succ => succToast,
                    _ => string.Empty
                });
                forestShrineToast.color = stage.ShrineNotice is ForestShrineKind.Greed or ForestShrineKind.Bloody
                    ? new Color(1f,.36f,.22f) : new Color(.88f,.65f,1f);
            }
            forestShrineToast.canvasRenderer.SetAlpha(Mathf.Clamp01(remaining * 2f));
            var position = forestShrineToast.rectTransform.anchoredPosition;
            position.y = -202f + (2f-remaining)*18f;
            forestShrineToast.rectTransform.anchoredPosition = position;
        }

        private void TickHealthBars(float dt)
        {
            float max = Mathf.Max(1f, health.MaxHealth);
            float shieldValue = (shield ? shield.Shield : 0f) + (stats.Support ? stats.Support.TemporaryShield : 0f);
            float target = health.Health / (max + shieldValue);
            if (target < previousHpTarget) hpChipHold = .12f;
            previousHpTarget = target;
            shownHp = Mathf.MoveTowards(shownHp, target, 5f * dt);
            hpChipHold = Mathf.Max(0f, hpChipHold - dt);
            if (hpChipHold == 0f) shownChip = Mathf.MoveTowards(shownChip, target, 1.8f * dt);
            shownChip = Mathf.Max(shownHp, shownChip);
            SetFill(hp, shownHp);
            SetFill(hpChip, shownChip);
            SetFill(shieldFill, shownHp + shieldValue / (max + shieldValue), shownHp);
            SetFill(footFill, shownHp * (max + shieldValue) / max);
        }

        private void Refresh()
        {
            float max = Mathf.Max(1f, health.MaxHealth);
            if (xp) SetFill(xp, stats.ExperienceProgress);
            if (stamina) SetFill(energy, stamina.CurrentMana / stamina.MaximumMana);
            healthCounter.Set(healthLabel, "{0:0}/{1:0}", Mathf.Ceil(health.Health), Mathf.Ceil(max));
            if (elapsed)
            {
                int time = Mathf.FloorToInt(stage.SpawnElapsedSeconds);
                timeCounter.Set(elapsed, "{0:00}:{1:00}", time / 60, time % 60);
                SurvivorHudIcons.SetClock(clockIcon, clockNormal, clockOvertime, stage.IsOvertime);
                goldCounter.Set(gold, "{0:0}", Mathf.Round(wallet ? wallet.CurrentMoney : 0));
                levelCounter.Set(level, "LVL {0:0}", stats.Level);
            }
            gemCounter.Set(gems, "GEM {0:#,##0}", wallet ? wallet.CurrentGems : 0);
            killCounter.Set(kills, "{0:0}", stage.SpawnKills);
            difficultyCounter.Set(difficulty, "{0:0.0}%", Mathf.Round(stage.Difficulty * 1000f) * .1f);
            Vector3 velocity = playerBody ? playerBody.linearVelocity : Vector3.zero;
            performanceCounter.Set(fps, "FPS  {0:0}\nSPD  {1:0.0}", frameTime > 0 ? Mathf.Round(1 / frameTime) : 0,
                Mathf.Round(new Vector2(velocity.x, velocity.z).magnitude * 10f) * .1f);

            RefreshLoadoutSlots();
            if (Time.unscaledTime >= mapRefreshAt)
            {
                mapRefreshAt = Time.unscaledTime + 1f;
                if (!mapFeatures) mapFeatures = FindAnyObjectByType<MapFeaturePopulator>(FindObjectsInactive.Include);
                if (mapFeatures)
                {
                    mapFeatures.GetChargeShrines(pillars);
                    portal = mapFeatures.StagePortal;
                }
                if (!loot) loot = FindAnyObjectByType<SurvivorDailyLoot>(FindObjectsInactive.Include);
            }
            if (!stage.UsesStageBossShrines && portal &&
                (portal.transform.position - health.transform.position).sqrMagnitude < 196f) exitSeen = true;
            bool exitOpen = stage.UsesStageBossShrines ? stage.StageExitReady : stage.IsOvertime;
            int presentation = exitOpen ? 2 : exitSeen ? 1 : 0;
            if (exitPresentation != presentation)
            {
                exitPresentation = presentation;
                exitBackground.color = presentation != 0 ? new Color(.04f,.31f,.13f,.90f) : Dark;
                exitState.SetText(exitOpen ? MiningLocalization.Text("✓  Exit open", "✓  Cổng thoát đã mở")
                    : exitSeen ? MiningLocalization.Text("✓  Find the exit", "✓  Tìm cổng thoát")
                    : MiningLocalization.Text("–  Find the exit", "–  Tìm cổng thoát"));
            }
            RefreshNpcQuest();
            int used = 0;
            foreach (var pillar in pillars) if (pillar && pillar.IsClaimed) used++;
            lanternCounter.Set(lanterns, lanternFormat, used, pillars.Count);
            int collected = loot ? loot.CollectedBoxCount : 0;
            int total = loot ? loot.TotalBoxCount : 0;
            chestCounter.Set(chests, chestFormat, collected, total);
        }

        private void RefreshNpcQuest()
        {
            string progress = stage.ActiveNpcQuestProgress;
            bool visible = !string.IsNullOrEmpty(progress);
            if (npcQuestRow.gameObject.activeSelf != visible)
                npcQuestRow.gameObject.SetActive(visible);
            if (!visible || npcQuestText.text == progress) return;

            npcQuestText.text = progress;
            float height = Mathf.Ceil(npcQuestText.GetPreferredValues(progress, npcQuestText.rectTransform.rect.width, 0).y);
            npcQuestText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            npcQuestRow.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 8f);
        }

        private TMP_Text ProgressRow(RectTransform progress, float y)
        {
            var body = Rect(progress,"Map counter", TopLeft, TopLeft,new Vector2(6,y),new Vector2(240,28));
            Plate(body,new Color(.23f,.21f,.26f,.7f));
            return Label(body, "Value", TopLeft, TopLeft, 9, 0, 220, 28, 17);
        }

        private TMP_Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pivot,
            float x, float y, float width, float height, float size, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            var label = Rect(parent, name, anchor, pivot, new Vector2(x,y), new Vector2(width,height)).gameObject.AddComponent<TextMeshProUGUI>();
            if (font) label.font = font;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.outlineColor = new Color32(12,10,16,255);
            label.outlineWidth = .18f;
            return label;
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = at;
            return rect;
        }

        private static UnityEngine.UI.Image Plate(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform Fill(RectTransform parent, Color color) =>
            Plate(Rect(parent,"Fill",Vector2.zero,Vector2.zero,Vector2.zero,Vector2.zero),color).rectTransform;

        private static void SetFill(RectTransform rect, float end, float start = 0)
        {
            var min = new Vector2(Mathf.Clamp01(start), 0f);
            var max = new Vector2(Mathf.Clamp01(end), 1f);
            if (rect.anchorMin != min) rect.anchorMin = min;
            if (rect.anchorMax != max) rect.anchorMax = max;
        }
        private void RefreshLoadoutSlots()
        {
            var core = stats.CoreData;
            if (!core) return;
            for (int i = 0; i < 8; i++)
            {
                var id = i == 0 && core.energyOrb ? SurvivorUpgradeId.OrbRank :
                    i == 1 && core.aura && stats.AuraLevel > 0 ? SurvivorUpgradeId.AuraRank :
                    i == 2 && core.magicRapier && stats.RapierLevel > 0 ? SurvivorUpgradeId.RapierRank :
                    i == 3 && core.rocket && stats.RocketLevel > 0 ? SurvivorUpgradeId.RocketRank :
                    i >= 4 ? stats.EquippedBlessing(i - 4) : SurvivorUpgradeId.Count;
                int rank = stats.LoadoutLevel(id);
                if (displayedRanks[i] == rank && displayedItems[i] == id) continue;
                displayedItems[i] = id;
                displayedRanks[i] = rank;
                var blessing = i >= 4 && rank > 0 ? stats.FindBlessing(id) : null;
                Sprite icon = id == SurvivorUpgradeId.OrbRank ? core.energyOrb.icon :
                    id == SurvivorUpgradeId.AuraRank ? core.aura.icon : id == SurvivorUpgradeId.RapierRank ? core.magicRapier.icon : id == SurvivorUpgradeId.RocketRank ? core.rocket.icon : blessing ? blessing.icon : null;
                loadoutIcons[i].sprite = icon;
                loadoutIcons[i].enabled = icon;
                loadoutNames[i].text = icon || rank == 0 ? "" : blessing ? blessing.DisplayName :
                    id == SurvivorUpgradeId.AuraRank ? MiningLocalization.TextKey("DRAFT_AURA", "Aura") : id == SurvivorUpgradeId.RapierRank ? MagicRapierWeaponData.DisplayName : id == SurvivorUpgradeId.RocketRank ? RocketWeaponData.DisplayName : EnergyOrbWeaponData.Name;
                if (rank > 0) loadoutLevels[i].SetText(loadoutLevelFormat ?? "LV. {0}", rank);
                else loadoutLevels[i].text = "";
            }
        }
    }
}

