using System.Collections.Generic;
using GameData.Player.Script;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(15000)]
    internal sealed class SkullVictoryPresentation : MonoBehaviour
    {
        private const float FadeSeconds = 1.6f;
        private static SkullVictoryPresentation active;
        private readonly List<Behaviour> paused = new();
        private CharacterHealth player;
        private Camera cameraView;
        private Vector3 cameraPosition;
        private Quaternion cameraRotation;
        private Image fade;
        private GameObject result;
        private Button menu;
        private TMP_Text message;
        private float elapsed, previousScale;
        private bool returning;
        internal static bool IsActive => active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => active = null;

        internal static void Show(CharacterHealth player, bool animate)
        {
            if (active || !player) return;
            var root = new GameObject("Skull Boss victory");
            SceneManager.MoveGameObjectToScene(root, player.gameObject.scene);
            active = root.AddComponent<SkullVictoryPresentation>();
            active.Begin(player, animate);
        }

        internal static void Dismiss(CharacterHealth player)
        {
            if (active && active.player == player) Destroy(active.gameObject);
        }

        private void Begin(CharacterHealth target, bool animate)
        {
            player = target;
            previousScale = Time.timeScale;
            var follow = player.GetComponent<TopDownSurvivor>();
            cameraView = follow && follow.viewCamera ? follow.viewCamera : Camera.main;
            if (cameraView)
            {
                cameraPosition = cameraView.transform.position;
                cameraRotation = cameraView.transform.rotation;
            }

            Pause(follow);
            Pause(player.GetComponent<PlayerController1>());
            Pause(player.GetComponent<FullBodyFirstPerson>());
            Pause(player.GetComponent<SurvivorAutoCombat>());
            player.SetDamageEnabled(false);
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            BuildOverlay();
            if (!animate) Complete();
        }

        private void Pause(Behaviour behaviour)
        {
            if (!behaviour || !behaviour.enabled) return;
            paused.Add(behaviour);
            behaviour.enabled = false;
        }

        private void BuildOverlay()
        {
            var overlay = new GameObject("Victory screen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 2;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            fade = new GameObject("Fade", typeof(Image)).GetComponent<Image>();
            var rect = fade.rectTransform;
            rect.SetParent(overlay.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            fade.color = Color.clear; // Also blocks clicks while the scene is still visible.

            result = new GameObject("Result", typeof(RectTransform));
            result.transform.SetParent(overlay.transform, false);
            Label(result.transform, MiningLocalization.Text("VICTORY", "CHIẾN THẮNG"),
                new Vector2(0, 68), new Vector2(730, 92), 66).color = new Color32(255, 218, 131, 255);
            message = Label(result.transform, MiningLocalization.Text("Skull Boss defeated", "Đã hạ Skull Boss"),
                new Vector2(0, -2), new Vector2(850, 48), 29);
            var button = new GameObject("Main Menu", typeof(Image), typeof(Button));
            var buttonRect = button.GetComponent<RectTransform>();
            buttonRect.SetParent(result.transform, false);
            buttonRect.anchoredPosition = new Vector2(0, -103);
            buttonRect.sizeDelta = new Vector2(286, 65);
            var background = button.GetComponent<Image>();
            StoneSettings.Inset(background);
            menu = button.GetComponent<Button>();
            menu.targetGraphic = background;
            menu.onClick.AddListener(ReturnToMenu);
            Label(buttonRect, MiningLocalization.Text("Main Menu", "Về menu chính"),
                Vector2.zero, buttonRect.sizeDelta, 26).color = StoneSettings.Ink;
            result.SetActive(false);
        }

        private static TMP_Text Label(Transform parent, string text, Vector2 position, Vector2 size, float fontSize)
        {
            var label = new GameObject("Text", typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.rectTransform.SetParent(parent, false);
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        private void LateUpdate() => Tick(Time.unscaledDeltaTime);

        private void Tick(float dt)
        {
            if (Time.timeScale != 0f) Time.timeScale = 0f;
            if (cameraView) cameraView.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
            if (result.activeSelf) return;
            elapsed += Mathf.Min(.05f, dt);
            float t = Mathf.Clamp01(elapsed / FadeSeconds);
            fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, t));
            if (t >= 1f) Complete();
        }

        private void Complete()
        {
            fade.color = Color.black;
            result.SetActive(true);
        }

        private void ReturnToMenu()
        {
            if (returning) return;
            returning = MenuSceneHandoff.ReturnToMenu(error =>
            {
                returning = false;
                menu.interactable = true;
                message.text = string.IsNullOrWhiteSpace(error)
                    ? MiningLocalization.Text("Could not save. Try Main Menu again.", "Chưa lưu được. Hãy thử về menu lại.")
                    : error;
            });
            menu.interactable = !returning;
        }

        private void OnDestroy()
        {
            if (active == this) active = null;
            if (returning) return;
            foreach (var behaviour in paused) if (behaviour) behaviour.enabled = true;
            if (player) player.SetDamageEnabled(true);
            if (Time.timeScale == 0f) Time.timeScale = previousScale;
        }
    }
}
