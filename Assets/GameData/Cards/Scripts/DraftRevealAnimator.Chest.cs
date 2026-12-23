using System;
using UnityEngine.Events;
using GameData.Player.Script;
using Coffee.UIExtensions;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class DraftRevealAnimator
    {
        internal const float ChestLeadIn = .70f;
        private const float ChestCharge = .45f, ChestPop = ChestLeadIn, ChestFan = .24f;
        private bool singleChest;
        private DraftRevealAnimator chestEventOwner;

        internal void InitializeSingleChest(RectTransform target, DraftRevealAnimator hooks)
        {
            root = target;
            chestEventOwner = hooks;
            CreateArtwork();
            BuildChestIntro();
            halo.rectTransform.offsetMin = new Vector2(-75f, -107f);
            halo.rectTransform.offsetMax = new Vector2(75f, 107f);
            sunburst.rectTransform.offsetMin = new Vector2(-125f, -157f);
            sunburst.rectTransform.offsetMax = new Vector2(125f, 157f);
        }

        internal Texture2D ChestSparkTexture => sparkTexture;
        internal Texture2D ChestRayTexture => rayTexture;

        internal void PlaySingleChest(RarityTier rarity, Color initialTint)
        {
            singleChest = true;
            elapsed = ChestCharge - .07f;
            BeginChestIntro(showChest: false);
            chestTier = (int)rarity;
            chestTint = initialTint;
            sunburst.color = Color.clear;
            halo.color = WithAlpha(chestTint, .60f);
        }

        internal void SetSingleChestTint(Color tint)
        {
            if (!singleChest || chestTint == tint) return;
            chestTint = tint;
            halo.color = WithAlpha(tint, halo.color.a);
            sunburst.color = WithAlpha(tint, sunburst.color.a);
            leak.color = WithAlpha(tint, leak.color.a);
        }

        internal void StopSingleChest()
        {
            singleChest = false;
            HideChestIntro();
            if (chestDim) chestDim.color = Color.clear;
        }

        private void TickSingleChest()
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < ChestPop)
            {
                TickChestIntro();
                return;
            }
            SettleSingleChest(Mathf.Clamp01((elapsed - ChestPop) / .17f));
        }

        private void SettleSingleChest(float settle)
        {
            chestDim.color = Color.clear;
            chestIntro.localScale = Vector3.one * Mathf.Lerp(1f, 1.12f, settle);
            chestIntro.localRotation = Quaternion.identity;
            chestLid.rectTransform.localRotation = Quaternion.Euler(-115f, 0, 0);
            leak.color = Color.clear;
            halo.color = WithAlpha(chestTint, .58f);
            sunburst.color = WithAlpha(chestTint, .74f);
            sunburst.rectTransform.localRotation = Quaternion.Euler(0, 0, elapsed * 24f);
        }
        [Serializable] public sealed class ChestRarityEvent : UnityEvent<RarityTier> { }
        public event Action OnChestScreenShown, OnChestShakeTick, OnChestCardsFannedOut;
        public event Action<RarityTier> OnChestLidBurst;
        [Header("Chest reveal SFX")]
        [SerializeField] private UnityEvent chestScreenShown = new(), chestShakeTick = new(), chestCardsFannedOut = new();
        [SerializeField] private ChestRarityEvent chestLidBurst = new();
        private bool chestIntroActive, emittedChest, fanFinished;
        private int chestTier, shakeBeat;
        private Color chestTint;
        private RawImage halo, sunburst, leak, chestDim;
        private RectTransform chestIntro;
        private CanvasGroup chestGroup;
        private RawImage chestBody, chestLid;
        private ParticleSystem chestSparks, shockwave;
        private Texture2D chestBodyTexture, chestLidTexture;

        private void BuildChestIntro()
        {
            chestIntro = Stretch(root, "Chest reveal origin");
            chestIntro.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            chestIntro.anchorMin = chestIntro.anchorMax = chestIntro.pivot = Vector2.one * .5f;
            chestIntro.anchoredPosition = Vector2.zero;
            chestIntro.sizeDelta = new Vector2(192, 128);
            chestGroup = chestIntro.gameObject.AddComponent<CanvasGroup>();
            chestGroup.blocksRaycasts = false;
            chestGroup.interactable = false;

            chestBodyTexture = Texture("Pixel chest body", 48, 32, PaintChestBody);
            chestLidTexture = Texture("Pixel chest lid", 48, 16, PaintChestLid);
            chestDim = Graphic(root, "Chest dark overlay", null);
            chestDim.rectTransform.offsetMin = new Vector2(-2400, -1300);
            chestDim.rectTransform.offsetMax = new Vector2(2400, 1300);
            chestDim.rectTransform.SetAsFirstSibling();
            chestDim.color = Color.clear;
            halo = Graphic(chestIntro, "Floor halo", ringTexture);
            halo.rectTransform.offsetMin = new Vector2(-55, -19);
            halo.rectTransform.offsetMax = new Vector2(55, -74);
            halo.color = Color.clear;
            sunburst = Graphic(chestIntro, "Chest god-rays", rayTexture);
            sunburst.rectTransform.offsetMin = new Vector2(-125, -145);
            sunburst.rectTransform.offsetMax = new Vector2(125, 170);
            sunburst.color = Color.clear;
            chestBody = Graphic(chestIntro, "Chest body", chestBodyTexture);
            leak = Graphic(chestIntro, "Lid light leak", sheenTexture);
            leak.rectTransform.offsetMin = new Vector2(-15, 31);
            leak.rectTransform.offsetMax = new Vector2(15, -45);
            leak.color = Color.clear;
            chestLid = Graphic(chestIntro, "Chest lid", chestLidTexture);
            var lidRect = chestLid.rectTransform;
            lidRect.anchorMin = lidRect.anchorMax = new Vector2(.5f, .44f);
            lidRect.pivot = new Vector2(.5f, .10f);
            lidRect.sizeDelta = new Vector2(192, 64);
            lidRect.anchoredPosition = Vector2.zero;

            if (sparkMaterial)
            {
                var fx = Stretch(chestIntro, "Chest gold sparks");
                fx.gameObject.SetActive(false);
                var layer = fx.gameObject.AddComponent<UIParticle>();
                layer.raycastTarget = false;
                layer.scale = 1f;
                chestSparks = Layer(fx, "Chest burst", sparkMaterial, 48, true);
                shockwave = Layer(fx, "Chest shockwave", ringMaterial, 1, false);
                var size = shockwave.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .12f, 1, 1));
                layer.RefreshParticles();
                fx.gameObject.SetActive(true);
            }
            HideChestIntro();
        }

        private void BeginChestIntro(bool showChest = true)
        {
            emittedChest = fanFinished = false;
            shakeBeat = -1;
            chestTier = 0;
            for (int i = 0; i < count; i++) chestTier = Mathf.Max(cards[i].rarity, chestTier);
            chestTint = DraftRarity.Color(chestTier);
            chestIntro.anchoredPosition = Vector2.zero;
            chestIntro.localScale = Vector3.one;
            chestIntro.localRotation = Quaternion.identity;
            chestDim.color = Color.clear;
            var hooks = chestEventOwner ? chestEventOwner : this;
            hooks.OnChestScreenShown?.Invoke();
            hooks.chestScreenShown.Invoke();
            chestIntro.gameObject.SetActive(true);
            chestIntro.SetAsLastSibling();
            chestGroup.alpha = 1f;
            chestBody.enabled = chestLid.enabled = leak.enabled = showChest;
            chestLid.rectTransform.localRotation = Quaternion.identity;
            if (chestSparks) chestSparks.Clear(false);
            if (shockwave) shockwave.Clear(false);
        }

        private void HideChestIntro()
        {
            if (chestIntro && chestIntro.gameObject.activeSelf) chestIntro.gameObject.SetActive(false);
        }

        private bool TickChestIntro()
        {
            if (elapsed >= ChestPop + ChestFan)
            {
                FinishFanOut();
                sunburst.rectTransform.localRotation = Quaternion.Euler(0, 0, elapsed * 36f);
                return false;
            }

            float charge = Mathf.Clamp01(elapsed / ChestCharge);
            float pop = Mathf.Clamp01((elapsed - ChestCharge) / (ChestPop - ChestCharge));
            float fan = Mathf.SmoothStep(0f, 1f, (elapsed - ChestPop) / ChestFan);
            float beat = charge * (2f + charge * 5f);
            float shake = Mathf.Sin(beat * 2f * Mathf.PI) * charge * (1f - pop);
            chestGroup.alpha = 1f - fan * .53f;
            if (!singleChest) chestIntro.anchoredPosition = Vector2.down * (152f * fan);
            chestIntro.localRotation = Quaternion.Euler(0, 0, shake * 7f);
            chestIntro.localScale = new Vector3(1f + shake * .14f, 1f - shake * .12f, 1f);
            chestLid.rectTransform.localRotation = Quaternion.Euler(-115f * OutBack(pop), 0, 0);
            if (!singleChest) chestDim.color = WithAlpha(Color.black, .75f * Mathf.Clamp01(elapsed * 9f));
            halo.color = WithAlpha(chestTint, .22f + .45f * charge);
            leak.color = WithAlpha(chestTint, .68f * charge * (1f - pop));
            sunburst.color = WithAlpha(chestTint, .75f * pop);
            sunburst.rectTransform.localRotation = Quaternion.Euler(0, 0, elapsed * 36f);

            int nextBeat = Mathf.FloorToInt(beat);
            if (charge < 1f && nextBeat != shakeBeat)
            {
                shakeBeat = nextBeat;
                var hooks = chestEventOwner ? chestEventOwner : this;
                hooks.OnChestShakeTick?.Invoke();
                hooks.chestShakeTick.Invoke();
            }
            if (!emittedChest && elapsed >= ChestCharge)
            {
                emittedChest = true;
                var hooks = chestEventOwner ? chestEventOwner : this;
                hooks.OnChestLidBurst?.Invoke((RarityTier)chestTier);
                hooks.chestLidBurst.Invoke((RarityTier)chestTier);
                if (shockwave)
                    shockwave.Emit(new ParticleSystem.EmitParams
                    {
                        position = singleChest ? Vector3.zero : Vector3.up * 16f, startColor = chestTint, startSize = 290f, startLifetime = .53f
                    }, 1);
                if (chestSparks)
                    for (int i = 0; i < 48; i++)
                    {
                        float angle = i * 2.399963f;
                        float speed = 130f + (i % 12) * 16f;
                        chestSparks.Emit(new ParticleSystem.EmitParams
                        {
                            velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 110f, 0),
                            startColor = Color.Lerp(chestTint, Color.white, (i % 5) * .17f),
                            startSize = 5f + i % 8,
                            startLifetime = .35f + i % 5 * .065f
                        }, 1);
                    }
            }
            if (elapsed < ChestPop) return true;

            Vector3 origin = root.TransformPoint(new Vector3(0, 18, 0));
            for (int i = 0; i < count; i++)
            {
                var card = cards[i];
                if (!card.dealt)
                {
                    card.dealt = true;
                    card.back.alpha = 1;
                    OnCardDealt?.Invoke(i);
                    cardDealt.Invoke(i);
                }
                Vector2 start = (Vector2)card.slot.InverseTransformPoint(origin) - card.slot.rect.center;
                card.pivot.anchoredPosition = Vector2.LerpUnclamped(start, Vector2.zero, fan) +
                    Vector2.up * (Mathf.Sin(fan * Mathf.PI) * 25f);
                card.pivot.localRotation = Quaternion.Euler(0, 180f, (i - 1) * 14f * (1f - fan));
                card.pivot.localScale = Vector3.one * Mathf.Lerp(.30f, 1f, fan);
            }
            return true;
        }

        private void FinishFanOut()
        {
            if (fanFinished) return;
            fanFinished = true;
            chestIntro.SetSiblingIndex(2);
            OnChestCardsFannedOut?.Invoke();
            chestCardsFannedOut.Invoke();
        }

        private static Color PaintChestBody(int x, int y)
        {
            if (x < 2 || x > 45 || y < 2 || y > 17) return Color.clear;
            if (x < 4 || x > 43 || y < 4 || y > 15) return new Color32(42, 24, 20, 255);
            if (x is 7 or 8 or 39 or 40 || y is 5 or 15) return new Color32(219, 159, 63, 255);
            if (x is >= 21 and <= 26 && y is >= 9 and <= 15)
                return x is 23 or 24 && y < 13 ? new Color32(62, 36, 22, 255) : new Color32(255, 216, 110, 255);
            int grain = (x * 7 ^ y * 31) & 11;
            return new Color32((byte)(112 + grain), (byte)(62 + grain), 34, 255);
        }

        private static Color PaintChestLid(int x, int y)
        {
            if (x < 2 || x > 45 || y < 1 || y > 14 || (y > 10 && (x < 6 || x > 41))) return Color.clear;
            if (x < 4 || x > 43 || y is 1 or 14) return new Color32(44, 27, 20, 255);
            if (y is 3 or 12 || x is 8 or 9 or 38 or 39) return new Color32(235, 177, 64, 255);
            return y > 8 ? new Color32(164, 99, 45, 255) : new Color32(112, 58, 29, 255);
        }
    }
}
