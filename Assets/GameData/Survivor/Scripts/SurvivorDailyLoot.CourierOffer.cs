using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorDailyLoot
    {
        private RectTransform offer;
        private UiPanelCoordinator offerUi;
        private TMP_Text offerTitle, offerDetails, offerPrice, offerBack;
        private Button purchase, cancel;
        private RawImage courierFace;
        private TMP_Text unitPrice, balance;
        private CursorLockMode courierLock;
        private bool courierCursor;

        private void OpenCourierOffer()
        {
            if (AvailableCount(1) == 0 || !PrepareCourierPanel()) return;
            PopulateCourierOffer();
            PresentCourierPanel();
            if (courierAudio && offerUi.IsOpenPanel(offer)) courierAudio.PlayKiteGreeting();
        }

        private bool PrepareCourierPanel()
        {
            if (!offerUi) offerUi = FindAnyObjectByType<UiPanelCoordinator>();
            if (!offerUi || offerUi.BlocksGameplay || !wallet) return false;
            if (!offer)
            {
                offer = SurvivorChestRewardPanel.BuildCourierOffer(out purchase, out cancel, out offerTitle,
                    out offerDetails, out offerPrice, out offerBack, out courierFace, out unitPrice, out balance);
                purchase.onClick.AddListener(ConfirmCourier);
                cancel.onClick.AddListener(CloseCourierOffer);
            }
            interactionFrame = Time.frameCount;
            offerBack.text = MiningLocalization.TextKey("MENU_BACK", "Back");
            return true;
        }

        private void SetCourierDisplay(bool phone)
        {
            // The payphone and dispatch counter reuse one modal and its two stable click targets.
            // Art, labels and transforms only change when opening a panel, never during gameplay.
            courierFace.transform.Find("Dispatch receipt").gameObject.SetActive(!phone);
            courierFace.texture = phone ? Resources.Load<Texture2D>("KitePhone/KiteRelay") : null;
            courierFace.color = phone ? Color.white : Color.clear;
            offerTitle.rectTransform.anchoredPosition = phone ? new Vector2(83,137) : new Vector2(121,142);
            offerTitle.color = phone ? new Color32(146,255,215,255) : new Color32(255,229,159,255);
            offerDetails.rectTransform.anchoredPosition = phone ? new Vector2(83,78) : new Vector2(145,78);
            offerDetails.color = phone ? new Color32(219,255,239,255) : new Color32(68,40,35,255);
            unitPrice.gameObject.SetActive(!phone);
            unitPrice.color=new Color32(86,56,39,255);
            balance.color=phone?new Color32(255,217,135,255):new Color32(109,47,18,255);
            balance.rectTransform.anchoredPosition = phone ? new Vector2(83,27) : new Vector2(145,-40);
            balance.text = MiningLocalization.Text("Balance: ", "Số dư: ") + MiningMoneyFormatter.Format(wallet.CurrentMoney)
                + MiningLocalization.Text(" gold", " xu");
            ((RectTransform)purchase.transform).anchoredPosition = new Vector2(phone ? 154 : 198,-130);
            ((RectTransform)cancel.transform).anchoredPosition = new Vector2(phone ? -72 : -18,-130);
        }


        private void PopulateCourierOffer()
        {
            int available = AvailableCount(order.Length);
            EnsureCourierQuote(available);
            bool stocked = available >= offerCount;
            bool enough = wallet.CurrentMoney >= offerCost;
            SetCourierDisplay(false);
            offerTitle.text = MiningLocalization.TextKey("KITE_TITLE", "Kite Courier");
            offerDetails.text = MiningLocalization.Text("Chests to deliver: ", "Số rương giao: ") + offerCount;
            string rate = MiningMoneyFormatter.Format(progress.courierUnitCents / 100f);
            unitPrice.text = MiningLocalization.Text($"{rate} gold per chest", $"{rate} xu mỗi rương");
            string action = enough
                ? MiningLocalization.Text("Order · {0} gold", "Đặt hàng · {0} xu")
                : MiningLocalization.Text("Need {0} gold", "Cần {0} xu");
            offerPrice.text = string.Format(action, MiningMoneyFormatter.Format(offerCost));

            if (!stocked) offerPrice.text = MiningLocalization.Text("Not enough chests", "Không đủ rương");
            purchase.interactable = enough && stocked;
        }

        private void PresentCourierPanel()
        {
            courierLock = Cursor.lockState;
            courierCursor = Cursor.visible;
            offer.gameObject.SetActive(true);
            offerUi.NotifyExternalPanelOpened(offer);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            EventSystem.current?.SetSelectedGameObject(purchase.interactable ? purchase.gameObject : cancel.gameObject);
        }

        private bool UpdateCourierOffer()
        {
            if (!offer || !offer.gameObject.activeSelf)
            {
                if (phoneState != PhoneState.None) CloseCourierOffer();
                return false;
            }
            if (!offerUi || !offerUi.IsOpenPanel(offer)) CloseCourierOffer();
            else if (phoneState == PhoneState.Dialing) TickPhone();
            else if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) CloseCourierOffer();
            return true;
        }

        private void ConfirmCourier()
        {
            if (!offerUi || !offerUi.IsOpenPanel(offer)) return;
            if (phoneState == PhoneState.Confirm) { DialKite(); return; }
            if (phoneState == PhoneState.Dialing) return;
            if (BuyDelivery()) CloseCourierOffer();
            else offerPrice.text = MiningLocalization.Text("Order unavailable", "Chưa thể đặt đơn");
        }

        private void CloseCourierOffer()
        {
            if (phoneState != PhoneState.None)
            {
                EndPhonePresentation();
                phoneState = PhoneState.None;
            }
            if (!offer || (!offer.gameObject.activeSelf && (!offerUi || !offerUi.IsOpenPanel(offer)))) return;
            offer.gameObject.SetActive(false);
            if (offerUi && offerUi.IsOpenPanel(offer))
            {
                offerUi.NotifyExternalPanelClosed(offer);
                Cursor.lockState = courierLock;
                Cursor.visible = courierCursor;
            }
        }

        private void OnEnable() => GameSaveHost.BeforeCheckpoint += SaveCourierClock;

        private void SaveCourierClock()
        {
            if (progress.phoneCalls > 0 && !saveBlocked && !RunCheckpoint.IsRestoring) Save();
        }

        private void OnDisable()
        {
            GameSaveHost.BeforeCheckpoint -= SaveCourierClock;
            CloseCourierOffer();
        }

        private void OnDestroy()
        {
            if (offer) Destroy(offer.gameObject);
        }
    }

    public sealed partial class SurvivorChestRewardPanel
    {
        internal static RectTransform BuildCourierOffer(out Button buy, out Button cancel, out TMP_Text title,
            out TMP_Text details, out TMP_Text priceText, out TMP_Text backText,
            out RawImage face, out TMP_Text unit, out TMP_Text money)
        {
            Warm();
            var root = new GameObject("Kite Courier", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.SetActive(false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 182;
            var scale = root.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1320, 760);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var shade = MakeImage(root.transform, "Shade", Vector2.zero, Vector2.zero, new Color(0,.02f,.06f,.48f),true);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            face = MakeArt(root.transform, "Kite Terminal", Vector2.zero, new Vector2(760,488));
            var wall = face.transform;
            var slip=MakeImage(wall,"Dispatch receipt",new Vector2(121,10),new Vector2(486,414),Color.white);
            slip.color = Color.clear;
            OutpostArt.Stage(slip.transform, OutpostStage.Counter, 904, 574, -121, 21);
            OutpostArt.Put(slip.transform,OutpostSceneArt.Delivery,-340,-16,296);
            var manifest=MakeImage(slip.transform,"Waybill",new Vector2(0,13),new Vector2(437,181),new Color32(252,230,181,255));
            for(int i=0;i<28;i++)
            {
                float x=-209+15*i;
                MakeImage(manifest.transform,"Tear",new Vector2(x,-91),new Vector2(8,6),new Color32(252,230,181,255));
                MakeImage(manifest.transform,"Perforation",new Vector2(x,-28),new Vector2(9,2),new Color32(139,97,60,145));
            }
            var stamp=MakeImage(slip.transform,"Freight",new Vector2(-184,68),new Vector2(36,36),Color.white);
            stamp.sprite=OutpostGlyphs.Get(OutpostGlyphs.Mark.Freight);
            var fee=MakeImage(slip.transform,"Fee",new Vector2(-184,9),new Vector2(32,32),Color.white);
            fee.sprite=SurvivorHudIcons.Load("Gold");
            var purse=MakeImage(slip.transform,"Wallet",new Vector2(-184,-50),new Vector2(34,34),Color.white);
            purse.sprite=OutpostGlyphs.Get(OutpostGlyphs.Mark.Purse);
            title = instance.MakeLabel(wall, "Title", Vector2.zero, new Vector2(320,52), 33);
            details = instance.MakeLabel(wall, "Delivery", Vector2.zero, new Vector2(340,44), 23);
            unit = instance.MakeLabel(wall, "Rate", new Vector2(145,19), new Vector2(340,44), 21);
            money = instance.MakeLabel(wall, "Balance", Vector2.zero, new Vector2(340,44), 22);
            money.color = new Color32(255,217,135,255);
            buy = instance.MakeCourierButton(wall, "Order", 80, 277, true, out priceText);
            cancel = instance.MakeCourierButton(wall, "Back", -146, 132, false, out backText);
            return (RectTransform)root.transform;
        }

        private Button MakeCourierButton(Transform parent, string name, float x, float width,
            bool primary, out TMP_Text label)
        {
            // uGUI only clicks if down and up hit the same button. Never shrink its hit area
            // with the artwork: a stationary press near the edge would release on the backdrop.
            var size = new Vector2(width, 64);
            var hit = MakeImage(parent, name, new Vector2(x, -130), size, Color.clear, true);
            // Include the full 1.075x hover punch without overlapping the adjacent button.
            hit.raycastPadding = new Vector4(-width, -size.y, -width, -size.y) * .0375f;
            var face = MakeImage(hit.transform, "Face", Vector2.zero, size, Ink);
            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            label = MakeLabel(face.transform, "Label", Vector2.zero, size - new Vector2(8, 4), 21);
            StoneSettings.RewardButton(button, primary);
            var key = Resources.Load<Sprite>(primary ? "KitePhone/KiteAccept" : "KitePhone/KiteBack");
            if (key)
            {
                face.sprite = key;
                face.type = Image.Type.Simple;
                label.rectTransform.sizeDelta = size - new Vector2(primary ? 56 : 24, 10);
                label.rectTransform.anchoredPosition = new Vector2(0, 3);
            }
            var palette = button.colors;
            palette.selectedColor = new Color32(214, 255, 239, 255);
            palette.disabledColor = new Color32(158, 164, 179, 255);
            button.colors = palette;
            button.GetComponent<SmoothButtonPunch>().SetTarget(face.rectTransform);
            return button;
        }
    }
}
