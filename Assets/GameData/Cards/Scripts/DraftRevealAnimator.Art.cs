using System;
using Coffee.UIExtensions;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class DraftRevealAnimator
    {
        Texture2D backTexture, rayTexture, sheenTexture, vignetteTexture, sparkTexture, ringTexture;
        Material sparkMaterial, ringMaterial;

        Card BuildCard(Button button)
        {
            var slot = (RectTransform)button.transform;
            int childCount = slot.childCount;
            var pivot = Stretch(slot, "CardPivot");
            pivot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var front = Stretch(pivot, "CardFront");
            for (int i = childCount - 1; i >= 0; i--)
            {
                var child = slot.GetChild(i);
                if (child.name == "Card back") continue;
                child.SetParent(front, false);
                child.SetAsFirstSibling();
            }

            var back = Graphic(pivot, "CardBack", backTexture);
            back.rectTransform.localRotation = Quaternion.Euler(0, 180, 0);
            var mask = Stretch(front, "FoilMask");
            mask.gameObject.AddComponent<RectMask2D>();
            var sheen = Graphic(mask, "FoilSheen", sheenTexture);
            sheen.color = Color.clear;
            var rays = Graphic(front, "Relic radiance", rayTexture);
            rays.rectTransform.SetSiblingIndex(2);
            rays.rectTransform.anchorMin = rays.rectTransform.anchorMax = new Vector2(.5f, 1);
            rays.rectTransform.anchoredPosition = new Vector2(0, -130);
            rays.rectTransform.sizeDelta = Vector2.one * 202;
            rays.color = Color.clear;

            var card = new Card
            {
                random = new Unity.Mathematics.Random((uint)(17 + slot.GetSiblingIndex())),
                button = button,
                slot = slot,
                pivot = pivot,
                front = front.gameObject.AddComponent<CanvasGroup>(),
                back = back.gameObject.AddComponent<CanvasGroup>(),
                oldFx = slot.GetComponent<UpgradeChoiceFx>(),
                rays = rays,
                sheen = sheen
            };
            card.back.alpha = 0;
            card.back.blocksRaycasts = false;
            if (sparkMaterial && ringMaterial)
            {
                var fx = Stretch(slot, "Rarity UIParticle");
                fx.gameObject.SetActive(false);
                card.particles = fx.gameObject.AddComponent<UIParticle>();
                card.particles.raycastTarget = false;
                card.particles.scale = 1;
                card.burst = Layer(fx, "Reveal Burst System", sparkMaterial, 80, true);
                card.rings = Layer(fx, "Shockwave Ring System", ringMaterial, 4, false);
                card.embers = Layer(fx, "Continuous Rising Embers System", sparkMaterial, 40, true);
                var size = card.rings.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .16f, 1, 1));
                card.particles.RefreshParticles();
                fx.gameObject.SetActive(true);
            }
            return card;
        }

        static ParticleSystem Layer(RectTransform parent, string label, Material material, int capacity, bool tiles)
        {
            var node = new GameObject(label);
            node.SetActive(false);
            node.transform.SetParent(parent, false);
            var system = node.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.useUnscaledTime = true;
            main.loop = false;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.9f, .38f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            if (tiles)
            {
                var sheet = system.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = 2;
                sheet.numTilesY = 1;
                sheet.cycleCount = 1;
                sheet.frameOverTime = 0;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0, .99f);
            }
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.maxParticleSize = 3;
            node.SetActive(true);
            return system;
        }

        static void ClearParticles(Card card)
        {
            if (!card.particles) return;
            card.burst.Clear(false);
            card.rings.Clear(false);
            card.embers.Clear(false);
        }

        static void EmitReveal(Card card)
        {
            if (!card.particles) return;
            // Emit on ParticleSystem directly so Coffee does not wrap each burst in a delegate.
            int count = Burst[card.rarity];
            var center = new Vector3(0, card.slot.rect.height * .23f, 0);
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.399963f;
                float speed = 85 + i % 11 * 12;
                card.burst.Emit(new ParticleSystem.EmitParams
                {
                    position = center,
                    velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 30, 0),
                    startColor = Color.Lerp(card.tint, Color.white, (i % 4) * .18f),
                    startSize = 5 + i % 6 * 2,
                    startLifetime = .38f + i % 7 * .056f,
                    rotation = i * 17
                }, 1);
            }
            if (card.rarity >= 2) EmitRing(card, 1);
        }

        static void EmitRing(Card card, float opacity)
        {
            if (!card.rings) return;
            card.rings.Emit(new ParticleSystem.EmitParams
            {
                position = new Vector3(0, card.slot.rect.height * .23f, 0),
                startColor = WithAlpha(card.tint, opacity),
                startSize = Mathf.Max(card.slot.rect.width, card.slot.rect.height) * 1.65f,
                startLifetime = .52f
            }, 1);
        }

        static void EmitEmber(Card card)
        {
            if (!card.embers) return;
            card.embers.Emit(new ParticleSystem.EmitParams
            {
                position = new Vector3((card.random.NextBool() ? 1 : -1) * card.random.NextFloat(.405f, .48f) * card.slot.rect.width,
                    card.random.NextFloat(-.38f, .32f) * card.slot.rect.height, 0),
                velocity = new Vector3(card.random.NextFloat(-9f, 9f), card.random.NextFloat(45f, 115f), 0),
                startColor = card.tint,
                startSize = card.random.NextFloat(4f, 10f),
                startLifetime = card.random.NextFloat(.45f, .95f)
            }, 1);
        }

        void CreateArtwork()
        {
            backTexture = Texture("Iron crest", 96, 128, PaintBack);
            rayTexture = Texture("Pixel sunburst", 128, 128, (x, y) =>
            {
                var p = new Vector2(x - 63.5f, y - 63.5f) / 64f;
                float r = p.magnitude;
                float ray = Mathf.Abs(Mathf.Sin(Mathf.Atan2(p.y, p.x) * 9));
                float halo = Mathf.Clamp01(1 - Mathf.Abs(r - .65f) * 4f);
                float flare = Mathf.SmoothStep(1, 0, r) * (ray > .9f ? 1 : ray > .78f ? .48f : .07f);
                return new Color(1, 1, 1, Mathf.Clamp01(halo * halo * .46f + flare));
            });
            sheenTexture = Texture("Pixel foil", 64, 64, (x, y) =>
            {
                float band = Mathf.Abs(x - 31.5f - (y - 31.5f) * .53f);
                return new Color(1, 1, 1, band < 1.5f ? 1 : band < 4 ? .48f : band < 8 ? .20f : 0);
            });
            vignetteTexture = Texture("Draft spotlight", 96, 64, (x, y) =>
            {
                var p = new Vector2((x - 47.5f) / 48f, (y - 31.5f) / 32f);
                return new Color(1, 1, 1, Mathf.SmoothStep(0, 1, (p.magnitude - .25f) / .60f));
            });
            sparkTexture = Texture("Pixel and four-point star", 32, 16, (x, y) =>
            {
                float dx = Mathf.Abs((x % 16) - 7.5f), dy = Mathf.Abs(y - 7.5f);
                bool solid = x < 16 ? Mathf.Max(dx, dy) <= 4.5f :
                    dx + dy < 4.5f || Mathf.Max(dx, dy) < 7 && Mathf.Min(dx, dy) < 1;
                return solid ? Color.white : new Color(1, 1, 1, 0);
            });
            ringTexture = Texture("Pixel shockwave", 96, 96, (x, y) =>
            {
                float r = new Vector2(x - 47.5f, y - 47.5f).magnitude;
                float a = r >= 41 && r <= 44 ? 1 : r >= 38 && r <= 45 ? .29f : 0;
                return new Color(1, 1, 1, a);
            });

            if (!particleShader) particleShader = Shader.Find("UI/Additive");
            if (particleShader)
            {
                sparkMaterial = ParticleMaterial(sparkTexture);
                ringMaterial = ParticleMaterial(ringTexture);
            }
        }

        static Color PaintBack(int x, int y)
        {
            int edge = Mathf.Min(Mathf.Min(x, 95 - x), Mathf.Min(y, 127 - y));
            int dx = Mathf.Abs(2 * x - 95), dy = Mathf.Abs(2 * y - 127);
            if (edge < 2) return new Color32(8, 10, 18, 255);
            int rivet = (dx - 79) * (dx - 79) + (dy - 111) * (dy - 111);
            if (rivet <= 28) return rivet < 11 ? new Color32(192, 159, 101, 255) : new Color32(92, 66, 42, 255);
            if (edge < 7) return edge == 3 ? new Color32(118, 103, 82, 255) : new Color32(54, 59, 68, 255);
            if (edge == 12) return new Color32(75, 66, 57, 255);
            int diamond = dx * 5 + dy * 3;
            if (diamond is >= 157 and <= 178 || diamond is >= 195 and <= 201)
                return new Color32(169, 129, 59, 255);
            if (diamond < 129 && (dx < 5 || dy < 5 || Mathf.Abs(dx - dy) < 5 && diamond < 78))
                return new Color32(250, 209, 120, 255);
            int grain = (x * 19 ^ y * 37) & 7;
            return new Color32((byte)(22 + grain), (byte)(27 + grain), (byte)(36 + grain), 255);
        }

        Material ParticleMaterial(Texture2D texture)
        {
            // Coffee bakes the particles into Canvas geometry. Use its particle shader's UI vertex layout.
            var material = new Material(particleShader) { name = texture.name, mainTexture = texture };
            return material;
        }

        static Texture2D Texture(string name, int width, int height, Func<int, int, Color> paint)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) pixels[x + y * width] = paint(x, y);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        static RectTransform Stretch(RectTransform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        static RawImage Graphic(RectTransform parent, string name, Texture2D texture)
        {
            var rect = Stretch(parent, name);
            rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        void OnDestroy()
        {
            Destroy(sparkMaterial);
            Destroy(ringMaterial);
            Destroy(sparkTexture);
            Destroy(ringTexture);
            Destroy(backTexture);
            Destroy(rayTexture);
            Destroy(sheenTexture);
            Destroy(vignetteTexture);
            Destroy(chestBodyTexture);
            Destroy(chestLidTexture);
        }
    }
}
