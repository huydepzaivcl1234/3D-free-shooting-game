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
        private const float ReelEntranceSeconds = .18f, RollSeconds = 1.45f;
        private const int ReelSteps = 18;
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
        private Button chestButton;
        private Image reelIcon, reelBorder;
        private AudioSource rollTickSource;
        private int lastReelStep, rewardIndex;
        private bool rolling;
        private DraftRevealAnimator openingFx;
        private RarityTier revealTier;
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
            internal Image frame, inset, art;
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

            var coordinator = FindFirstObjectByType<UiPanelCoordinator>();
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
            chest.anchoredPosition = new Vector2(0f, -68f);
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

        private void PressAction()
        {
            if (closing || !action.interactable) return;
            if (committed)
            {
                Resolve(false);
                return;
            }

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

            revealTier = reward?.Rarity switch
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
            openingFx.PlaySingleChest(revealTier);
            RefreshText();
        }

        private void TickRoll()
        {
            elapsed += Time.unscaledDeltaTime;
            float entrance = Mathf.Clamp01(elapsed / ReelEntranceSeconds);
            float settle = 1f - Mathf.Pow(1f - entrance, 3f);
            reel.localScale = Vector3.one * Mathf.Lerp(.38f, 1f, settle);
            float t = Mathf.Clamp01(elapsed / RollSeconds);
            float remainder = 1f - t;
            PaintReel(ReelSteps * (1f - remainder * remainder * remainder));
            if (t < 1f) return;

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
            if (step == lastReelStep) return;

            var definitions = PlayerSupportUpgrades.Definitions;
            int index = (step * 7 + rewardIndex) % definitions.Length;
            var preview = definitions[index];
            if (step == ReelSteps && reward != null) preview = reward;
            else if (preview == reward) preview = definitions[(index + 1) % definitions.Length];
            reelIcon.sprite = preview.Icon;
            reelIcon.enabled = reelIcon.sprite;
            reelBorder.color = RewardTint(preview.Rarity);
            lastReelStep = step;
            if (step > 0 && step < ReelSteps && rollTickSource && !rollTickSource.isPlaying)
                rollTickSource.Play();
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
            if (rolling)
            {
                heading.SetText(L("SUPPORT_CHEST_ROLLING", "ROLLING UPGRADE"));
                heading.color = Cream;
                actionLabel.SetText(L("SUPPORT_CHEST_ROLLING", "ROLLING UPGRADE"));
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

            heading.color = Cream;
            heading.text = MiningLocalization.Text("Treasure Chest", "Rương Kho Báu");
            if (!box && loot && loot.HasPendingSupportReward)
            {
                price.SetText(string.Empty);
                actionLabel.SetText(L("SUPPORT_CHEST_OPEN", "OPEN"));
                chestButton.interactable = action.interactable = !closing;
                return;
            }
            string cost = loot ? loot.PriceLabel + " " + MiningLocalization.Text("gold", "vàng") : string.Empty;
            bool affordable = loot && loot.CanAffordNext;
            price.color = affordable && !failed ? Cream : new Color32(255, 168, 133, 255);
            price.text = !affordable
                ? MiningLocalization.Text("Not enough gold", "Không đủ vàng") + "  ·  " + cost
                : failed ? MiningLocalization.Text("Chest is unavailable", "Rương hiện không mở được") : string.Empty;
            actionLabel.text = MiningLocalization.Text("Open", "Mở").ToUpperInvariant() + "  ·  " + cost;
            if (loot && !loot.HasSupportChestReward)
                price.SetText(L("SUPPORT_CHEST_UNAVAILABLE", "No support upgrades available"));
            chestButton.interactable = action.interactable = affordable && loot.HasSupportChestReward && !closing;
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
            if (badgeTexture) Destroy(badgeTexture);
            foreach (var material in shrineShadowMaterials.Values)
                if (material) Destroy(material);
        }

        private void FocusAction()
        {
            if (EventSystem.current)
                EventSystem.current.SetSelectedGameObject(action.interactable ? action.gameObject : back.gameObject);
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
                new Color(0.005f, 0.025f, 0.05f, 0.58f), true);
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            panel = MakeRect(transform, "Support Chest Reward", Vector2.zero, new Vector2(1320, 638));
            CacheShrineFrames();
            BuildInventory(MakeRewardColumn(0, "Inventory", new Vector2(-456, 0), new Vector2(286, 638)));
            var body = MakeRewardColumn(1, "Reward Stage Frame", Vector2.zero, new Vector2(600, 638));
            var stats = MakeRewardColumn(2, "Stats", new Vector2(479, 0), new Vector2(332, 638));
            statsView = stats.gameObject.AddComponent<RustUpgradeLayout>();
            statsView.BuildChestStats(stats, font);
            BuildShrine(body);
            chestContent = MakeRect(body, "Chest Content", Vector2.zero, Vector2.zero);
            var art = MakeImage(chestContent, "Reward Stage", new Vector2(0, 39), new Vector2(590, 550), Ink);
            art.gameObject.AddComponent<RectMask2D>();

            rarityRays = MakeArt(art.transform, "Rarity Rays", RollCenter, new Vector2(470, 470));

            var preview = MakeRect(art.transform, "Chest Model Preview", new Vector2(0, -68), new Vector2(265, 218));
            var previewImage = preview.gameObject.AddComponent<RawImage>();
            previewImage.texture = Resources.Load<Texture2D>("SurvivorChestPreview");
            previewImage.raycastTarget = true;
            chestButton = preview.gameObject.AddComponent<Button>();
            chestButton.targetGraphic = previewImage;
            chestButton.onClick.AddListener(PressAction);
            chest = preview;
            BuildReel(art.transform);
            heading = MakeLabel(art.transform, "Rarity or Title", new Vector2(0, 220), new Vector2(540, 38), 25);
            if (style && style.Pixel) heading.font = style.Pixel;
            var rewardRect = MakeRect(art.transform, "Reward Reveal", Vector2.zero, Vector2.zero);
            reveal = rewardRect.gameObject.AddComponent<CanvasGroup>();
            rewardName = MakeLabel(rewardRect, "Reward Name", new Vector2(0, 171), new Vector2(526, 52), 36);
            if (style && style.Pixel) rewardName.font = style.Pixel;
            description = MakeLabel(rewardRect, "Reward Description", new Vector2(0, 103), new Vector2(500, 72), 18);
            rewardLevel = MakeLabel(rewardRect, "Level Change", new Vector2(0, 51), new Vector2(250, 24), 14);
            description.textWrappingMode = TextWrappingModes.Normal;
            description.overflowMode = TextOverflowModes.Truncate;
            description.fontStyle = FontStyles.Normal;
            icon = MakeImage(rewardRect, "Reward Icon", new Vector2(0, -43), new Vector2(154, 144), Color.white);
            icon.preserveAspect = true;
            price = MakeLabel(art.transform, "Price or Status", new Vector2(0, -221), new Vector2(520, 40), 21);

            MakeImage(chestContent, "Footer Divider", new Vector2(0, -237), new Vector2(590, 2), new Color32(181, 169, 148, 255));
            MakeImage(chestContent, "Footer", new Vector2(0, -276), new Vector2(590, 75), new Color32(17, 26, 34, 255));
            action = MakeButton(chestContent, "Chest Action", new Vector2(125, -276), new Vector2(205, 46),
                new Color32(27, 119, 188, 255), out actionLabel);
            banish = MakeButton(chestContent, "Banish Reward", new Vector2(-125, -276), new Vector2(205, 46),
                new Color32(101, 35, 52, 255), out banishLabel);
            var badge = MakeRect(banish.transform, "Banish Count Badge", new Vector2(82, 21), new Vector2(31, 31))
                .gameObject.AddComponent<RawImage>();
            badge.texture = badgeTexture = BadgeTexture();
            badge.raycastTarget = false;
            banishCount = MakeLabel(badge.transform, "Remaining", Vector2.zero, new Vector2(30, 28), 16);
            banish.onClick.AddListener(() => Resolve(true));
            back = MakeButton(chestContent, "Back", new Vector2(-225, -276), new Vector2(110, 40),
                new Color32(46, 58, 70, 255), out backLabel);
            action.onClick.AddListener(PressAction);
            back.onClick.AddListener(Close);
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
            var inset = MakeFrame(reel, "Roll Frame", Vector2.zero, reel.sizeDelta);
            reelBorder = MakeImage(inset, "Rarity Border", Vector2.zero, new Vector2(132, 132), FrameEdge);
            MakeImage(reelBorder.transform, "Slot Inset", Vector2.zero, new Vector2(126, 126), SlotFill);
            reelIcon = MakeImage(reelBorder.transform, "Upgrade Sprite", Vector2.zero, new Vector2(102, 102), Color.white);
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

            var scroller = MakeImage(parent, "Owned Abilities Scroll", new Vector2(0, -102), new Vector2(252, 380), SlotFill, true);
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
            var frame = MakeImage(parent, "Inventory Slot", position, new Vector2(56, 67), FrameEdge);
            var root = frame.rectTransform;
            var inset = MakeImage(root, "Slot Inset", Vector2.zero, new Vector2(54, 65), SlotFill);
            var art = MakeImage(root, "Sprite", new Vector2(0, 7), new Vector2(44, 44), Color.white);
            art.preserveAspect = true;
            var vector = MakeRect(root, "Vector", new Vector2(0, 7), new Vector2(44, 44)).gameObject.AddComponent<SVGImage>();
            vector.raycastTarget = false;
            var level = MakeLabel(root, "Level", new Vector2(0, -24), new Vector2(52, 15), 11);
            root.gameObject.SetActive(false);
            return new InventorySlot { root = root, frame = frame, inset = inset, art = art, vectorArt = vector, level = level };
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

