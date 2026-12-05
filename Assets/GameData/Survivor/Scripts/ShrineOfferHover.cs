using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    [RequireComponent(typeof(Button))]
    internal sealed class ShrineOfferHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Button button;
        private Outline rim;
        private Color accent;
        private float emphasis;
        private bool hovered;

        private void Awake()
        {
            button = GetComponent<Button>();
            rim = gameObject.AddComponent<Outline>();
            rim.effectDistance = new Vector2(3f, -3f);
            rim.useGraphicAlpha = false;
            rim.enabled = false;
        }

        internal void SetAccent(Color color) => accent = color;

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;
        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        private void Update()
        {
            bool highlight = hovered && button.IsInteractable();
            float next = Mathf.MoveTowards(emphasis, highlight ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            if (next == emphasis) return;

            emphasis = next;
            float zoom = Mathf.SmoothStep(1f, 1.035f, emphasis);
            float punch = Mathf.Sin(emphasis * Mathf.PI) * .025f;
            transform.localScale = Vector3.one * (zoom + punch);
            rim.enabled = emphasis > 0f;
            if (rim.enabled)
                rim.effectColor = new Color(accent.r, accent.g, accent.b, emphasis * .95f);
        }

        private void OnDisable()
        {
            hovered = false;
            emphasis = 0f;
            transform.localScale = Vector3.one;
            if (rim) rim.enabled = false;
        }
    }
}
