using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.U2D;
using Unity.VectorGraphics;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorChestRewardPanel : MonoBehaviour
    {
        private const float RevealSeconds = .65f;
        private const float ReelEntranceSeconds = .18f, RollSeconds = 1.45f, ReelLandingSeconds = .24f;
        private const int ReelSteps = 18;
        private const float ReelColorSeconds = .14f;
        private static readonly Vector2 RollCenter = new(0f, -39f);
        private static readonly Color Ink = new Color32(12, 23, 32, 255);
        private static readonly Color FrameEdge = new Color32(103, 115, 121, 255);
        private static readonly Color SlotFill = new Color32(22, 35, 45, 255);
        private static readonly Color Cream = new(0.97f, 0.94f, 0.86f);
        private static SurvivorChestRewardPanel instance;
        private TMP_FontAsset font;

        private UiPanelCoordinator coordinator;
        private SurvivorDailyLoot loot;
        private SurvivorLootBox box;
        private RectTransform panel;
        private RawImage rarityRays;
        private RectTransform chest, reel;
        private Texture2D readingShade;
        private Button chestButton;
        private Image reelIcon;
        private Color reelTint;
        private AudioSource rollTickSource;
        private int lastReelStep, rewardIndex;
        private bool rolling;
        private DraftRevealAnimator openingFx;
        private RustUpgradeLayout statsView;
        private RectTransform ownedContent;
        private ScrollRect ownedScroll;
        private TMP_Text inventoryTitle, weaponsTitle, abilitiesTitle, ownedEmpty;
        private TMP_Text banishLabel, banishCount, rewardLevel;
        private RawImage[] glints;
        private Texture2D badgeTexture;
        private InventorySlot[] weapons, abilities;
        private Button banish;
        private MiningCardSystem cards;

        private struct InventorySlot
        {
            internal RectTransform root;
            internal Image art;
            internal SVGImage vectorArt;
            internal TMP_Text level;
            internal RectTransform locked;
        }
        private CanvasGroup reveal;
        private Image icon;
        private Button action;
        private Button back;
        private TMP_Text actionLabel;
        private TMP_Text backLabel;
        private TMP_Text heading;
        private TMP_Text rewardName;
        private TMP_Text description;
        private TMP_Text price;
        private SupportUpgradeDefinition reward;
        private CursorLockMode previousLock;
        private bool previousCursor;
        private bool committed;
        private bool failed;
        private bool closing;
        private float elapsed;
        private float closeAt;

        public static bool Show(SurvivorDailyLoot loot, SurvivorLootBox box)
        {
            if (!loot || !box || !box.ReadyToOpen || Time.timeScale <= 0f || RunCheckpoint.IsRestoring)
                return false;

            var coordinator = FindAnyObjectByType<UiPanelCoordinator>();
            if (!coordinator || !coordinator.isActiveAndEnabled || coordinator.BlocksGameplay ||
                loot.HasPendingSupportReward) return false;

            Warm();
            instance.Begin(coordinator, loot, box);
            return true;
        }

        internal static void ShowPending(SurvivorDailyLoot loot)
        {
            if (!loot || !loot.HasPendingSupportReward || !loot.RewardPlayer || !loot.RewardPlayer.Support ||
                !loot.RewardPlayer.Support.CanReceiveReward) return;
            var coordinator = FindAnyObjectByType<UiPanelCoordinator>();
            if (!coordinator || !coordinator.isActiveAndEnabled || coordinator.BlocksGameplay) return;
            Warm();
            instance.Begin(coordinator, loot, null);
            if (loot.AutoRollCourier) instance.RevealReward(loot.PendingSupportReward);
        }

        internal static void Warm()
        {
            if (!instance)
            {
                var canvas = new GameObject("Survivor Chest Modal", typeof(RectTransform),
                    typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.SetActive(false);
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.GetComponent<Canvas>().sortingOrder = 180;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1320, 760);
                // Fit the full panel even on a narrow or short viewport.
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                instance = canvas.AddComponent<SurvivorChestRewardPanel>();
                instance.Build();
            }

        }

        private void Begin(UiPanelCoordinator coordinator, SurvivorDailyLoot loot, SurvivorLootBox box)
        {
            this.coordinator = coordinator;
            this.loot = loot;
            this.box = box;
            reward = null;
            committed = failed = closing = rolling = false;
            shrine = null;
            shrinePlayer = null;
            shrineContent.gameObject.SetActive(false);
            chestContent.gameObject.SetActive(true);
            SetShrineSkin(false);
            panel.localScale = Vector3.one;
            reel.gameObject.SetActive(false);
            elapsed = 0f;
            chest.gameObject.SetActive(true);
            chest.localRotation = Quaternion.identity;
            chest.anchoredPosition = Vector2.zero;
            chest.localScale = Vector3.one;
            reveal.gameObject.SetActive(false);
            rarityRays.gameObject.SetActive(false);
            back.gameObject.SetActive(box);
            back.interactable = true;
            banish.gameObject.SetActive(false);
            price.gameObject.SetActive(true);

            Activate();
            FocusAction();
        }

        private void Activate()
        {
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            gameObject.SetActive(true);
            coordinator.NotifyExternalPanelOpened(panel);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            MiningLocalization.LanguageChanged += RefreshText;
            ownedScroll.verticalNormalizedPosition = 1f;
            RefreshText();
        }

        private void Update()
        {
            if (!coordinator || !coordinator.IsOpenPanel(panel))
            {
                gameObject.SetActive(false);
                return;
            }

            if (closing)
            {
                if (Time.unscaledTime >= closeAt)
                    gameObject.SetActive(false);
                return;
            }

            if (shrineContent.gameObject.activeSelf)
            {
                TickShrineEntrance();
                if (!shrine) Close();
                else if (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                    Gamepad.current?.buttonEast.wasPressedThisFrame == true)
                    ResolveShrine(-1);
                return;
            }

            if (!loot || (!committed && (box
                ? Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                  Gamepad.current?.buttonEast.wasPressedThisFrame == true
                : !loot.HasPendingSupportReward)))
            {
                Close();
                return;
            }

            if (!committed) return;
            if (rolling)
            {
                TickRoll();
                return;
            }
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / RevealSeconds);
            float rise = Mathf.SmoothStep(0f, 1f, t);
            reveal.alpha = rise;
            icon.rectTransform.anchoredPosition = new Vector2(0f, -43f + 6f * Mathf.Sin(elapsed * 3.2f));
            icon.rectTransform.localScale = Vector3.one * Mathf.Lerp(.55f, 1f, rise);
            for (int i = 0; i < glints.Length; i++)
            {
                var color = glints[i].color;
                color.a = rise * (.25f + .55f * Mathf.Pow(Mathf.Sin(elapsed * 2.6f + i * .9f), 2f));
                glints[i].color = color;
            }
            rarityRays.rectTransform.anchoredPosition = icon.rectTransform.anchoredPosition;
            rarityRays.rectTransform.localRotation = Quaternion.Euler(0f, 0f, elapsed * 15f % 360f);
            rarityRays.rectTransform.localScale = Vector3.one * Mathf.Lerp(.48f, 1f, rise);
            if (t >= 1f && !action.interactable && !failed)
            {
                action.interactable = true;
                banish.interactable = loot.SupportBanishesRemaining > 0;
                FocusAction();
            }
        }

        private void PressChest()
        {
            if (closing || committed || !chestButton.IsInteractable()) return;

            if (!box && loot && loot.HasPendingSupportReward)
            {
                RevealReward(loot.PendingSupportReward);
                return;
            }

            if (!loot || !box || !loot.TryOpenFromPanel(box, panel, out SupportUpgradeId id))
            {
                failed = true;
                RefreshText();
                return;
            }

            RevealReward(id);
        }

        private void Resolve(bool discard)
        {
            if (!committed || rolling || closing || elapsed < RevealSeconds || !loot) return;
            if (reward == null || !loot.HasPendingSupportReward || loot.PendingSupportReward != reward.Id)
            {
                // The panel cannot claim a different pending reward than the one it showed.
                Close();
                return;
            }
            if (loot.TryResolveSupportReward(discard))
            {
                if (discard)
                {
                    var audio = FindAnyObjectByType<MiningAudioManager>();
                    if (audio) audio.PlaySupportChestBanishSfx();
                }
                Close();
            }
            else
            {
                failed = true;
                RefreshText();
            }
        }

        private void RevealReward(SupportUpgradeId id)
        {
            committed = true;
            failed = false;
            reward = PlayerSupportUpgrades.Find(id);

            icon.sprite = reward?.Icon;
            icon.enabled = icon.sprite;
            Color tint = RewardTint(reward?.Rarity ?? SupportUpgradeRarity.Common);
            heading.color = tint;
            rarityRays.color = new Color(tint.r, tint.g, tint.b, .78f);

            var revealTier = reward?.Rarity switch
            {
                SupportUpgradeRarity.Rare => RarityTier.Rare,
                SupportUpgradeRarity.Epic => RarityTier.Epic,
                SupportUpgradeRarity.Legendary => RarityTier.Legendary,
                _ => RarityTier.Common
            };
            tint.a = 1f;
            foreach (var glint in glints) glint.color = tint;
            rewardIndex = (int)id;
            elapsed = 0f;
            rolling = true;
            lastReelStep = -1;
            if (rollTickSource)
            {
                var audio = FindAnyObjectByType<MiningAudioManager>();
                if (audio) audio.RegisterSfxSource(rollTickSource);
            }
            chestButton.interactable = false;
            chest.gameObject.SetActive(false);
            back.gameObject.SetActive(false);
            banish.gameObject.SetActive(false);
            price.gameObject.SetActive(false);
            reel.localScale = Vector3.one * .38f;
            PaintReel(0f);
            reel.gameObject.SetActive(true);
            openingFx.PlaySingleChest(revealTier, reelTint);
            RefreshText();
        }

        private void TickRoll()
        {
            elapsed += Time.unscaledDeltaTime;
            float entrance = Mathf.Clamp01(elapsed / ReelEntranceSeconds);
            float settle = 1f - Mathf.Pow(1f - entrance, 3f);
            reel.localScale = Vector3.one * Mathf.Lerp(.38f, 1f, settle);
            float landingAt = RollSeconds - ReelLandingSeconds;
            if (lastReelStep != ReelSteps && elapsed >= landingAt)
            {
                // Reserve a visible beat on the real icon, even after a long frame.
                elapsed = landingAt;
                PaintReel(ReelSteps);
                return;
            }
            if (lastReelStep != ReelSteps)
            {
                float remainder = 1f - Mathf.Clamp01(elapsed / landingAt);
                // Keep the last decoy moving instead of appearing to stop before the landing.
                float progress = 1f - remainder * (.35f + .65f * remainder);
                PaintReel(Mathf.Min(ReelSteps - .001f, ReelSteps * progress));
            }
            if (elapsed < RollSeconds) return;

            rolling = false;
            if (rollTickSource) rollTickSource.Stop();
            openingFx.StopSingleChest();
            reel.gameObject.SetActive(false);
            elapsed = 0f;
            reveal.alpha = 0f;
            reveal.gameObject.SetActive(true);
            var audio = FindAnyObjectByType<MiningAudioManager>();
            if (audio && reward != null) audio.PlaySupportChestRevealSfx();
            rarityRays.rectTransform.anchoredPosition = icon.rectTransform.anchoredPosition;
            rarityRays.gameObject.SetActive(true);
            banish.gameObject.SetActive(true);
            RefreshText();
        }

        private void PaintReel(float position)
        {
            int step = Mathf.FloorToInt(position);
            float pop = 1f - Mathf.Clamp01((position - step) * 2f);
            reelIcon.rectTransform.localScale = Vector3.one * (1f + .12f * pop);
            if (step < ReelSteps)
            {
                // This palette follows the clock, never the committed reward.
                const int tiers = (int)SupportUpgradeRarity.Legendary + 1;
                float cycle = elapsed / ReelColorSeconds;
                int beat = Mathf.FloorToInt(cycle);
                SetReelTint(Color.Lerp(RewardTint((SupportUpgradeRarity)(beat % tiers)),
                    RewardTint((SupportUpgradeRarity)((beat + 1) % tiers)), cycle - beat));
            }
            if (step == lastReelStep) return;

            var definitions = PlayerSupportUpgrades.Definitions;
            int index = (step * 7 + rewardIndex) % definitions.Length;
            var preview = definitions[index];
            if (step == ReelSteps)
            {
                preview = reward ?? preview;
                SetReelTint(RewardTint(preview.Rarity));
            }
            else
            {
                var winningIcon = reward?.Icon;
                for (int offset = 1; offset < definitions.Length &&
                    (preview == reward || (winningIcon && preview.Icon == winningIcon)); offset++)
                    preview = definitions[(index + offset) % definitions.Length];
            }
            reelIcon.sprite = preview.Icon;
            reelIcon.enabled = reelIcon.sprite;
            lastReelStep = step;
            if (step > 0 && step < ReelSteps && rollTickSource && !rollTickSource.isPlaying)
                rollTickSource.Play();
        }

        private void SetReelTint(Color tint)
        {
            reelTint = tint;
            if (openingFx) openingFx.SetSingleChestTint(tint);
        }

        internal static Color RewardTint(SupportUpgradeRarity rarity) => rarity switch
        {
            SupportUpgradeRarity.Rare => new Color32(101, 199, 255, 255),
            SupportUpgradeRarity.Epic => new Color32(223, 132, 255, 255),
            SupportUpgradeRarity.Legendary => new Color32(255, 192, 77, 255),
            _ => new Color32(193, 203, 213, 255)
        };

        private void RefreshText()
        {
            backLabel.SetText(MiningLocalization.Text("Back", "Quay lại"));
            inventoryTitle.SetText(L("SUPPORT_CHEST_INVENTORY", "INVENTORY"));
            weaponsTitle.SetText(L("SUPPORT_CHEST_WEAPONS", "WEAPONS"));
            abilitiesTitle.SetText(L("SUPPORT_CHEST_ABILITIES", "ABILITIES"));
            ownedEmpty.SetText(L("SUPPORT_CHEST_EMPTY", "No abilities owned"));
            banishLabel.SetText(L("SUPPORT_CHEST_BANISH", "BANISH"));
            var player = shrinePlayer ? shrinePlayer : loot ? loot.RewardPlayer : null;
            if (player)
            {
                RefreshInventory(player);
                statsView.RefreshRunSummary(player, player.GetComponent<CharacterHealth>(), player.GetComponent<SurvivorAutoCombat>());
            }
            if (shrineContent.gameObject.activeSelf)
            {
                RefreshShrine();
                return;
            }
            if (loot) banishCount.SetText("{0}", loot.SupportBanishesRemaining);
            action.gameObject.SetActive(committed && !rolling);
            if (rolling)
            {
                heading.SetText(string.Empty);
                action.interactable = false;
                banish.interactable = false;
                return;
            }
            if (committed)
            {
                heading.color = RewardTint(reward?.Rarity ?? SupportUpgradeRarity.Common);
                heading.text = (reward?.RarityLabel ?? MiningLocalization.Text("Reward", "Phần thưởng")).ToUpperInvariant();
                rewardName.text = reward?.Name ?? MiningLocalization.Text("Support upgrade received", "Đã nhận nâng cấp bổ trợ");
                description.text = failed ? L("SUPPORT_CHEST_RETRY", "Reward unavailable. Try again.") : reward?.Description ?? string.Empty;
                if (reward != null && loot && loot.RewardPlayer && loot.RewardPlayer.Support)
                {
                    int level = loot.RewardPlayer.Support.Level(reward.Id);
                    rewardLevel.SetText(L("SUPPORT_CHEST_RANK_UP", "LV. {0} TO {1}"), (float)level, (float)(level + 1));
                }
                actionLabel.SetText(L("SUPPORT_CHEST_TAKE", "TAKE"));
                action.interactable = elapsed >= RevealSeconds && !closing;
                banish.interactable = action.interactable && loot && loot.SupportBanishesRemaining > 0;
                return;
            }

            heading.color = StoneSettings.Gold;
            heading.text = MiningLocalization.Text("Treasure Chest", "Rương Kho Báu");
            if (!box && loot && loot.HasPendingSupportReward)
            {
                price.SetText(string.Empty);
                chestButton.interactable = !closing;
                return;
            }
            string cost = box && box.Prepaid ? L("KITE_PAID", "Paid") : loot ? loot.PriceLabel + " " + MiningLocalization.Text("gold", "vàng") : string.Empty;
            bool affordable = loot && ((box && box.Prepaid) || loot.CanAffordNext);
            price.color = affordable && !failed ? Cream : new Color32(255, 168, 133, 255);
            price.text = !affordable
                ? MiningLocalization.Text("Not enough gold", "Không đủ vàng") + "  ·  " + cost
                : failed ? MiningLocalization.Text("Chest is unavailable", "Rương hiện không mở được") : cost;
            if (loot && !loot.HasSupportChestReward)
                price.SetText(L("SUPPORT_CHEST_UNAVAILABLE", "No support upgrades available"));
            chestButton.interactable = affordable && loot.HasSupportChestReward && !closing;
        }

        private void Close()
        {
            closing = true;
            action.interactable = false;
            back.interactable = false;
            chestButton.interactable = false;
            banish.interactable = false;
            // Keep the modal registered through the Escape frame so gameplay does not open its pause menu.
            closeAt = Time.unscaledTime + 0.08f;
        }

        private void OnDisable()
        {
            MiningLocalization.LanguageChanged -= RefreshText;
            if (panel) panel.localScale = Vector3.one;
            if (openingFx) openingFx.StopSingleChest();
            var events = EventSystem.current;
            if (events && events.currentSelectedGameObject &&
                events.currentSelectedGameObject.transform.IsChildOf(transform))
                events.SetSelectedGameObject(null);

            if (coordinator && coordinator.IsOpenPanel(panel))
            {
                coordinator.NotifyExternalPanelClosed(panel);
                if (!coordinator.BlocksGameplay)
                {
                    Cursor.lockState = previousLock;
                    Cursor.visible = previousCursor;
                }
            }
            coordinator = null;
            loot = null;
            box = null;
            shrine = null;
            shrinePlayer = null;
        }

        private void OnDestroy()
        {
            if (readingShade) Destroy(readingShade);
            if (badgeTexture) Destroy(badgeTexture);
            foreach (var material in shrineShadowMaterials.Values)
                if (material) Destroy(material);
        }

        private void FocusAction()
        {
            var events = EventSystem.current;
            if (!events) return;
            var primary = committed ? action : chestButton;
            events.SetSelectedGameObject(primary.IsInteractable() && primary.gameObject.activeInHierarchy
                ? primary.gameObject : back.gameObject.activeInHierarchy ? back.gameObject : null);
        }

        private void Build()
        {
            // Toy Crank Tick Single by loganzsound (CC0): https://freesound.org/people/loganzsound/sounds/774640/
            var tick = Resources.Load<AudioClip>("SurvivorSupportChestRollTick");
            if (tick)
            {
                rollTickSource = gameObject.AddComponent<AudioSource>();
                rollTickSource.playOnAwake = false;
                rollTickSource.spatialBlend = 0f;
                rollTickSource.volume = .24f;
                rollTickSource.clip = tick;
            }

            var style = UIStyle.Shared;
            font = style && style.bodyFont ? style.bodyFont : TMP_Settings.defaultFontAsset;
            cards = FindAnyObjectByType<MiningCardSystem>(FindObjectsInactive.Include);
            var backdrop = MakeImage(transform, "Input Blocker", Vector2.zero, Vector2.zero,
                new Color(0.005f, 0.015f, 0.045f, 0.76f), true);
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            panel = MakeRect(transform, "Support Chest Reward", Vector2.zero, new Vector2(1320, 638));
            // Fade only behind the offers so the live map remains visible at the periphery.
            var shade=MakeArt(panel,"Reading shade",Vector2.zero,new Vector2(1100,1110));
            var falloff=new Texture2D(96,96,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<96;y++)
            for(int x=0;x<96;x++)
            {
                float radius=Vector2.Distance(new Vector2(x,y),new Vector2(47.5f,47.5f));
                falloff.SetPixel(x,y,new Color(.018f,.035f,.09f,.89f*(1-Mathf.SmoothStep(0,1,(radius-23)/24))));
            }
            falloff.Apply(false,true);
            shade.texture=readingShade=falloff;
            CacheShrineFrames();
            BuildInventory(MakeRewardColumn(0, "Inventory", new Vector2(-456, 0), new Vector2(286, 638)));
            var body = MakeRewardColumn(1, "Reward Stage Frame", Vector2.zero, new Vector2(600, 638));
            var stats = MakeRewardColumn(2, "Stats", new Vector2(479, 0), new Vector2(332, 638));
            statsView = stats.gameObject.AddComponent<RustUpgradeLayout>();
            statsView.BuildChestStats(stats, font);
            BuildShrine(body);
            chestContent = MakeRect(body, "Chest Content", Vector2.zero, Vector2.zero);
            OutpostArt.Stage(chestContent, OutpostStage.Vault, 610, 692, 0, -12);
            var art = MakeImage(chestContent, "Reward Stage", new Vector2(0, -3), new Vector2(474, 480), Ink);
            art.color=Color.clear;
            art.gameObject.AddComponent<RectMask2D>();

            rarityRays = MakeArt(art.transform, "Rarity Rays", RollCenter, new Vector2(470, 470));

            var preview = MakeRect(art.transform, "Chest Model Preview", Vector2.zero, new Vector2(356, 356));
            var previewImage = preview.gameObject.AddComponent<Image>();
            previewImage.sprite = OutpostArt.Get(OutpostSceneArt.Vault);
            previewImage.raycastTarget = true;
            chestButton = preview.gameObject.AddComponent<Button>();
            chestButton.targetGraphic = previewImage;
            chestButton.onClick.AddListener(PressChest);
            chest = preview;
            BuildReel(art.transform);

            heading = MakeLabel(art.transform, "Rarity or Title", new Vector2(0, 193), new Vector2(366, 54), 32);
            if (style && style.Pixel) heading.font = style.Pixel;
            var rewardRect = MakeRect(art.transform, "Reward Reveal", Vector2.zero, Vector2.zero);
            reveal = rewardRect.gameObject.AddComponent<CanvasGroup>();
            rewardName = MakeLabel(rewardRect, "Reward Name", new Vector2(0, 148), new Vector2(422, 44), 32);
            rewardName.enableAutoSizing = true;
            rewardName.fontSizeMin = 16;
            rewardName.fontSizeMax = 32;
            if (style && style.Pixel) rewardName.font = style.Pixel;
            description = MakeLabel(rewardRect, "Reward Description", new Vector2(0, 90), new Vector2(424, 72), 18);
            rewardLevel = MakeLabel(rewardRect, "Level Change", new Vector2(0, 41), new Vector2(250, 24), 14);
            description.textWrappingMode = TextWrappingModes.Normal;
            description.overflowMode = TextOverflowModes.Truncate;
            description.fontStyle = FontStyles.Normal;
            icon = MakeImage(rewardRect, "Reward Icon", new Vector2(0, -43), new Vector2(154, 144), Color.white);
            icon.preserveAspect = true;
            price = MakeLabel(art.transform, "Price or Status", new Vector2(0, -183), new Vector2(340, 52), 28);
            price.enableAutoSizing=true;
            price.fontSizeMax=28;
            price.fontSizeMin=16;



            action = MakeButton(chestContent, "Chest Action", new Vector2(115, -214), new Vector2(205, 46),
                new Color32(27, 119, 188, 255), out actionLabel);
            banish = MakeButton(chestContent, "Banish Reward", new Vector2(-115, -214), new Vector2(205, 46),
                new Color32(101, 35, 52, 255), out banishLabel);
            var badge = MakeRect(banish.transform, "Banish Count Badge", new Vector2(82, 21), new Vector2(31, 31))
                .gameObject.AddComponent<RawImage>();
            badge.texture = badgeTexture = BadgeTexture();
            badge.raycastTarget = false;
            banishCount = MakeLabel(badge.transform, "Remaining", Vector2.zero, new Vector2(30, 28), 16);
            banish.onClick.AddListener(() => Resolve(true));
            back = MakeButton(chestContent, "Back", new Vector2(0, -246), new Vector2(196, 48),
                new Color32(46, 58, 70, 255), out backLabel);
            action.onClick.AddListener(() => Resolve(false));
            back.onClick.AddListener(Close);
            StoneSettings.RewardButton(action, primary: true);
            StoneSettings.RewardButton(banish, destructive: true);
            StoneSettings.RewardButton(back);
            StoneSettings.Trim((Image)back.targetGraphic,Finish.Timber);
            var fxRoot = MakeRect(art.transform, "Chest Opening Animation", RollCenter, new Vector2(590, 550));
            fxRoot.SetAsFirstSibling();
            openingFx = fxRoot.gameObject.AddComponent<DraftRevealAnimator>();
            openingFx.InitializeSingleChest(fxRoot, cards ? cards.GetComponent<DraftRevealAnimator>() : null);
            rarityRays.texture = openingFx.ChestRayTexture;
            glints = new RawImage[8];
            for (int i = 0; i < glints.Length; i++)
            {
                float angle = i * 2.399963f;
                float spread = 93f + 16f * (i % 3);
                Vector2 point = new(Mathf.Cos(angle) * spread, -43f + Mathf.Sin(angle) * 96f);
                glints[i] = MakeRect(rewardRect, "Rarity Sparkle", point, Vector2.one * (11 + i % 4 * 3))
                    .gameObject.AddComponent<RawImage>();
                glints[i].texture = openingFx.ChestSparkTexture;
                glints[i].raycastTarget = false;
            }
            CacheShrineTextShadows();
        }

        private void BuildReel(Transform parent)
        {
            reel = MakeRect(parent, "Upgrade Reel", RollCenter, new Vector2(156, 156));
            reelIcon = MakeImage(reel, "Upgrade Sprite", Vector2.zero, new Vector2(128, 128), Color.white);
            reelIcon.preserveAspect = true;
            reel.gameObject.SetActive(false);
        }

        private void BuildInventory(RectTransform parent)
        {
            inventoryTitle = MakeLabel(parent, "Inventory title", new Vector2(0, 280), new Vector2(250, 41), 23);
            weaponsTitle = MakeLabel(parent, "Weapons title", new Vector2(0, 232), new Vector2(250, 30), 16);
            abilitiesTitle = MakeLabel(parent, "Abilities title", new Vector2(0, 107), new Vector2(250, 30), 16);
            MakeImage(parent, "Inventory divider", new Vector2(0, 130), new Vector2(256, 1), FrameEdge);
            weapons = new InventorySlot[PlayerStats.WeaponSlotLimit];
            for (int i = 0; i < weapons.Length; i++)
            {
                weapons[i] = BuildInventorySlot(parent, new Vector2(-93 + i * 62, 173));
                var locked = MakeRect(weapons[i].root, "Empty Weapon Lock", Vector2.zero, new Vector2(24, 32));
                MakeImage(locked, "Shackle", new Vector2(0, 5), new Vector2(14, 14), FrameEdge);
                MakeImage(locked, "Shackle inset", new Vector2(0, 5), new Vector2(8, 8), SlotFill);
                MakeImage(locked, "Lock body", new Vector2(0, -5), new Vector2(20, 13), FrameEdge);
                MakeImage(locked, "Keyhole", new Vector2(0, -5), new Vector2(3, 6), Ink);
                weapons[i].locked = locked;
            }

            var scroller = MakeImage(parent, "Owned Abilities Scroll", new Vector2(0, -102), new Vector2(252, 380), Color.clear, true);
            ownedScroll = scroller.gameObject.AddComponent<ScrollRect>();
            ownedScroll.horizontal = false;
            ownedScroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = scroller.rectTransform;
            viewport.gameObject.AddComponent<RectMask2D>();
            ownedScroll.viewport = viewport;
            ownedContent = MakeRect(viewport, "Owned Abilities", Vector2.zero, new Vector2(248, 0));
            ownedContent.anchorMin = ownedContent.anchorMax = ownedContent.pivot = new Vector2(.5f, 1f);
            ownedScroll.content = ownedContent;
            ownedEmpty = MakeLabel(viewport, "No abilities", new Vector2(0, 147), new Vector2(238, 48), 14);
            int capacity = PlayerSupportUpgrades.Definitions.Length;
            var runUpgrades = cards ? cards.RunUpgradeData : null;
            if (runUpgrades && runUpgrades.definitions != null)
                foreach (var definition in runUpgrades.definitions)
                    if (definition != null && definition.Ability && !definition.Retired) capacity++;
            abilities = new InventorySlot[capacity];
            for (int i = 0; i < abilities.Length; i++)
                abilities[i] = BuildInventorySlot(ownedContent, Vector2.zero);
        }

        private InventorySlot BuildInventorySlot(Transform parent, Vector2 position)
        {
            var root = MakeRect(parent, "Inventory Slot", position, new Vector2(56, 67));
            var art = MakeImage(root, "Sprite", new Vector2(0, 7), new Vector2(44, 44), Color.white);
            art.preserveAspect = true;
            var vector = MakeRect(root, "Vector", new Vector2(0, 7), new Vector2(44, 44)).gameObject.AddComponent<SVGImage>();
            vector.raycastTarget = false;
            var level = MakeLabel(root, "Level", new Vector2(0, -24), new Vector2(52, 15), 11);
            root.gameObject.SetActive(false);
            return new InventorySlot { root = root, art = art, vectorArt = vector, level = level };
        }

        private void RefreshInventory(PlayerStats player)
        {
            if (!player) return;
            var core = player.CoreData;
            string levelFormat = L("ENERGY_ORB_HUD_LEVEL", "LV. {0}");
            int equipped = 0;
            if (core)
            {
                if (core.energyOrb) ShowSlot(weapons[equipped++], core.energyOrb.icon, player.EnergyOrbLevel, levelFormat);
                if (core.aura && player.AuraLevel > 0) ShowSlot(weapons[equipped++], core.aura.icon, player.AuraLevel, levelFormat);
                if (core.magicRapier && player.RapierLevel > 0) ShowSlot(weapons[equipped++], core.magicRapier.icon, player.RapierLevel, levelFormat);
                if (core.rocket && player.RocketLevel > 0) ShowSlot(weapons[equipped++], core.rocket.icon, player.RocketLevel, levelFormat);
            }
            for (int i = equipped; i < weapons.Length; i++) ShowSlot(weapons[i], null, 0, levelFormat);

            int count = 0;
            var definitions = cards ? cards.RunUpgradeData : null;
            if (definitions && definitions.definitions != null)
                foreach (var definition in definitions.definitions)
                {
                    if (definition == null || !definition.Ability || definition.Retired) continue;
                    int level = player.UpgradeLevel(definition.id);
                    if (level > 0) ShowOwned(definition.icon, level);
                }
            if (player.Support)
                foreach (var definition in PlayerSupportUpgrades.Definitions)
                {
                    int level = player.Support.Level(definition.Id);
                    if (level > 0) ShowOwned(definition.Icon, level);
                }
            for (int i = count; i < abilities.Length && abilities[i].root.gameObject.activeSelf; i++)
                abilities[i].root.gameObject.SetActive(false);
            ownedContent.sizeDelta = new Vector2(248, 7 + 74 * ((count + 3) / 4));
            ownedEmpty.gameObject.SetActive(count == 0);

            void ShowOwned(Sprite art, int level)
            {
                if (count >= abilities.Length) return;
                var slot = abilities[count];
                slot.root.anchorMin = slot.root.anchorMax = new Vector2(.5f, 1f);
                slot.root.anchoredPosition = new Vector2(-93 + count % 4 * 62, -40 - count / 4 * 74);
                ShowSlot(slot, art, level, levelFormat);
                count++;
            }
        }

        private static void ShowSlot(InventorySlot slot, Sprite sprite, int level, string levelFormat)
        {
            slot.root.gameObject.SetActive(true);
            bool vector = sprite && sprite.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color);
            slot.art.sprite = vector ? null : sprite;
            slot.art.enabled = sprite && !vector;
            slot.vectorArt.sprite = vector ? sprite : null;
            slot.vectorArt.enabled = vector;
            slot.level.enabled = level > 0;
            if (level > 0) slot.level.SetText(levelFormat, level);
            if (slot.locked) slot.locked.gameObject.SetActive(level == 0);
        }

        private static RectTransform MakeFrame(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var outer = MakeImage(parent, name, position, size, FrameEdge).rectTransform;
            var recess = MakeImage(outer, "Recess", Vector2.zero, size - Vector2.one * 4,
                new Color32(4, 10, 16, 255)).rectTransform;
            var rim = MakeImage(recess, "Inner Border", Vector2.zero, size - Vector2.one * 10,
                new Color32(57, 72, 82, 255)).rectTransform;
            return MakeImage(rim, "Inset", Vector2.zero, size - Vector2.one * 14, Ink).rectTransform;
        }

        private static Texture2D BadgeTexture()
        {
            const int size = 24;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2(x - 11.5f, y - 11.5f).sqrMagnitude;
                    texture.SetPixel(x, y, d > 140 ? Color.clear : d > 94 ? FrameEdge : Ink);
                }
            texture.Apply(false, true);
            return texture;
        }

        private static string L(string key, string fallback) => MiningLocalization.TextKey(key, fallback);

        private static RawImage MakeArt(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var image = MakeRect(parent, name, position, size).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform MakeRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image MakeImage(Transform parent, string name, Vector2 position, Vector2 size,
            Color color, bool raycast = false)
        {
            var image = MakeRect(parent, name, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private TMP_Text MakeLabel(Transform parent, string name, Vector2 position, Vector2 size, float fontSize)
        {
            var label = MakeRect(parent, name, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            if (font) label.font = font;
            label.fontSize = fontSize;
            label.color = Cream;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * 0.78f;
            label.fontSizeMax = fontSize;
            label.raycastTarget = false;
            return label;
        }

        private Button MakeButton(Transform parent, string name, Vector2 position, Vector2 size,
            Color color, out TMP_Text label)
        {
            var surface = MakeImage(parent, name, position, size, color, true);
            var button = surface.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            label = MakeLabel(surface.transform, "Label", Vector2.zero, size - new Vector2(8, 4), 21);
            return button;
        }
    }
}

