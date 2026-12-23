using UnityEngine;

namespace MiningSimulator.Ores
{
    internal struct MenuPanelEntrance
    {
        private RectTransform panel;
        private Vector2 origin, slide, center;
        private Vector3 scale;
        private float elapsed, duration, zoom, speed;
        public float Progress => panel ? elapsed / duration : 0f;

        public void Reverse(float seconds)
        {
            if (panel) speed = -duration / Mathf.Max(.01f, seconds);
        }

        public void Begin(Transform target, Vector2 offset, float initialScale, float seconds)
        {
            Finish();
            if (target is not RectTransform rect) return;
            panel = rect;
            origin = rect.anchoredPosition;
            scale = rect.localScale;
            // The side panels have top-left pivots. Keep the zoom centered on each panel.
            center = Vector2.Scale(rect.rect.center, scale);
            slide = offset;
            duration = seconds;
            speed = 1f;
            elapsed = 0f;
            zoom = 1f - initialScale;
            Tick(0f);
        }

        public void Tick(float dt)
        {
            if (!panel) return;
            if (speed == 0f)
            {
                if (elapsed == 0f && !panel.gameObject.activeInHierarchy) Finish();
                return;
            }
            elapsed = Mathf.Clamp(elapsed + dt * speed, 0f, duration);
            if (!panel.gameObject.activeInHierarchy)
            {
                Finish();
                return;
            }

            if (elapsed == duration || (elapsed == 0f && speed < 0f)) speed = 0f;
            float remaining = 1f - elapsed / duration;
            float ease = remaining * remaining * (2.4f * remaining - 1.4f);
            panel.anchoredPosition = origin + slide * ease + center * (zoom * ease);
            panel.localScale = scale * (1f - zoom * ease);
        }

        public void Finish()
        {
            if (!panel) return;
            panel.anchoredPosition = origin;
            panel.localScale = scale;
            panel = null;
        }
    }
}
