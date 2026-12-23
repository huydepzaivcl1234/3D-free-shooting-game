using System.Collections.Generic;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    /// <summary>Shared Gem Shop with a data-driven Lucky Wheel.</summary>
    [DisallowMultipleComponent]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true,"MiningSimulator.Ores","Assembly-CSharp","MiningShopPanel")]
    public sealed partial class GemShopPanel : MonoBehaviour
    {
        [System.Serializable]
        private sealed class ShopProductView
        {
            [SerializeField] private GameObject root;
            [SerializeField] private CanvasGroup canvasGroup;
            [SerializeField] private Image icon;
            [SerializeField] private TextMeshProUGUI iconFallback;
            [SerializeField] private TextMeshProUGUI nameLabel;
            [SerializeField] private TextMeshProUGUI descriptionLabel;
            [SerializeField] private TextMeshProUGUI amountLabel;
            [SerializeField] private TextMeshProUGUI priceLabel;
            [SerializeField] private Button buyButton;
            [SerializeField] private TextMeshProUGUI buyLabel;

            private UnityAction buyAction;

            public RectTransform Root => root != null ? root.transform as RectTransform : null;

            public void Bind(int productIndex, System.Action<int> purchase)
            {
                Unbind();
                if (buyButton == null) return;
                buyAction = () => purchase(productIndex);
                buyButton.onClick.AddListener(buyAction);
            }

            public void Unbind()
            {
                if (buyButton != null && buyAction != null)
                {
                    buyButton.onClick.RemoveListener(buyAction);
                }
                buyAction = null;
            }

            public void Refresh(CoinPack product, PlayerWallet wallet, bool shopBusy)
            {
                bool valid = product != null && product.IsValid;
                if (!root) return;
                root.SetActive(valid);
                if (!valid) return;

                Sprite sprite = product.Icon;
                if (icon != null)
                {
                    icon.sprite = sprite;
                    icon.enabled = sprite != null;
                }
                if (iconFallback != null)
                {
                    iconFallback.gameObject.SetActive(false);
                }
                if (nameLabel != null) nameLabel.text = product.DisplayName;
                if (descriptionLabel != null) descriptionLabel.text = product.Description;
                SetTextByObjectName("Item Name", product.DisplayName);
                SetTextByObjectName("Item Description", product.Description);
                if (amountLabel != null) amountLabel.text = string.Empty;
                if (priceLabel != null)
                {
                    priceLabel.text = product.Price;
                }
                if (buyLabel != null)
                {
                    buyLabel.text = MiningLocalization.Text("BUY");
                }

                bool affordable = wallet != null && wallet.CurrentGems >= product.GemCost;
                bool available = !shopBusy && affordable;
                if (buyButton != null) buyButton.interactable = available;
                // Keep the product art and information at full opacity. Fading the entire row
                // made TMP text and detailed icons look blurred in Play Mode whenever the
                // player lacked Gems. The disabled Buy button already communicates availability.
                if (canvasGroup != null) canvasGroup.alpha = 1f;
            }



            private void SetTextByObjectName(string objectName, string value)
            {
                if (root == null) return;
                foreach (TextMeshProUGUI label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (label != null && label.gameObject.name == objectName)
                    {
                        label.text = value ?? string.Empty;
                    }
                }
            }

            public ShopProductView CloneRuntime()
            {
                if (root == null) return null;
                GameObject clone = UnityEngine.Object.Instantiate(root, root.transform.parent);
                clone.name = $"{root.name} Runtime Cosmetic";
                RectTransform sourceRect = root.transform as RectTransform;
                RectTransform cloneRect = clone.transform as RectTransform;
                if (sourceRect != null && cloneRect != null && root.transform.parent.GetComponent<VerticalLayoutGroup>() == null)
                {
                    cloneRect.anchoredPosition = sourceRect.anchoredPosition + Vector2.down * sourceRect.rect.height;
                }
                return new ShopProductView
                {
                    root = clone,
                    canvasGroup = clone.GetComponent<CanvasGroup>(),
                    icon = FindClone<Image>(icon, clone.transform),
                    iconFallback = FindClone<TextMeshProUGUI>(iconFallback, clone.transform),
                    nameLabel = FindClone<TextMeshProUGUI>(nameLabel, clone.transform),
                    descriptionLabel = FindClone<TextMeshProUGUI>(descriptionLabel, clone.transform),
                    amountLabel = FindClone<TextMeshProUGUI>(amountLabel, clone.transform),
                    priceLabel = FindClone<TextMeshProUGUI>(priceLabel, clone.transform),
                    buyButton = FindClone<Button>(buyButton, clone.transform),
                    buyLabel = FindClone<TextMeshProUGUI>(buyLabel, clone.transform)
                };
            }

            private T FindClone<T>(T source, Transform cloneRoot) where T : Component
            {
                if (source == null || cloneRoot == null) return null;
                // A runtime product row is a full clone, so the matching component has
                // the same component order as it had below the authored source row.
                // Mapping this way is unaffected by nested UI object names and ensures
                // a cosmetic row cannot retain the copied product's title or description.
                T[] sourceComponents = root.GetComponentsInChildren<T>(true);
                T[] clonedComponents = cloneRoot.GetComponentsInChildren<T>(true);
                for (int index = 0; index < sourceComponents.Length && index < clonedComponents.Length; index++)
                {
                    if (sourceComponents[index] == source) return clonedComponents[index];
                }
                return null;
            }
        }

        private enum ShopStatus
        {
            None, Purchased, BalanceLimit, NotEnoughGems, InventoryFull, MissingProduct,
            InvalidWheel, Spinning, WheelComplete
        }

        [Header("Data and systems")]
        [SerializeField] private MiningShopData data;
        [SerializeField] private GameEconomyData gameData;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private MiningItemSystem itemSystem;
        [SerializeField] private UiPanelCoordinator panelCoordinator;
        [SerializeField] private MiningAudioManager audioManager;

        [Header("Panel")]
        [SerializeField] private RectTransform panelRoot;
        [SerializeField] private Button gameplayOpenButton;
        [SerializeField] private RectTransform gemHud;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button buyRareGiftButton;
        [SerializeField] private List<ShopProductView> productViews = new();
        private ScrollRect productScrollRect;

        [Header("Lucky Wheel")]
        [SerializeField] private RectTransform wheelRoot;
        [Tooltip("Optional artwork segment centers, clockwise from the top, in reward order. Empty keeps legacy equal segments.")]
        [SerializeField] private float[] wheelArtworkCenters = System.Array.Empty<float>();
        [SerializeField] private Button spinOnceButton;
        [SerializeField] private Button spinTenButton;
        [SerializeField] private RectTransform wheelResultPanel;
        [SerializeField] private CanvasGroup wheelResultGroup;
        [SerializeField] private TextMeshProUGUI wheelTitleLabel;
        [SerializeField] private TextMeshProUGUI spinOnceLabel;
        [SerializeField] private TextMeshProUGUI spinTenLabel;
        [SerializeField] private TextMeshProUGUI wheelResultsLabel;
        [SerializeField] private Button wheelResultCloseButton;
        [SerializeField] private RectTransform wheelResultContent;
        [SerializeField] private Sprite rewardCoinIcon, rewardGemIcon;
        private readonly List<MiningShopWheelReward> grantedWheelRewards = new();
        private float refundedWheelGems;
        private bool resultsDirty = true;

        [Header("Shop labels")]
        [SerializeField] private TextMeshProUGUI gameplayButtonLabel;
        [SerializeField] private TextMeshProUGUI titleLabel;
        [SerializeField] private TextMeshProUGUI gemBalanceLabel;
        [SerializeField] private TextMeshProUGUI itemNameLabel;
        [SerializeField] private TextMeshProUGUI itemDescriptionLabel;
        [SerializeField] private TextMeshProUGUI priceLabel;
        [SerializeField] private TextMeshProUGUI buyLabel;
        [SerializeField] private TextMeshProUGUI statusLabel;
        [SerializeField] private Image itemIcon;
        [SerializeField] private TextMeshProUGUI itemIconFallback;

        private readonly MiningAnimatedCurrencyValue gemCounter = new();
        private readonly List<MiningShopWheelReward> rolledRewards = new(10);
        private readonly List<int> rolledRewardIndices = new(10);
        private ShopStatus status;
        private int refundedItemRewards;
        private int currentSpinIndex;
        private bool settlingSpin;
        private bool rewardsRevealed;
        private bool spinning;
        private string purchasedItemName;
        private Tween spinTween;
        private Sequence resultSequence;

        private void Awake()
        {
            RepairUnsupportedUiGlyphs();
            RegisterBaseHud();
            panelRoot?.gameObject.SetActive(false);
        }

        /// <summary>
        /// The authored Gem_Symbol uses ◆, but the project's LiberationSans SDF has no glyph
        /// or fallback for it. Replace only that unsupported character before the Shop UI starts
        /// rebuilding, preserving all authored RectTransforms and image-based gem icons.
        /// </summary>
        private static void RepairUnsupportedUiGlyphs()
        {
            TMP_Text[] labels = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include);
            foreach (TMP_Text label in labels)
            {
                // Text can be null during Awake on an inactive UI object. Do not let
                // glyph cleanup stop Shop initialization.
                string labelText = label != null ? label.text : null;
                if (!string.IsNullOrEmpty(labelText) && labelText.IndexOf('\u25C6') >= 0)
                {
                    label.text = labelText.Replace('\u25C6', '*');
                }
            }
        }

        private void OnEnable()
        {
            productViews ??= new List<ShopProductView>();
            EnsureProductViews();
            StoneSettings.StyleShop(panelRoot);
            StabilizeProductScroll();
            gameData ??= wallet != null ? wallet.GameData : null;
            RegisterBaseHud();
            RemoveListeners();
            closeButton?.onClick.AddListener(Close);
            if (productViews.Count == 0)
            {
                buyRareGiftButton?.onClick.AddListener(BuyRareGiftBox);
            }
            for (int index = 0; index < productViews.Count; index++)
            {
                productViews[index]?.Bind(index, BuyProduct);
            }
            spinOnceButton?.onClick.AddListener(SpinOnce);
            spinTenButton?.onClick.AddListener(SpinTen);
            wheelResultCloseButton?.onClick.AddListener(HideResultPanel);
            MiningLocalization.LanguageChanged += Refresh;
            if (wallet != null)
            {
                wallet.GemsChanged += HandleGemsChanged;
                gemCounter.Initialize(wallet.CurrentGems);
            }
            if (itemSystem != null)
            {
                itemSystem.InventoryChanged += Refresh;
            }
            Refresh();
        }

        private void Update()
        {
            if (shopPage) { TickShopPage(Time.unscaledDeltaTime); bay?.Tick(); }
            if (gemCounter.Tick(Time.unscaledDeltaTime))
            {
                RefreshGemBalance();
            }
        }



        private void OnDisable()
        {
            if (shopPage) FinishShopPage();
            else if (bay != null) { bay.Dispose(); bay = null; }
            RemoveListeners();
            if (spinTween.isAlive) spinTween.Stop();
            if (resultSequence.isAlive) resultSequence.Stop();
            spinning = false;
            if (closeButton != null) closeButton.interactable = true;
        }

        internal RectTransform PanelRoot => panelRoot;
        private Button menuOpener;
        private MainMenuSkinUIController shopPage;
        private RectTransform shopCard;
        private CanvasGroup shopGroup;
        private Image shopShade;
        private Color originalShade;
        private float slide;
        private bool returning;

        private void OpenShopPage(MainMenuSkinUIController owner, RectTransform card)
        {
            shopPage = owner;
            shopCard = card;
            slide = 0f;
            returning = false;
            panelCoordinator?.NotifyExternalPanelOpened(panelRoot);
            panelRoot.gameObject.SetActive(true);
            shopGroup = panelRoot.GetComponent<CanvasGroup>();
            shopGroup.alpha = 1f;
            shopGroup.interactable = false;
            shopGroup.blocksRaycasts = true;
            shopShade = panelRoot.GetComponent<Image>();
            originalShade = shopShade.color;

            if (owner.ShopAvatar && data && owner.UsesForest)
            {
                bay = new SupplyBay(this, owner);
                card.gameObject.SetActive(false);
                TickShopPage(0f);
                return;
            }

            var back = (RectTransform)closeButton.transform;
            back.sizeDelta = new Vector2(160, 54);
            back.anchoredPosition = new Vector2(556, 0);
            var balance = back.parent.Find("ShopStyledGemBalance") as RectTransform;
            if (balance) balance.anchoredPosition = new Vector2(294, 0);
            var label = back.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                label.rectTransform.sizeDelta = new Vector2(148, 48);
                label.text = MiningLocalization.TextKey("MENU_BACK", "BACK");
            }
            TickShopPage(0f);
        }

        private void TickShopPage(float dt)
        {
            if (slide == 1f && !returning) return;
            slide = Mathf.MoveTowards(slide, returning ? 0f : 1f, dt / (bay == null ? .46f : .86f));
            float progress = Mathf.SmoothStep(0f, 1f, slide);
            float travel = (panelRoot.rect.height + shopCard.rect.height * shopCard.localScale.y) * .5f + 24f;
            if (bay != null) bay.Fade(progress);
            else shopCard.anchoredPosition = Vector2.up * (travel * (1f - progress));
            var shade = originalShade;
            shade.a = bay == null ? .22f * progress : 0;
            shopShade.color = shade;
            if (slide == 1f) shopGroup.interactable = true;
            if (returning && slide == 0f) FinishShopPage();
        }

        private void FinishShopPage()
        {
            var owner = shopPage;
            bay?.Dispose();
            bay = null;
            shopCard.gameObject.SetActive(true);
            shopPage = null;
            menuOpener = null;
            panelRoot.gameObject.SetActive(false);
            shopCard.anchoredPosition = Vector2.zero;
            shopShade.color = originalShade;
            shopGroup.interactable = true;
            panelCoordinator?.NotifyExternalPanelClosed(panelRoot);
            owner.LeaveShop();
        }

        public void Open() => Open(null, false);

        internal void Open(Button opener, bool useMainMenuSounds, MainMenuSkinUIController owner = null)
        {
            if (panelRoot == null || shopPage) return;
            menuOpener = opener;
            if (!spinning && !settlingSpin)
            {
                status = ShopStatus.None;
                rolledRewards.Clear();
                rolledRewardIndices.Clear();
                refundedItemRewards = 0;
                currentSpinIndex = 0;
                rewardsRevealed = false;
                HideResultPanel();
            }
            Refresh();
            SetMenuButtonSounds(useMainMenuSounds);
            panelRoot.SetAsLastSibling();
            if (owner && panelRoot.Find("Shop Card") is RectTransform card && owner.EnterShop())
                OpenShopPage(owner, card);
            else if (panelCoordinator != null) panelCoordinator.OpenPanel(panelRoot);
            else panelRoot.gameObject.SetActive(true);
            if (bay != null) { bay.Focus(); return; }
            EventSystem.current?.SetSelectedGameObject(spinOnceButton != null
                ? spinOnceButton.gameObject
                : buyRareGiftButton != null ? buyRareGiftButton.gameObject : null);
        }

        private void SetMenuButtonSounds(bool enabled)
        {
            foreach (var button in panelRoot.GetComponentsInChildren<Button>(true))
            {
                if (!button.TryGetComponent<MiningButtonSfx>(out var sound))
                {
                    if (!enabled) continue;
                    sound = button.gameObject.AddComponent<MiningButtonSfx>();
                    sound.MainMenuOnly = true;
                }
                sound.UseMainMenuSounds = enabled;
                if (button == spinOnceButton || button == spinTenButton) sound.HoverOnly = enabled;
            }
        }

        public void Close()
        {
            if (spinning) return;
            if (bay != null && bay.CancelConfirmation()) return;
            if (shopPage)
            {
                returning = true;
                shopGroup.interactable = false;
                return;
            }
            if (panelCoordinator != null)
            {
                panelCoordinator.ClosePanel(panelRoot);
            }
            else panelRoot?.gameObject.SetActive(false);
            if (menuOpener != null) EventSystem.current?.SetSelectedGameObject(menuOpener.gameObject);
            menuOpener = null;
        }

        public void BuyRareGiftBox() => BuyProduct(0); // Legacy scene button.

        private bool exchanging;
        private void BuyProduct(int productIndex)
        {
            if (spinning || exchanging) return;
            var pack = data && productIndex >= 0 && productIndex < data.CoinPacks.Count
                ? data.CoinPacks[productIndex] : null;
            exchanging = true;
            try
            {
                if (!wallet || pack == null || !pack.IsValid) status = ShopStatus.MissingProduct;
                else if (wallet.CurrentGems < pack.GemCost) status = ShopStatus.NotEnoughGems;
                else if (!wallet.TryExchange(pack)) status = ShopStatus.BalanceLimit;
                else
                {
                    purchasedItemName = pack.DisplayName;
                    status = ShopStatus.Purchased;
                }
                Refresh();
            }
            finally { exchanging = false; }
        }

        public void SpinOnce() => StartWheelSpin(1,
            data != null ? data.SingleSpinGemCost : 10f);

        public void SpinTen() => StartWheelSpin(data != null ? data.MultiSpinCount : 10,
            data != null ? data.MultiSpinGemCost : 100f);

        private void StartWheelSpin(int count, float totalCost)
        {
            if (spinning || settlingSpin) return;
            if (data == null || wallet == null || itemSystem == null)
            {
                status = ShopStatus.InvalidWheel;
                Refresh();
                return;
            }

            rolledRewards.Clear();
            rolledRewardIndices.Clear();
            count = Mathf.Max(1, count);
            for (int index = 0; index < count; index++)
            {
                if (!data.TryRollWheelReward(out int rewardIndex,
                        out MiningShopWheelReward reward, !wallet.GoldFromQuestsOnly))
                {
                    rolledRewards.Clear();
                    rolledRewardIndices.Clear();
                    status = ShopStatus.InvalidWheel;
                    Refresh();
                    return;
                }
                rolledRewards.Add(reward);
                rolledRewardIndices.Add(rewardIndex);
            }
            spinning = true;
            settlingSpin = true;
            status = ShopStatus.Spinning;
            try
            {
                if (!wallet.TrySpendGems(totalCost))
                {
                    spinning = false;
                    rolledRewards.Clear();
                    rolledRewardIndices.Clear();
                    status = ShopStatus.NotEnoughGems;
                    Refresh();
                    return;
                }

                refundedItemRewards = 0;
                grantedWheelRewards.Clear();
                refundedWheelGems = 0f;
                resultsDirty = true;
                currentSpinIndex = 0;
                rewardsRevealed = false;

                // The debit and every grant/refund reach the same in-memory save snapshot.
                // Never let an animation callback decide whether a paid reward is granted.
                SettleWheelRewards(totalCost);
                if (Application.isPlaying) GameSaveHost.RequestCheckpoint();
            }
            finally { settlingSpin = false; }

            // A wallet/inventory listener may have disabled the panel while settling.
            if (!spinning) return;
            HideResultPanel();
            Refresh();
            if (closeButton != null) closeButton.interactable = false;
            if (wheelRoot == null)
            {
                RevealWheelResults();
                return;
            }

            PlayNextWheelSpin();
        }

        private void PlayNextWheelSpin()
        {
            if (!spinning) return;
            if (currentSpinIndex >= rolledRewardIndices.Count)
            {
                RevealWheelResults();
                return;
            }

            int segmentCount = Mathf.Max(1, data.WheelRewards.Count);
            float step = 360f / segmentCount;
            float startAngle = wheelRoot.localEulerAngles.z;
            // Segments start on their boundary; offset by half a segment so the
            // fixed pointer lands on the center of the selected reward.
            float selectedAngle = Mathf.Repeat(
                -(rolledRewardIndices[currentSpinIndex] + 0.5f) * step, 360f);
            // The supplied weighted artwork is clockwise; rotating CCW by its
            // center angle places the selected segment beneath the fixed top pointer.
            if (wheelArtworkCenters != null && wheelArtworkCenters.Length == segmentCount)
                selectedAngle = Mathf.Repeat(wheelArtworkCenters[rolledRewardIndices[currentSpinIndex]], 360f);
            float alignment = Mathf.Repeat(selectedAngle - Mathf.Repeat(startAngle, 360f), 360f);
            float endAngle = startAngle + data.WheelSpinRotations * 360f + alignment;
            RefreshStatus();
            if (bay != null) audioManager?.PlayMenuCue(MenuCue.Spin);
            else audioManager?.PlayWheelSpinSfx();
            spinTween = Tween.Custom(this, startAngle, endAngle,
                    data.WheelSpinDurationSeconds,
                    static (panel, angle) => panel.wheelRoot.localRotation =
                        Quaternion.Euler(0f, 0f, angle),
                    Ease.OutQuart, useUnscaledTime: true)
                .OnComplete(this, static panel => panel.CompleteCurrentWheelSpin());
        }

        private void CompleteCurrentWheelSpin()
        {
            if (!spinning) return;
            currentSpinIndex++;
            if (currentSpinIndex < rolledRewardIndices.Count)
            {
                PlayNextWheelSpin();
                return;
            }

            RevealWheelResults();
        }

        private void SettleWheelRewards(float totalCost)
        {
            float refundPerFailedItem = totalCost / rolledRewards.Count;
            foreach (MiningShopWheelReward reward in rolledRewards)
            {
                if (!GrantReward(reward))
                {
                    wallet.AddGems(refundPerFailedItem);
                    refundedItemRewards++;
                    refundedWheelGems += refundPerFailedItem;
                }
                else grantedWheelRewards.Add(reward);
            }

        }

        private void RevealWheelResults()
        {
            if (!spinning) return;
            rewardsRevealed = true;
            resultsDirty = true;
            CompleteWheelSpin();
        }

        private bool GrantReward(MiningShopWheelReward reward)
        {
            if (reward == null || !reward.IsValid) return false;
            switch (reward.RewardType)
            {
                case MiningShopWheelRewardType.Money:
                    wallet.AddMoney(reward.CurrencyAmount);
                    return true;
                case MiningShopWheelRewardType.Gems:
                    wallet.AddGems(reward.CurrencyAmount);
                    return true;
                case MiningShopWheelRewardType.Item:
                    return itemSystem.TryAddItem(reward.Item, reward.ItemAmount);
                default:
                    return false;
            }
        }

        private void CompleteWheelSpin()
        {
            spinning = false;
            status = ShopStatus.WheelComplete;
            Refresh();
            if (bay != null) audioManager?.PlayMenuCue(MenuCue.Prize);
            else audioManager?.PlayWheelRewardSfx();
            if (closeButton != null) closeButton.interactable = true;
            ShowResultPanel();
            EventSystem.current?.SetSelectedGameObject(spinOnceButton != null
                ? spinOnceButton.gameObject : null);
        }

        private void ShowResultPanel()
        {
            if (wheelResultPanel == null) return;
            if (resultSequence.isAlive) resultSequence.Stop();
            wheelResultPanel.gameObject.SetActive(true);
            if (wheelResultGroup != null) wheelResultGroup.interactable = wheelResultGroup.blocksRaycasts = true;
            wheelResultPanel.localScale = Vector3.one * 0.72f;
            if (wheelResultGroup != null) wheelResultGroup.alpha = 0f;
            if (wheelResultGroup != null)
            {
                resultSequence = Sequence.Create(useUnscaledTime: true)
                    .Group(Tween.Scale(wheelResultPanel,
                        Vector3.one * 1.06f, 0.20f, Ease.OutBack))
                    .Group(Tween.Custom(wheelResultGroup, 0f, 1f, 0.16f,
                        static (group, value) => group.alpha = value,
                        Ease.OutQuad))
                    .Chain(Tween.Scale(wheelResultPanel, Vector3.one, 0.10f,
                        Ease.OutQuad));
            }
            else
            {
                resultSequence = Sequence.Create(useUnscaledTime: true)
                    .Group(Tween.Scale(wheelResultPanel,
                        Vector3.one * 1.06f, 0.20f, Ease.OutBack))
                    .Chain(Tween.Scale(wheelResultPanel, Vector3.one, 0.10f,
                        Ease.OutQuad));
            }
        }

        private void HideResultPanel()
        {
            if (resultSequence.isAlive) resultSequence.Stop();
            if (wheelResultPanel == null) return;
            wheelResultPanel.localScale = Vector3.one;
            if (wheelResultGroup != null) wheelResultGroup.alpha = 0f;
            wheelResultPanel.gameObject.SetActive(false);
            if (wheelResultGroup != null) wheelResultGroup.interactable = wheelResultGroup.blocksRaycasts = false;
        }

        private void Refresh()
        {
            if (!this) return;
            var pack = data && data.CoinPacks.Count > 0 ? data.CoinPacks[0] : null;
            SetText(gameplayButtonLabel, "SHOP");
            SetText(titleLabel, "GEM SHOP");
            SetText(wheelTitleLabel, "LUCKY WHEEL");
            RefreshGemBalance();
            if (itemNameLabel) itemNameLabel.text = pack?.DisplayName ?? string.Empty;
            if (itemDescriptionLabel) itemDescriptionLabel.text = pack?.Description ?? string.Empty;
            if (priceLabel) priceLabel.text = pack?.Price ?? string.Empty;
            SetText(buyLabel, "BUY");
            RefreshSpinLabels();
            if (itemIcon) itemIcon.sprite = pack?.Icon;
            if (itemIconFallback) itemIconFallback.gameObject.SetActive(false);
            RefreshStatus();
            RefreshResults();
            RefreshProductViews();
            bay?.Refresh();

            bool wheelReady = data != null && data.WheelRewards.Count > 0 &&
                              wallet != null && itemSystem != null && !spinning;
            if (spinOnceButton != null) spinOnceButton.interactable = wheelReady;
            if (spinTenButton != null) spinTenButton.interactable = wheelReady;
            if (productViews.Count == 0 && buyRareGiftButton != null)
                buyRareGiftButton.interactable = pack?.IsValid == true && wallet &&
                    wallet.CurrentGems >= pack.GemCost && !spinning;
        }

        private void RefreshProductViews()
        {
            for (int index = 0; index < productViews.Count; index++)
            {
                CoinPack product = data != null && index < data.CoinPacks.Count
                    ? data.CoinPacks[index]
                    : null;
                productViews[index]?.Refresh(product, wallet, spinning);
            }
        }

        private void EnsureProductViews()
        {
            int count = data != null ? data.CoinPacks.Count : 0;
            while (productViews.Count < count && productViews.Count > 0)
            {
                ShopProductView clone = productViews[productViews.Count - 1]?.CloneRuntime();
                if (clone == null) break;
                productViews.Add(clone);
            }
        }

        /// <summary>
        /// Keeps the product list responsive without saving any RectTransform or ScrollRect
        /// changes to the scene. Elastic scrolling was fighting the extra runtime cosmetic row:
        /// when the content was shorter than its final row, Unity repeatedly pulled it upward.
        /// </summary>
        private void StabilizeProductScroll()
        {
            if (productViews.Count == 0) return;
            RectTransform firstRow = productViews[0]?.Root;
            RectTransform content = firstRow != null ? firstRow.parent as RectTransform : null;
            if (content == null) return;

            productScrollRect ??= FindProductScrollRect(content);
            if (productScrollRect == null) return;

            float requiredHeight = content.rect.height;
            foreach (ShopProductView view in productViews)
            {
                RectTransform row = view?.Root;
                if (row == null || !row.gameObject.activeSelf) continue;
                requiredHeight = Mathf.Max(requiredHeight, -row.anchoredPosition.y + row.rect.height + 8f);
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, requiredHeight);

            productScrollRect.movementType = ScrollRect.MovementType.Clamped;
            productScrollRect.inertia = true;
            productScrollRect.decelerationRate = 0.08f;
            productScrollRect.scrollSensitivity = 12f;
            productScrollRect.StopMovement();
        }

        private ScrollRect FindProductScrollRect(RectTransform content)
        {
            foreach (ScrollRect candidate in GetComponentsInChildren<ScrollRect>(true))
            {
                if (candidate != null && candidate.content == content) return candidate;
            }
            return null;
        }



        private void RefreshSpinLabels()
        {
            float one = data != null ? data.SingleSpinGemCost : 10f;
            int count = data != null ? data.MultiSpinCount : 10;
            float many = data != null ? data.MultiSpinGemCost : 100f;
            if (spinOnceLabel != null)
                spinOnceLabel.text = string.Format(MiningLocalization.Text("SPIN 1\n{0} GEM"), MiningMoneyFormatter.Format(one));
            if (spinTenLabel != null)
                spinTenLabel.text = string.Format(MiningLocalization.Text("SPIN {0}\n{1} GEM"), count,
                    MiningMoneyFormatter.Format(many));
        }

        private void RefreshStatus()
        {
            if (statusLabel == null) return;
            statusLabel.text = status switch
            {
                ShopStatus.Purchased => string.Format(MiningLocalization.TextKey("KITE_SHOP_CREDIT", "Added {0} to your wallet."), purchasedItemName),
                ShopStatus.BalanceLimit => MiningLocalization.TextKey("KITE_SHOP_LIMIT", "Balance too high. No gems spent."),
                ShopStatus.NotEnoughGems => MiningLocalization.Text("Not enough Gems."),
                ShopStatus.InventoryFull => MiningLocalization.Text("Inventory is full."),
                ShopStatus.MissingProduct => MiningLocalization.Text("Shop product is not configured."),
                ShopStatus.InvalidWheel => MiningLocalization.Text("Add at least one valid Wheel Reward in MiningShopData."),
                ShopStatus.Spinning => string.Format(MiningLocalization.Text("Spinning {0}/{1}..."),
                    Mathf.Min(currentSpinIndex + 1, rolledRewards.Count),
                    rolledRewards.Count),
                ShopStatus.WheelComplete when refundedItemRewards > 0 => string.Format(
                    MiningLocalization.Text("Done. {0} item reward(s) could not fit and were refunded."),
                    refundedItemRewards),
                ShopStatus.WheelComplete => MiningLocalization.Text("Rewards received!"),
                _ => string.Empty
            };
        }

        private void RefreshResults()
        {
            if (wheelResultContent != null)
            {
                if (!resultsDirty || !rewardsRevealed) return;
                resultsDirty = false;
                for (int i = wheelResultContent.childCount - 1; i >= 0; i--)
                {
                    var child = wheelResultContent.GetChild(i).gameObject;
                    child.SetActive(false);
                    if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
                }
                var totals = new Dictionary<(MiningShopWheelRewardType type, MiningItemData item), (Sprite icon, float amount)>();
                foreach (var reward in grantedWheelRewards)
                {
                    var key = (reward.RewardType, reward.RewardType == MiningShopWheelRewardType.Item ? reward.Item : null);
                    float amount = reward.RewardType == MiningShopWheelRewardType.Item ? reward.ItemAmount : reward.CurrencyAmount;
                    Sprite icon = reward.Icon != null ? reward.Icon : reward.RewardType == MiningShopWheelRewardType.Gems ? rewardGemIcon : rewardCoinIcon;
                    if (totals.TryGetValue(key, out var previous)) amount += previous.amount;
                    totals[key] = (icon, amount);
                }
                if (refundedWheelGems > 0f)
                {
                    var key = (MiningShopWheelRewardType.Gems, (MiningItemData)null);
                    float amount = refundedWheelGems + (totals.TryGetValue(key, out var previous) ? previous.amount : 0f);
                    totals[key] = (rewardGemIcon, amount);
                }
                foreach (var entry in totals.Values) CreateRewardTile(entry.icon, entry.amount);
                return;
            }
            if (wheelResultsLabel == null) return;
            if (!rewardsRevealed || rolledRewards.Count == 0)
            {
                wheelResultsLabel.text = MiningLocalization.Text("Your rewards appear here.");
                return;
            }
            System.Text.StringBuilder builder = new();
            for (int index = 0; index < rolledRewards.Count; index++)
            {
                if (index > 0) builder.Append('\n');
                builder.Append(index + 1).Append(". ")
                    .Append(rolledRewards[index].GetDisplayName());
            }
            wheelResultsLabel.text = builder.ToString();
        }

        private void CreateRewardTile(Sprite icon, float amount)
        {
            var tile = new GameObject("Reward", typeof(RectTransform));
            tile.transform.SetParent(wheelResultContent, false);
            var imageObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(tile.transform, false);
            var image = imageObject.GetComponent<Image>(); image.sprite = icon;
            image.preserveAspect = true; image.raycastTarget = false; image.enabled = icon != null;
            image.rectTransform.sizeDelta = new Vector2(64, 64);
            image.rectTransform.anchoredPosition = new Vector2(0, 17);
            var textObject = new GameObject("Quantity", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(tile.transform, false);
            var label = textObject.GetComponent<TextMeshProUGUI>();
            if (spinOnceLabel != null) { label.font = spinOnceLabel.font; label.fontSharedMaterial = spinOnceLabel.font.material; }
            label.text = "x" + MiningMoneyFormatter.Format(amount);
            label.fontSize = 22; label.alignment = TextAlignmentOptions.Center;
            label.color = new Color32(53, 41, 35, 255); label.raycastTarget = false;
            label.rectTransform.sizeDelta = new Vector2(90, 34);
            label.rectTransform.anchoredPosition = new Vector2(0, -35);
        }

        private void HandleGemsChanged(float amount)
        {
            gemCounter.SetTarget(amount, gameData);
            Refresh();
        }

        private void RefreshGemBalance()
        {
            if (gemBalanceLabel != null)
                gemBalanceLabel.text = string.Format(MiningLocalization.Text("GEMS: {0}"), MiningMoneyFormatter.Format(gemCounter.Value));
        }

        private void RemoveListeners()
        {
            closeButton?.onClick.RemoveListener(Close);
            buyRareGiftButton?.onClick.RemoveListener(BuyRareGiftBox);
            foreach (ShopProductView productView in productViews)
            {
                productView?.Unbind();
            }
            spinOnceButton?.onClick.RemoveListener(SpinOnce);
            spinTenButton?.onClick.RemoveListener(SpinTen);
            wheelResultCloseButton?.onClick.RemoveListener(HideResultPanel);
            MiningLocalization.LanguageChanged -= Refresh;
            if (wallet != null) wallet.GemsChanged -= HandleGemsChanged;
            if (itemSystem != null) itemSystem.InventoryChanged -= Refresh;
        }

        private void RegisterBaseHud()
        {
            panelCoordinator?.RegisterGemAndShopUi(gemHud,
                gameplayOpenButton != null ? gameplayOpenButton.transform as RectTransform : null);
        }

        private static void SetText(TextMeshProUGUI label, string english)
        {
            if (label != null) label.text = MiningLocalization.Text(english);
        }
    }
}
