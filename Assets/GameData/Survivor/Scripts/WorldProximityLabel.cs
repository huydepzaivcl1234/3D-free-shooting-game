using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed class WorldProximityLabel
    {
        private readonly Canvas canvas;
        private readonly TMP_Text label;
        private readonly List<Renderer> renderers = new List<Renderer>(8);
        private readonly GameObject bubble;
        private Transform target;
        private float height, shownAt;
        private Bounds shrineBounds;
        private const float ShowSeconds = .24f;

        internal WorldProximityLabel(Transform parent, string name, bool withBubble = false)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(parent, false);
            root.transform.localScale = Vector3.one * .009f;
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)root.transform).sizeDelta = new Vector2(245, 52);

            if (withBubble)
            {
                var panel = new GameObject("Reply", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                bubble = panel.gameObject;
                panel.transform.SetParent(root.transform, false);
                panel.rectTransform.sizeDelta = new Vector2(252, 54);
                panel.color = new Color32(10, 26, 43, 235);
                panel.raycastTarget = false;
                bubble.SetActive(false);
            }

            label = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            label.transform.SetParent(root.transform, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8, 2);
            label.rectTransform.offsetMax = new Vector2(-8, -2);
            label.font = TMP_Settings.defaultFontAsset;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSizeMin = 19;
            label.fontSizeMax = 36;
            label.enableAutoSizing = true;
            label.raycastTarget = false;
            label.outlineColor = new Color32(20, 16, 13, 255);
            label.outlineWidth = .16f;
            Hide();
        }

        internal void Show(Transform anchor, Camera camera, string text, Color color, bool reply = false, bool centered = false)
        {
            if (bubble && bubble.activeSelf != reply) bubble.SetActive(reply);
            if (target != anchor)
            {
                target = anchor;
                shownAt = Time.unscaledTime;
                if (centered)
                {
                    // Ignore child charge rings, percentages and shockwaves.
                    shrineBounds = anchor.TryGetComponent<MeshRenderer>(out var model)
                        ? model.bounds : new Bounds(anchor.position + Vector3.up, Vector3.one);
                }
                else
                {
                    float top = anchor.position.y + .7f;
                    anchor.GetComponentsInChildren(renderers);
                    foreach (var renderer in renderers)
                        if (renderer.enabled && renderer is (MeshRenderer or SkinnedMeshRenderer))
                            top = Mathf.Max(top, renderer.bounds.max.y);
                    renderers.Clear();
                    height = top - anchor.position.y + .45f;
                }
            }

            if (label.text != text) label.text = text;
            float progress = Mathf.Clamp01((Time.unscaledTime - shownAt) / ShowSeconds);
            float eased = 1f - (1f - progress) * (1f - progress);
            color.a *= eased;
            if (label.color != color) label.color = color;
            if (canvas.worldCamera != camera) canvas.worldCamera = camera;
            float lift = height - .25f * (1f - eased);
            Vector3 point = anchor.position + Vector3.up * lift;
            if (centered)
            {
                // Project the center onto the front of the bounds along its camera ray,
                // so the model doesn't occlude the text even with a pitched camera.
                point = shrineBounds.center;
                if (shrineBounds.IntersectRay(new Ray(camera.transform.position, point - camera.transform.position),
                    out float distance))
                    point = Vector3.MoveTowards(point, camera.transform.position,
                        Mathf.Max(0f, Vector3.Distance(point, camera.transform.position) - distance + .06f));
            }
            canvas.transform.SetPositionAndRotation(point, camera.transform.rotation);
            if (!canvas.gameObject.activeSelf) canvas.gameObject.SetActive(true);
        }

        internal void Hide()
        {
            if (canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
            target = null;
        }
    }
}
