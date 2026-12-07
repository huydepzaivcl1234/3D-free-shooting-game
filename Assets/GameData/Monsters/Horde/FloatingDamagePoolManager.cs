using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [RequireComponent(typeof(Canvas), typeof(CanvasScaler))]
    [DefaultExecutionOrder(10002)]
    public sealed class FloatingDamagePoolManager : MonoBehaviour
    {
        private static readonly ProfilerMarker SpawnMarker = new("Horde.DamagePopup.Spawn");
        private static readonly ProfilerMarker AnimateMarker = new("Horde.DamagePopup.Animate");
        private static readonly Vector2 ParkedPosition = new(-99999f, -99999f);
        private static readonly Color32[] PhysicalColors =
        {
            new(255, 149, 77, 255), new(255, 190, 26, 255), new(255, 85, 20, 255)
        };
        private static readonly Color32[] MagicColors =
        {
            new(56, 189, 248, 255), new(192, 132, 252, 255), new(215, 111, 255, 255)
        };
        private static readonly Color32 PlayerHitColor = new(255, 55, 85, 255);
        private static readonly Color32 DodgeColor = new(112, 233, 255, 255);
        private static readonly float[] Peaks = { 1f, 1.15f, 1.35f, 1.35f, 1.2f };

        [SerializeField] private TMP_FontAsset damageFont;
        [SerializeField, Min(1)] private int poolSize = 300;
        [SerializeField, Min(1)] private int maxSpawnsPerFrame = 28;
        [SerializeField, Min(.1f)] private float lifetime = .72f;
        [SerializeField, Min(1f)] private float fontSize = 29f;

        public static FloatingDamagePoolManager Instance { get; private set; }
        internal bool CanPresent => source && source.enabled && !RunCheckpoint.IsRestoring;
        private Canvas source;
        private Canvas canvas;
        private RectTransform canvasRect;
        private Camera view;
        private Material standardOutline, trueDamageOutline;
        private Entry[] entries;
        private int cursor, live, spawnFrame = -1, spawnedThisFrame;
        private FloatingDamageGlyphs glyphs;
        private uint random = 0x9E3779B9u;
        private readonly HitLane[] hitLanes = new HitLane[64];

        private struct HitLane
        {
            public int x, z, next;
            public float time;
        }

        private struct Entry
        {
            public FloatingDamageLabel text;
            public RectTransform rect;
            public CanvasRenderer renderer;
            public Vector3 origin;
            public Vector3 velocity;
            public Vector2 screenOffset;
            public float age;
            public int style;
            public Material outline;
            public bool active, culled;
        }

        private void Awake()
        {
            if (Instance && Instance != this) { enabled = false; return; }
            Instance = this;
            canvas = GetComponent<Canvas>();
            canvasRect = (RectTransform)transform;
            var font = damageFont ? damageFont : TMP_Settings.defaultFontAsset;
            if (!font) { enabled = false; return; }
            standardOutline = CreateOutline(font, new Color32(13, 15, 19, 255));
            trueDamageOutline = CreateOutline(font, new Color32(62, 166, 218, 255));

            var template = CreateLabel<TextMeshProUGUI>("Damage glyph template", font);
            template.fontSharedMaterial = standardOutline;
            glyphs = new FloatingDamageGlyphs(template);
            CacheLanguage();

            entries = new Entry[Mathf.Max(1, poolSize)];
            for (int i = 0; i < entries.Length; i++)
            {
                var text = CreateLabel<FloatingDamageLabel>("Damage number", font);
                text.Initialize(standardOutline);
                var renderer = text.canvasRenderer;
                renderer.cull = true;
                entries[i] = new Entry { text = text, rect = text.rectTransform, renderer = renderer, outline = standardOutline, culled = true };
            }
            canvas.enabled = false;
            MiningLocalization.LanguageChanged += CacheLanguage;
        }

        private T CreateLabel<T>(string label, TMP_FontAsset font) where T : TextMeshProUGUI
        {
            var text = new GameObject(label, typeof(RectTransform), typeof(T)).GetComponent<T>();
            var rect = text.rectTransform;
            rect.SetParent(canvasRect, false);
            rect.sizeDelta = new Vector2(320f, 64f);
            rect.anchoredPosition = ParkedPosition;
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.richText = false;
            text.raycastTarget = false;
            text.maskable = false;
            text.extraPadding = true;
            text.isTextObjectScaleStatic = true;
            return text;
        }

        private static Material CreateOutline(TMP_FontAsset font, Color32 color)
        {
            var material = new Material(font.material);
            material.EnableKeyword("OUTLINE_ON");
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, .23f);
            material.SetColor(ShaderUtilities.ID_OutlineColor, color);
            return material;
        }

        internal void Bind(Canvas gameplayCanvas)
        {
            if (source == gameplayCanvas) return;
            Clear();
            source = gameplayCanvas;
        }

        private void CacheLanguage() => glyphs.BakeDodge(MiningLocalization.TextKey("HORDE_HUD_DODGE", "DODGE"));

        private void OnDestroy()
        {
            MiningLocalization.LanguageChanged -= CacheLanguage;
            if (Instance == this) Instance = null;
            if (standardOutline) Destroy(standardOutline);
            if (trueDamageOutline) Destroy(trueDamageOutline);
        }

        public void SpawnDamage(Vector3 worldPosition, float finalDamage, CombatDamageType type = CombatDamageType.Physical, int critTier = 0)
        {
            if (finalDamage <= 0f || !float.IsFinite(finalDamage)) return;
            Spawn(worldPosition, finalDamage < 1f ? finalDamage : Mathf.Round(finalDamage), type, Mathf.Clamp(critTier, 0, 3));
        }

        public void SpawnDodge(Vector3 playerPosition) => Spawn(playerPosition, 0f, CombatDamageType.Physical, 4);

        internal void SpawnPlayerDamage(Vector3 position, float damage) =>
            Spawn(position, Mathf.Max(1f, Mathf.Round(damage)), CombatDamageType.Physical, 0, playerHit: true);

        private void Spawn(Vector3 worldPosition, float amount, CombatDamageType type, int style, bool playerHit = false)
        {
            if (!CanPresent || entries == null) return;
            int frame = Time.frameCount;
            if (spawnFrame != frame) { spawnFrame = frame; spawnedThisFrame = 0; }
            if (spawnedThisFrame >= maxSpawnsPerFrame) return;
            using var marker = SpawnMarker.Auto();
            spawnedThisFrame++;

            // Equal lifetimes preserve FIFO order, even after the ring wraps.
            ref var entry = ref entries[cursor];
            if (++cursor == entries.Length) cursor = 0;
            if (!entry.active) live++;
            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            float side = ((random & 65535u) / 32767.5f - 1f) * (style == 0 ? .35f : .85f);
            entry.origin = worldPosition + new Vector3(side * .2f, 0f, 0f);
            entry.velocity = new Vector3(side, 3.7f + Mathf.Min(style, 3) * .32f, 0f);
            entry.screenOffset = style == 4 ? Vector2.zero : ChooseHitLane(worldPosition);
            entry.age = 0f;
            entry.style = style;
            entry.active = true;
            var targetOutline = type == CombatDamageType.True ? trueDamageOutline : standardOutline;
            if (entry.outline != targetOutline)
            {
                entry.outline = targetOutline;
                entry.text.fontSharedMaterial = targetOutline;
            }
            var color = playerHit ? PlayerHitColor : style == 4 ? DodgeColor : DamageColor(type, style);
            entry.renderer.SetAlpha(1f);
            entry.rect.localScale = Vector3.one * Peaks[style];
            glyphs.Draw(entry.text, amount, style, color);
        }

        private static Color32 DamageColor(CombatDamageType type, int critTier)
        {
            int tier = Mathf.Min(critTier, 2);
            return type switch
            {
                CombatDamageType.True => Color.white,
                CombatDamageType.Magic => MagicColors[tier],
                _ => PhysicalColors[tier]
            };
        }

        private Vector2 ChooseHitLane(Vector3 point)
        {
            int x = Mathf.FloorToInt(point.x * 2f), z = Mathf.FloorToInt(point.z * 2f);
            ref var lane = ref hitLanes[(unchecked(x * 73856093 ^ z * 19349663)) & (hitLanes.Length - 1)];
            float now = Time.unscaledTime;
            if (lane.x != x || lane.z != z || now - lane.time > .18f)
                lane = new HitLane { x = x, z = z };
            lane.time = now;
            int slot = lane.next;
            lane.next = (slot + 1) % 9;
            int column = slot % 3;
            float side = column == 1 ? -88f : column == 2 ? 88f : 0f;
            return new Vector2(side, slot / 3 * 49f + (column == 2 ? 17f : 0f));
        }

        private void LateUpdate()
        {
            if (entries == null) return;
            bool show = CanPresent;
            if (canvas.enabled != show) canvas.enabled = show;
            if (!show) { Clear(); return; }
            if (live == 0) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!view) return;

            using var marker = AnimateMarker.Auto();
            float dt = Time.deltaTime;
            Rect viewport = view.pixelRect;
            float inverseScale = 1f / canvas.scaleFactor;
            Vector2 halfViewport = viewport.size * (.5f * inverseScale);
            Vector2 viewportCenter = (viewport.center - canvas.pixelRect.center) * inverseScale;
            Matrix4x4 viewProjection = view.projectionMatrix * view.worldToCameraMatrix;
            float inverseLifetime = 1f / lifetime;
            float popEnd = lifetime / 3.75f;
            for (int i = 0; i < entries.Length; i++)
            {
                ref var entry = ref entries[i];
                if (!entry.active) continue;
                float previousAge = entry.age;
                entry.age += dt;
                if (entry.age >= lifetime) { Hide(ref entry); continue; }
                Vector3 world = entry.origin + entry.velocity * entry.age;
                world.y -= 7.3f * entry.age * entry.age;
                Vector4 clip = viewProjection * new Vector4(world.x, world.y, world.z, 1f);
                bool visible = clip.w > 0f && Mathf.Abs(clip.x) <= clip.w && Mathf.Abs(clip.y) <= clip.w && Mathf.Abs(clip.z) <= clip.w;
                bool wasCulled = entry.culled;
                if (wasCulled == visible)
                    entry.renderer.cull = entry.culled = !visible;
                if (!visible) continue;
                float inverseDepth = 1f / clip.w;
                entry.rect.anchoredPosition = viewportCenter +
                    new Vector2(clip.x * inverseDepth * halfViewport.x, clip.y * inverseDepth * halfViewport.y) + entry.screenOffset;
                float t = entry.age * inverseLifetime;
                if ((dt > 0f && previousAge < popEnd) || wasCulled)
                {
                    float pop = 1f - Mathf.Clamp01(t * 3.75f);
                    entry.rect.localScale = Vector3.one * Mathf.Lerp(1f, Peaks[entry.style], pop * pop);
                }
                if (t > .45f)
                    entry.renderer.SetAlpha(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, t)));
            }
        }

        private void Clear()
        {
            if (live == 0) return;
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].active) Hide(ref entries[i]);
            cursor = 0;
            System.Array.Clear(hitLanes, 0, hitLanes.Length);
        }

        private void Hide(ref Entry entry)
        {
            entry.active = false;
            entry.rect.anchoredPosition = ParkedPosition;
            entry.renderer.cull = entry.culled = true;
            live--;
        }
    }
}
