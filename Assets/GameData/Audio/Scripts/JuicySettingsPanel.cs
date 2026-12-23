using TMPro;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>
    /// Animation-only companion for the existing MiningAudioSettingsPanel. It forwards the
    /// optional bottom close button through the already-wired top close button.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class JuicySettingsPanel : AnimatedPanel
    {
        [SerializeField] private RectTransform panelBody;
        [SerializeField] private UnityEngine.UI.Button existingCloseButton;
        [SerializeField] private UnityEngine.UI.Button bottomCloseButton;
        [SerializeField] private TextMeshProUGUI bottomCloseLabel;
        [Min(0.01f), SerializeField] private float openDuration = 0.18f;
        [Range(0.5f, 1f), SerializeField] private float openStartScale = 0.88f;

        private bool gameplayPause;

        internal UnityEngine.UI.Button ForwardedCloseButton =>
            existingCloseButton ? bottomCloseButton : null;

        protected override RectTransform Body => panelBody;
        protected override float OpenDuration => openDuration;
        protected override float OpenStartScale => openStartScale;

        protected override void OnEnable()
        {
            MiningLocalization.LanguageChanged -= RefreshLocalizedText;
            MiningLocalization.LanguageChanged += RefreshLocalizedText;
            bottomCloseButton?.onClick.RemoveListener(CloseThroughExistingButton);
            bottomCloseButton?.onClick.AddListener(CloseThroughExistingButton);
            RefreshLocalizedText();

            base.OnEnable();
        }

        protected override void OnDisable()
        {
            MiningLocalization.LanguageChanged -= RefreshLocalizedText;
            bottomCloseButton?.onClick.RemoveListener(CloseThroughExistingButton);
            base.OnDisable();
        }

        private void CloseThroughExistingButton()
        {
            // MiningAudioSettingsPanel already saves volume settings and closes via this Button.
            existingCloseButton?.onClick.Invoke();
        }

        internal void SetGameplayPause(bool paused)
        {
            gameplayPause = paused;
            if (paused && panelBody && !panelBody.Find("Forest canopy"))
            {
                var sky = new GameObject("Forest canopy", typeof(RectTransform), typeof(UnityEngine.UI.Image))
                    .GetComponent<UnityEngine.UI.Image>();
                sky.rectTransform.SetParent(panelBody,false);
                sky.rectTransform.SetAsFirstSibling();
                sky.rectTransform.sizeDelta = new Vector2(742,62);
                sky.rectTransform.anchoredPosition = new Vector2(0,285);
                sky.raycastTarget = false;
                sky.sprite = Resources.Load<Sprite>("RunArt/Sky");
                sky.color = new Color32(105,132,161,255);
                var gear=panelBody.Find("Design Gear");
                if(gear) gear.gameObject.SetActive(false);
            }
            if (paused && bottomCloseButton && bottomCloseButton.targetGraphic is UnityEngine.UI.Image face)
            {
                face.color=new Color32(108,224,255,255);
                if (!face.transform.Find("Exit gate"))
                {
                    var gate = new GameObject("Exit gate", typeof(RectTransform), typeof(UnityEngine.UI.Image))
                        .GetComponent<UnityEngine.UI.Image>();
                    gate.rectTransform.SetParent(face.transform,false);
                    gate.rectTransform.anchorMin=gate.rectTransform.anchorMax=new Vector2(0,.5f);
                    gate.rectTransform.sizeDelta=Vector2.one*34;
                    gate.rectTransform.anchoredPosition=new Vector2(38,0);
                    gate.sprite=Resources.Load<Sprite>("ShrineIcons/Portal");
                    gate.raycastTarget=false;
                }
            }
            RefreshLocalizedText();
        }

        private void RefreshLocalizedText()
        {
            if (bottomCloseLabel != null)
            {
                bottomCloseLabel.text = gameplayPause
                    ? MiningLocalization.TextKey("MENU_RESUME", "RESUME")
                    : MiningLocalization.Text(
                        "CLOSE & SAVE SETTINGS", "ĐÓNG & LƯU CÀI ĐẶT");
            }
        }

    }
}
