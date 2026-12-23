using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    /// <summary>Plays the configured shared UI sound when this button is clicked.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class MiningButtonSfx : MonoBehaviour, IPointerEnterHandler
    {
        [SerializeField] private MiningAudioManager audioManager;

        private Button button;
        internal bool UseMainMenuSounds { get; set; }
        internal bool MainMenuOnly { get; set; }
        internal bool HoverOnly { get; set; }

        internal MenuCue ClickCue { get; set; }

        internal static void BindMenu(Button target, MenuCue cue, bool hoverOnly = false)
        {
            if (!target) return;
            if (!target.TryGetComponent(out MiningButtonSfx sound))
                sound = target.gameObject.AddComponent<MiningButtonSfx>();
            sound.UseMainMenuSounds = true;
            sound.ClickCue = cue;
            sound.HoverOnly = hoverOnly;
        }

        private void Awake()
        {
            button = GetComponent<Button>();
            ResolveAudioManager();
        }

        private void OnEnable()
        {
            ResolveAudioManager();
            RefreshBinding();
        }

        /// <summary>Restores the listener after a runtime-authored Button replaces its callbacks.</summary>
        public void RefreshBinding()
        {
            button ??= GetComponent<Button>();
            button.onClick.RemoveListener(Play);
            button.onClick.AddListener(Play);
        }

        private void OnDisable()
        {
            button?.onClick.RemoveListener(Play);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (UseMainMenuSounds && button && button.IsInteractable()) PlayHover();
        }

        internal void PlayHover()
        {
            if (UseMainMenuSounds) audioManager?.PlayMenuCue(MenuCue.Hover0);
            else audioManager?.PlayCardHoverSfx();
        }

        private void Play()
        {
            if (HoverOnly) return;
            if (UseMainMenuSounds) audioManager?.PlayMenuCue(ClickCue);
            else if (!MainMenuOnly) audioManager?.PlayButtonSfx();
        }

        /// <summary>Allows runtime-authored buttons to use the shared SFX source immediately.</summary>
        public void Configure(MiningAudioManager manager)
        {
            audioManager = manager;
            if (isActiveAndEnabled) RefreshBinding();
        }

        private void ResolveAudioManager()
        {
            audioManager ??= FindAnyObjectByType<MiningAudioManager>(FindObjectsInactive.Include);
        }
    }
}
