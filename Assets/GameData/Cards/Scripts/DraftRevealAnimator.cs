using System;
using Coffee.UIExtensions;
using GameData.Player.Script;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public enum RarityTier { Common, Uncommon, Rare, Epic, Legendary }

    [DisallowMultipleComponent]
    public sealed partial class DraftRevealAnimator : MonoBehaviour
    {
        [Serializable] public sealed class SlotEvent : UnityEvent<int> { }
        [Serializable] public sealed class RevealEvent : UnityEvent<int, RarityTier> { }

        public event Action<int> OnCardDealt;
        public event Action<int> OnLegendaryChargeStart;
        public event Action<int, RarityTier> OnCardFlippedReveal;
        public event Action<int> OnCardHovered;
        public event Action OnRerollTriggered;

        [Header("Draft SFX")]
        [SerializeField] SlotEvent cardDealt = new();
        [SerializeField] SlotEvent legendaryChargeStart = new();
        [SerializeField] RevealEvent cardFlippedReveal = new();
        [SerializeField] SlotEvent cardHovered = new();
        [SerializeField] UnityEvent rerollTriggered = new();
        [SerializeField] Shader particleShader;

        static readonly float[] Lift = { .06f, .07f, .08f, .14f, .30f };
        static readonly float[] Flip = { .32f, .36f, .42f, .54f, .95f };
        static readonly int[] Burst = { 14, 22, 32, 48, 80 };
        const float Deal = .10f, Stagger = .09f, TurnBack = .22f;
        readonly Card[] cards = new Card[3];
        MiningCardSystem owner;
        RectTransform root;
        Canvas canvas;
        RawImage vignette;
        int count;
        float elapsed, shakeTime;
        bool running, closing, legacySuspended;
        Vector2 rest;

        sealed class Card
        {
            public Button button;
            public RectTransform slot, pivot;
            public CanvasGroup front, back;
            public RawImage sheen, rays;
            public UpgradeChoiceFx oldFx;
            public bool restoreOldFx;
            public ParticleSystem burst, rings, embers;
            public UIParticle particles;
            public int rarity;
            public Color tint;
            public bool dealt, charging, flipped, locked, hovered, secondRing;
            public float emberTime;
            public Vector2 tilt;
            public float zoom;
            public Unity.Mathematics.Random random;
        }

        internal bool Initialize(MiningCardSystem system, UpgradePanelView view)
        {
            if (root) return true;
            if (!view || !view.cardsRoot || view.slots.Length != cards.Length) return false;
            for (int i = 0; i < cards.Length; i++)
                if (view.slots[i] == null || !view.slots[i].button) return false;

            owner = system;
            root = view.cardsRoot;
            canvas = root.GetComponentInParent<Canvas>();
            CreateArtwork();
            vignette = Graphic(root, "Reveal vignette", vignetteTexture);
            vignette.rectTransform.SetAsFirstSibling();
            vignette.rectTransform.offsetMin = new Vector2(-260, -180);
            vignette.rectTransform.offsetMax = new Vector2(260, 180);
            vignette.color = Color.clear;
            for (int i = 0; i < cards.Length; i++) cards[i] = BuildCard(view.slots[i].button);
            BuildChestIntro();
            return true;
        }

        internal bool Busy => running && (closing || !cards[count - 1].locked);
        internal bool CanChoose(int slot) => running && !closing && slot < count && cards[slot].locked;

        internal void SuspendLegacy()
        {
            if (legacySuspended) return;
            legacySuspended = true;
            foreach (var card in cards)
            {
                card.restoreOldFx = card.oldFx && card.oldFx.enabled;
                if (card.restoreOldFx) card.oldFx.enabled = false;
            }
        }

        internal void Begin(System.Collections.Generic.IReadOnlyList<SurvivorUpgradeData.Offer> offers, bool fromChest = false)
        {
            if (!running) rest = root.anchoredPosition;
            count = Mathf.Min(cards.Length, offers.Count);
            running = count > 0;
            closing = false;
            elapsed = shakeTime = 0;
            root.anchoredPosition = rest;
            vignette.color = Color.clear;
            chestIntroActive = fromChest && running;
            if (chestDim) chestDim.color = Color.clear;
            for (int i = 0; i < count; i++)
            {
                var card = cards[i];
                card.rarity = Mathf.Clamp(offers[i].rarity, 0, 4);
                card.tint = DraftRarity.Color(card.rarity);
                card.dealt = card.charging = card.flipped = card.locked = card.hovered = false;
                card.secondRing = false;
                card.emberTime = 0;
                card.tilt = Vector2.zero;
                card.zoom = 1;
                card.button.interactable = false;
                card.pivot.anchoredPosition = new Vector2(0, -45);
                card.pivot.localScale = Vector3.one * .88f;
                card.pivot.localRotation = Quaternion.Euler(0, 180, 0);
                card.sheen.color = card.rays.color = Color.clear;
                card.front.alpha = card.back.alpha = 0;
                card.front.blocksRaycasts = false;
                ClearParticles(card);
            }
            if (chestIntroActive) BeginChestIntro();
            else HideChestIntro();
        }

        internal void Reroll()
        {
            closing = true;
            elapsed = 0;
            for (int i = 0; i < count; i++)
            {
                var card = cards[i];
                card.button.interactable = false;
                card.front.blocksRaycasts = false;
                card.sheen.color = card.rays.color = Color.clear;
                ClearParticles(card);
            }
            OnRerollTriggered?.Invoke();
            rerollTriggered.Invoke();
        }

        internal void End()
        {
            if (!root) return;
            if (running) root.anchoredPosition = rest;
            running = closing = legacySuspended = chestIntroActive = false;
            HideChestIntro();
            if (chestDim) chestDim.color = Color.clear;
            vignette.color = Color.clear;
            foreach (var card in cards)
            {
                ClearParticles(card);
                card.pivot.anchoredPosition = Vector2.zero;
                card.pivot.localScale = Vector3.one;
                card.pivot.localRotation = Quaternion.identity;
                card.front.alpha = 1;
                card.front.blocksRaycasts = true;
                card.back.alpha = 0;
                card.sheen.color = card.rays.color = Color.clear;
                if (card.restoreOldFx) card.oldFx.enabled = true;
                card.restoreOldFx = false;
            }
        }

        void Update()
        {
            if (singleChest)
            {
                TickSingleChest();
                return;
            }
            if (!running) return;
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            if (closing)
            {
                float t = Mathf.Clamp01(elapsed / TurnBack);
                for (int i = 0; i < count; i++)
                {
                    var card = cards[i];
                    float angle = t < .5f ? Mathf.Lerp(card.tilt.y, 90, t * 2) : Mathf.Lerp(90, 180, t * 2 - 1);
                    card.pivot.localRotation = Quaternion.Euler(card.tilt.x * (1 - t), angle, 0);
                    card.pivot.localScale = Vector3.one * Mathf.Lerp(card.zoom, 1, t);
                    card.front.alpha = t < .5f ? 1 : 0;
                    card.back.alpha = 1 - card.front.alpha;
                }
                if (t >= 1f) owner.CompleteDraftReroll();
                return;
            }

            if (chestIntroActive && TickChestIntro()) return;
            var mouse = Mouse.current;
            var pointer = mouse != null ? mouse.position.ReadValue() : Vector2.negativeInfinity;
            float dim = 0;
            for (int i = 0; i < count; i++)
                dim = Mathf.Max(dim, TickCard(cards[i], i, dt, pointer, mouse != null));
            vignette.color = new Color(0, 0, 0, dim);
            if (shakeTime > 0)
            {
                shakeTime = Mathf.Max(0, shakeTime - dt);
                root.anchoredPosition = rest + new Vector2(Mathf.Sin(shakeTime * 105) * shakeTime * 28, 0);
            }
        }

        float TickCard(Card card, int index, float dt, Vector2 pointer, bool hasPointer)
        {
            float age = elapsed - Stagger * index - (chestIntroActive ? ChestPop + ChestFan : 0f);
            if (age < 0) return 0;
            if (!card.dealt)
            {
                card.dealt = true;
                card.back.alpha = 1;
                OnCardDealt?.Invoke(index);
                cardDealt.Invoke(index);
            }
            float liftTime = Lift[card.rarity];
            float flipTime = Flip[card.rarity];
            float liftAge = age;
            float phase = Mathf.Clamp01((liftAge - liftTime) / flipTime);
            float deal = chestIntroActive ? 1f : Mathf.SmoothStep(0, 1, age / Deal);
            float charge = Mathf.Clamp01(liftAge / liftTime);
            float lift = Mathf.Sin(charge * Mathf.PI * .5f) * (card.rarity == 4 ? 28 : card.rarity == 3 ? 14 : 5) * (1 - phase);
            float jitter = card.rarity >= 3 ? Mathf.Sin(age * 96) * charge * (1 - phase) * (card.rarity == 4 ? 3f : 1.4f) : 0;
            card.pivot.anchoredPosition = new Vector2(jitter, -45 * (1 - deal) + lift);

            if (liftAge >= 0 && card.rarity == 4 && !card.charging)
            {
                card.charging = true;
                OnLegendaryChargeStart?.Invoke(index);
                legendaryChargeStart.Invoke(index);
            }
            if (phase >= .5f && !card.flipped)
            {
                card.flipped = true;
                card.front.alpha = 1;
                card.back.alpha = 0;
                EmitReveal(card);
                OnCardFlippedReveal?.Invoke(index, (RarityTier)card.rarity);
                cardFlippedReveal.Invoke(index, (RarityTier)card.rarity);
            }

            if (phase < 1)
            {
                float angle = phase < .5f ? Mathf.SmoothStep(180, 90, phase * 2) : 90 * (1 - OutBack(phase * 2 - 1));
                card.pivot.localRotation = Quaternion.Euler(0, angle, 0);
                card.pivot.localScale = Vector3.one * Mathf.Lerp(.88f, 1, deal);
            }
            else
            {
                if (!card.locked)
                {
                    card.locked = true;
                    card.button.interactable = true;
                    card.front.blocksRaycasts = true;
                    if (card.rarity == 4) shakeTime = .18f;
                }
                TickHover(card, index, dt, pointer, hasPointer);
            }

            float revealAge = liftAge - liftTime - flipTime * .5f;
            float sheen = Mathf.Clamp01(revealAge / .44f);
            if (card.flipped && sheen < 1)
            {
                card.sheen.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-.8f, .8f, sheen) * card.slot.rect.width, 0);
                card.sheen.color = WithAlpha(card.tint, Mathf.Sin(sheen * Mathf.PI) * (.16f + .045f * card.rarity));
            }
            else card.sheen.color = Color.clear;

            if (card.rarity >= 2)
            {
                float rays = card.flipped ? .24f + .16f * (card.rarity - 2) : card.rarity >= 3 ? charge * .46f : 0;
                var raysRect = card.rays.rectTransform;
                raysRect.localPosition = root.InverseTransformPoint(card.slot.TransformPoint(card.slot.rect.center));
                raysRect.sizeDelta = Vector2.one * (Mathf.Max(card.slot.rect.width, card.slot.rect.height) + 110);
                card.rays.color = WithAlpha(card.tint, rays);
                card.rays.rectTransform.localRotation = Quaternion.Euler(0, 0, age * (card.rarity == 4 ? 28 : 15));
            }
            if (card.rarity == 4 && revealAge >= .14f && !card.secondRing)
            {
                card.secondRing = true;
                EmitRing(card, .8f);
            }
            if (card.flipped && card.rarity >= 3)
            {
                card.emberTime += dt * (card.rarity == 4 ? 22f : 12f);
                int sparks = Mathf.Min(5, Mathf.FloorToInt(card.emberTime));
                card.emberTime -= sparks;
                for (int i = 0; i < sparks; i++) EmitEmber(card);
            }
            return card.rarity >= 3 ? (card.rarity == 4 ? .60f : .35f) * charge * (1 - Mathf.Clamp01((liftAge - liftTime - flipTime) / .37f)) : 0;
        }

        void TickHover(Card card, int index, float dt, Vector2 pointer, bool hasPointer)
        {
            var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 local = default;
            bool hovered = hasPointer && RectTransformUtility.ScreenPointToLocalPointInRectangle(card.slot, pointer, camera, out local) &&
                card.slot.rect.Contains(local);
            if (hovered && !card.hovered)
            {
                owner.PlayDraftHover();
                OnCardHovered?.Invoke(index);
                cardHovered.Invoke(index);
            }
            card.hovered = hovered;
            var rect = card.slot.rect;
            Vector2 tilt = hovered ? new Vector2(-18 * (local.y - rect.center.y) / rect.height,
                18 * (local.x - rect.center.x) / rect.width) : Vector2.zero;
            float blend = 1 - Mathf.Exp(-17 * dt);
            card.tilt = Vector2.Lerp(card.tilt, tilt, blend);
            card.zoom = Mathf.Lerp(card.zoom, hovered ? 1.04f : 1f, blend);
            card.pivot.localRotation = Quaternion.Euler(card.tilt.x, card.tilt.y, 0);
            card.pivot.localScale = Vector3.one * card.zoom;
        }

        static float OutBack(float t)
        {
            float x = t - 1;
            return 1 + x * x * (2.35f * x + 1.35f);
        }

        static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);
    }
}
