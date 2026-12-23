using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    /// <summary>Owns the startup menu, settings page, and gameplay pause.</summary>
    [DisallowMultipleComponent]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true,"MiningSimulator.Ores","Assembly-CSharp","MiningMainMenu")]
    public sealed class GameMainMenu : MonoBehaviour
    {
        [Tooltip("Use authored Play / Settings / Quit buttons without the legacy themed pages or transitions.")]
        [SerializeField] private bool simpleMenu;
        [SerializeField] private GameObject standaloneProfile;
        [Header("Data and pages")]
        [SerializeField] private MainMenuData data;
        [SerializeField] private GameEconomyData gameData;
        [SerializeField] private MiningAudioManager audioManager;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform card;
        [SerializeField] private GameObject mainView;
        [SerializeField] private GameObject settingsView;
        [SerializeField] private CanvasGroup mainViewGroup;
        [SerializeField] private CanvasGroup settingsViewGroup;

        [Header("Play transition")]
        [SerializeField] private Image transitionBar;
        [SerializeField] private Image transitionFlash;
        [SerializeField] private MiningCinematicTransition cinematicTransition;
        [SerializeField] private JuicyPlaySelection playSelection;

        [Header("Exit confirmation")]
        [SerializeField] private GameObject exitConfirmation;
        [SerializeField] private CanvasGroup exitConfirmationGroup;
        [SerializeField] private RectTransform exitConfirmationDialog;
        [SerializeField] private Button confirmExitButton;
        [SerializeField] private Button cancelExitButton;

        [Header("Main buttons")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button shopButton;
        [SerializeField] private Button questButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button exitButton;
        [SerializeField] private GemShopPanel shopPanel;
        [SerializeField] private MiningAudioSettingsPanel sharedSettingsPanel;

        [Header("Settings controls")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button languageButton;
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private Slider sfxSlider;

        [Header("Localized labels")]
        [SerializeField] private TextMeshProUGUI titleLabel;
        [SerializeField] private TextMeshProUGUI subtitleLabel;
        [SerializeField] private TextMeshProUGUI gemAmountLabel;
        [SerializeField] private TextMeshProUGUI playLabel;
        [SerializeField] private TextMeshProUGUI shopLabel;
        [SerializeField] private TextMeshProUGUI settingsLabel;
        [SerializeField] private TextMeshProUGUI exitLabel;
        [SerializeField] private TextMeshProUGUI settingsTitleLabel;
        [SerializeField] private TextMeshProUGUI masterLabel;
        [SerializeField] private TextMeshProUGUI musicLabel;
        [SerializeField] private TextMeshProUGUI sfxLabel;
        [SerializeField] private TextMeshProUGUI masterValueLabel;
        [SerializeField] private TextMeshProUGUI musicValueLabel;
        [SerializeField] private TextMeshProUGUI sfxValueLabel;
        [SerializeField] private TextMeshProUGUI languageLabel;
        [SerializeField] private TextMeshProUGUI backLabel;
        [SerializeField] private TextMeshProUGUI exitConfirmationTitleLabel;
        [SerializeField] private TextMeshProUGUI exitConfirmationMessageLabel;
        [SerializeField] private TextMeshProUGUI confirmExitLabel;
        [SerializeField] private TextMeshProUGUI cancelExitLabel;

        private Sequence transition;
        private Sequence pageTransition;
        private float timeScaleBeforeMenu = 1f;
        private bool ownsGameplayPause;
        private bool closing;
        private bool quitting;
        private Vector2 cardHomePosition;
        private readonly MiningAnimatedCurrencyValue gemCounter = new();
        private UiPanelCoordinator panelCoordinator;
        private MiningQuestPanel questPanel;
        private bool openedFromGameplay;
        private int openedFrame = -1;
        private MainMenuSkinUIController skinMenu;
        private GameData.Player.Script.PlayerRespawn respawn;

        public bool IsOpen => isActiveAndEnabled && gameObject.activeInHierarchy;
        internal bool HasSharedSettings => sharedSettingsPanel != null;
        internal MiningAudioSettingsPanel SharedSettings => sharedSettingsPanel;

        private void Awake()
        {
            panelCoordinator = FindAnyObjectByType<UiPanelCoordinator>(FindObjectsInactive.Include);
            if (!ResolveReferences())
            {
                Debug.LogError("Main Menu is missing authored references. Run " +
                    "Mining Simulator > Setup > Create Or Update Main Menu.", this);
                enabled = false;
                return;
            }

            if (simpleMenu && TryGetComponent(out MainMenuSkinUIController presentation) &&
                presentation.Initialize(this)) skinMenu = presentation;
            if (simpleMenu && !skinMenu)
            {
                enabled = false;
                return;
            }

            if (!data.ShowOnStart || WorldProgressReset.IsResetting && WorldProgressReset.ContinueAfterReload)
            {
                gameObject.SetActive(false);
                return;
            }

            if (card) cardHomePosition = card.anchoredPosition;
            PauseGameplay();
            if (simpleMenu) SetRespawnMenuOpen();

            if (simpleMenu)
            {
                ShowImmediately();
                return;
            }
            mainView.SetActive(true);
            settingsView.SetActive(false);
            exitConfirmation.SetActive(false);
            ResetPlayTransition();
            ShowImmediately();
        }

        private void OnEnable()
        {
            AddListeners();
            MiningLocalization.LanguageChanged -= RefreshLocalization;
            MiningLocalization.LanguageChanged += RefreshLocalization;
            if (wallet != null)
            {
                wallet.GemsChanged -= HandleGemsChanged;
                wallet.GemsChanged += HandleGemsChanged;
                gemCounter.Initialize(wallet.CurrentGems);
            }
            RefreshLocalization();
        }

        private void Start()
        {
            if (!isActiveAndEnabled || data == null || !data.ShowOnStart)
            {
                return;
            }

            RefreshAudioControls();
            if(!simpleMenu)PlayEntrance();
            SelectButton(playButton);
        }

        private void Update()
        {
            if (gemCounter.Tick(Time.unscaledDeltaTime))
            {
                RefreshGemAmount();
            }
        }

        private void LateUpdate()
        {
            bool modalOpen = panelCoordinator != null && panelCoordinator.HasOpenModal;
            canvasGroup.interactable = !closing && !modalOpen;
            canvasGroup.blocksRaycasts = !closing && !modalOpen;
            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true || openedFrame == Time.frameCount)
                return;
            if (panelCoordinator != null && panelCoordinator.IsOpenPanel(shopPanel?.PanelRoot))
                shopPanel.Close();
            else if (panelCoordinator != null && panelCoordinator.IsOpenPanel(questPanel?.PanelRoot))
                questPanel.Close();
            else if (skinMenu && skinMenu.HandleEscape())
                return;
            else if (openedFromGameplay && simpleMenu && !modalOpen && !closing)
                PlaySelectedGame();
        }

        private void OnDisable()
        {
            RemoveListeners();
            MiningLocalization.LanguageChanged -= RefreshLocalization;
            if (wallet != null)
            {
                wallet.GemsChanged -= HandleGemsChanged;
            }
            audioManager?.SaveVolumeSettings();
            StopTransitions();
            ReleaseGameplayPause();
        }

        private void OnApplicationQuit() => quitting = true;

        public void Play()
        {
            if (closing || data == null || (panelCoordinator != null && panelCoordinator.HasOpenModal))
            {
                return;
            }

            if (simpleMenu)
            {
                if (!skinMenu.IsPresentationReady || MenuSceneHandoff.InTransition) return;
                if (standaloneProfile)
                {
                    if (!GameSave.Store.Writable) { ShowMenuMessage(GameSave.Store.LastError); return; }
                    if (MenuSceneHandoff.Cold(standaloneProfile, RecoverColdHandoff))
                    {
                        closing = true;
                        canvasGroup.interactable = false;
                    }
                    else ShowWorldWaiting();
                    return;
                }
                PlaySelectedGame();
                return;
            }
            ResolvePlaySelection();
            if (playSelection != null && playSelection.HandlePlayRequest())
            {
                return;
            }

            PlaySelectedGame();
        }

        /// <summary>Starts gameplay after the player chooses Load Game or New Game.</summary>
        internal bool CanStartOrResume()
        {
            if (!GameSave.WorldRestoreFailed) return true;
            var notifier = FindAnyObjectByType<MiningUnlockNotifier>();
            if (notifier) notifier.ShowToast(GameSave.WorldRestoreError);
            else Debug.LogWarning(GameSave.WorldRestoreError, this);
            return false;
        }

        internal void PlaySelectedGame()
        {
            if (closing || data == null || !CanStartOrResume())
            {
                return;
            }

            if (simpleMenu)
            {
                if (MenuSceneHandoff.InTransition) return;
                closing = true;
                if (openedFromGameplay || skinMenu && skinMenu.UsesForest)
                {
                    if (openedFromGameplay) MenuSceneHandoff.Warm(FinishPlay);
                    else MenuSceneHandoff.Warm(null, FinishWhenReady, CancelWaitingForWorld);
                    return;
                }
                if (!skinMenu || !skinMenu.TryPlayStartupTransition(data, FinishPlay)) FinishPlay();
                return;
            }
            closing = true;
            SetMainButtonsInteractable(false);
            StopTransition(ref transition);
            if (cinematicTransition != null && cinematicTransition.TryPlay(this))
            {
                return;
            }
            transitionBar.gameObject.SetActive(true);
            transitionFlash.gameObject.SetActive(true);
            SetGraphicAlpha(transitionBar, 0f);
            SetGraphicAlpha(transitionFlash, 0f);
            Vector2 slideDestination = cardHomePosition +
                                       Vector2.left * data.PlaySlideDistance;
            transition = Sequence.Create(useUnscaledTime: true)
                .Group(Tween.Custom(card, card.anchoredPosition, slideDestination,
                    data.PlaySlideDuration,
                    static (rect, position) => rect.anchoredPosition = position, Ease.InCubic))
                .Group(Tween.Custom(transitionBar, 0f, 1f,
                    Mathf.Min(0.18f, data.PlaySlideDuration),
                    static (image, alpha) => SetGraphicAlpha(image, alpha), Ease.OutCubic))
                .Chain(Tween.Custom(transitionFlash, 0f, 1f,
                    data.TransitionFlashDuration,
                    static (image, alpha) => SetGraphicAlpha(image, alpha), Ease.Linear))
                .OnComplete(this, static menu => menu.FinishPlay());
        }

        // The fade already covers this load. Keep startup preparation, without loading
        // a second additive copy of the forest, cameras and shop to discard immediately.
        internal bool TryFinishColdHandoff()
        {
            if (!skinMenu || !skinMenu.StartupPrepared || RunCheckpoint.IsRestoring) return false;
            FinishPlay();
            return !IsOpen;
        }

        internal void RestoreMenuPresentation()
        {
            if (skinMenu) skinMenu.RestorePresentation();
        }

        private bool FinishWhenReady()
        {
            if (!IsOpen) return true;
            if (GameSave.WorldRestoreFailed) { closing = false; return true; }
            if (!skinMenu || !skinMenu.IsPresentationReady || !skinMenu.StartupPrepared || RunCheckpoint.IsRestoring) return false;
            FinishPlay();
            return true;
        }

        internal void ShowWorldWaiting() => ShowMenuMessage(MiningLocalization.Text(
            "The world is still loading. You can try Play again.", "Ban do van dang tai. Ban co the bam Play lai."));

        private void RecoverColdHandoff(string error)
        {
            if (CoopRoom.Playing) CoopRoom.Current.Close();
            PauseGameplay();
            ShowImmediately();
            if (string.IsNullOrWhiteSpace(error)) ShowWorldWaiting();
            else ShowMenuMessage(error);
        }

        private void CancelWaitingForWorld() { closing = false; ShowWorldWaiting(); }

        private void ShowMenuMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) message = GameSave.WorldRestoreError;
            var notifier = FindAnyObjectByType<MiningUnlockNotifier>();
            if (notifier) notifier.ShowToast(message);
            else Debug.LogWarning(message, this);
        }

        public void OpenFromGameplay()
        {
            if (!enabled || gameObject.activeSelf || MenuSceneHandoff.InTransition || SkullVictoryPresentation.IsActive) return;
            if (simpleMenu && !GameSave.WorldRestoreFailed &&
                gameObject.scene.path == MenuSceneHandoff.GameplayScenePath)
            {
                float previousScale = Time.timeScale;
                if (MenuSceneHandoff.ReturnToMenu(error =>
                {
                    Time.timeScale = previousScale;
                    ShowMenuMessage(error ?? MiningLocalization.TextKey("MENU_CHECKPOINT_FAILED",
                        "The run could not be saved. You are still in the game."));
                }))
                    Time.timeScale = 0f;
                else ShowWorldWaiting();
                return;
            }
            if (simpleMenu) MenuSceneHandoff.Warm(OpenFromGameplayCovered, () => skinMenu && skinMenu.IsPresentationReady);
            else OpenFromGameplayCovered();
        }

        private void OpenFromGameplayCovered()
        {

            SetRespawnMenuOpen();
            openedFromGameplay = true;
            openedFrame = Time.frameCount;
            gameObject.SetActive(true);
            ResolvePlaySelection();
            if (!GameSave.WorldRestoreFailed) playSelection?.MarkGameStarted();
            PauseGameplay();
            GameSaveHost.RequestCheckpoint();
            if (simpleMenu)
            {
                ShowImmediately();
                skinMenu.SetResumeLabel();
                return;
            }
            mainView.SetActive(true);
            settingsView.SetActive(false);
            exitConfirmation.SetActive(false);
            ResetPlayTransition();
            ShowImmediately();
            RefreshAudioControls();
            if(!simpleMenu)PlayEntrance();
            SelectButton(playButton);
        }

        public void OpenSettings()
        {
            if (closing || (panelCoordinator != null && panelCoordinator.HasOpenModal))
            {
                return;
            }
            if (sharedSettingsPanel != null)
            {
                skinMenu?.PrepareSettingsPage();
                sharedSettingsPanel.OpenPanel();
                return;
            }
            RefreshAudioControls();
            SwitchPage(mainView, settingsView, settingsViewGroup);
            SelectButton(backButton);
        }

        public void OpenShop() => OpenShopFor(shopButton);

        internal void OpenShopFor(Button source)
        {
            if (IsOpen && !closing && (panelCoordinator == null || !panelCoordinator.HasOpenModal))
                shopPanel?.Open(source, !openedFromGameplay, skinMenu);
        }

        public void OpenQuest() => OpenQuestFor(questButton);

        internal void OpenQuestFor(Button source)
        {
            if (IsOpen && !closing && (panelCoordinator == null || !panelCoordinator.HasOpenModal))
            {
                if (skinMenu && skinMenu.OpenQuestPage()) return;
                questPanel?.OpenFromMenu(source);
            }
        }

        public void CloseSettings()
        {
            if (sharedSettingsPanel)
            {
                sharedSettingsPanel.CloseFromMenu();
                return;
            }
            audioManager?.SaveVolumeSettings();
            SwitchPage(settingsView, mainView, mainViewGroup);
            SelectButton(settingsButton);
        }

        public void ExitGame()
        {
            if (closing || (panelCoordinator != null && panelCoordinator.HasOpenModal))
            {
                return;
            }

            if(simpleMenu){ConfirmExit();return;}
            mainViewGroup.interactable = false;
            exitConfirmation.SetActive(true);
            exitConfirmationGroup.alpha = 0f;
            exitConfirmationGroup.interactable = true;
            exitConfirmationGroup.blocksRaycasts = true;
            exitConfirmationDialog.localScale = Vector3.one * 0.78f;
            StopTransition(ref pageTransition);
            pageTransition = Sequence.Create(useUnscaledTime: true)
                .Group(Tween.Custom(exitConfirmationGroup, 0f, 1f, data.ExitDuration,
                    static (group, alpha) => group.alpha = alpha, Ease.OutCubic))
                .Group(Tween.Scale(exitConfirmationDialog, Vector3.one,
                    data.ExitDuration, Ease.OutBack));
            SelectButton(cancelExitButton);
        }

        public void CancelExit()
        {
            StopTransition(ref pageTransition);
            exitConfirmationGroup.interactable = false;
            exitConfirmationGroup.blocksRaycasts = false;
            pageTransition = Sequence.Create(useUnscaledTime: true)
                .Group(Tween.Custom(exitConfirmationGroup, exitConfirmationGroup.alpha, 0f,
                    data.ExitDuration,
                    static (group, alpha) => group.alpha = alpha, Ease.InCubic))
                .Group(Tween.Scale(exitConfirmationDialog, Vector3.one * 0.85f,
                    data.ExitDuration, Ease.InBack))
                .OnComplete(this, static menu => menu.FinishCancelExit());
        }

        public void ConfirmExit()
        {
            quitting = true;
            audioManager?.SaveVolumeSettings();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ToggleLanguage()
        {
            MiningLocalization.ToggleLanguage();
        }

        private void SetMasterVolume(float value)
        {
            audioManager?.SetMasterVolume(value);
            SetPercent(masterValueLabel, value);
        }

        private void SetMusicVolume(float value)
        {
            audioManager?.SetMusicVolume(value);
            SetPercent(musicValueLabel, value);
        }

        private void SetSfxVolume(float value)
        {
            audioManager?.SetSfxVolume(value);
            SetPercent(sfxValueLabel, value);
        }

        private void FinishPlay()
        {
            if (!CanStartOrResume())
            {
                closing = false;
                if (!simpleMenu) ResetPlayTransition();
                SetMainButtonsInteractable(true);
                return;
            }
            ResolvePlaySelection();
            playSelection?.MarkGameStarted();
            ReleaseGameplayPause();
            // Play explicitly starts the run even if a restored checkpoint was captured while paused.
            if (simpleMenu && !RuneStation.PlayerUsesRuneTime &&
                (!panelCoordinator || !panelCoordinator.HoldsGameplayClock) && Time.timeScale <= 0f)
                Time.timeScale = 1f;
            gameObject.SetActive(false);
            respawn?.SetMenuOpen(false);
        }

        private void SetRespawnMenuOpen()
        {
            respawn ??= FindAnyObjectByType<GameData.Player.Script.PlayerRespawn>();
            respawn?.SetMenuOpen(true);
        }

        /// <summary>Completion hook owned by the presentation-only cinematic component.</summary>
        internal void CompleteCinematicPlay()
        {
            FinishPlay();
        }

        private void FinishCancelExit()
        {
            exitConfirmation.SetActive(false);
            mainViewGroup.interactable = true;
            mainViewGroup.blocksRaycasts = true;
            SelectButton(exitButton);
        }

        private void PlayEntrance()
        {
            StopTransition(ref transition);
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            card.localScale = Vector3.one * data.EntranceStartScale;
            transition = Sequence.Create(useUnscaledTime: true)
                .Group(Tween.Custom(this, 0f, 1f, data.EntranceDuration,
                    static (menu, alpha) => menu.canvasGroup.alpha = alpha, Ease.OutCubic))
                .Group(Tween.Scale(card, Vector3.one, data.EntranceDuration, Ease.OutBack));
        }

        private void SwitchPage(GameObject from, GameObject to, CanvasGroup toGroup)
        {
            StopTransition(ref pageTransition);
            from.SetActive(false);
            to.SetActive(true);
            toGroup.alpha = 0f;
            toGroup.interactable = true;
            toGroup.blocksRaycasts = true;

            RectTransform pageRect = to.GetComponent<RectTransform>();
            Vector2 restingPosition = pageRect.anchoredPosition;
            Vector2 startPosition = restingPosition + new Vector2(55f, 0f);
            pageRect.anchoredPosition = startPosition;
            pageTransition = Sequence.Create(useUnscaledTime: true)
                .Group(Tween.Custom(toGroup, 0f, 1f, data.ExitDuration,
                    static (group, alpha) => group.alpha = alpha, Ease.OutCubic))
                .Group(Tween.Custom(pageRect, startPosition, restingPosition,
                    data.ExitDuration, static (rect, position) => rect.anchoredPosition = position,
                    Ease.OutCubic));
        }

        private void ShowImmediately()
        {
            panelCoordinator?.SetMainMenuOpen(true);
            closing = false;
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            if(!simpleMenu){card.localScale = Vector3.one;card.anchoredPosition = cardHomePosition;}
            SetMainButtonsInteractable(true);
        }

        private void RefreshAudioControls()
        {
            if (audioManager == null)
            {
                return;
            }
            SetSlider(masterSlider, audioManager.MasterVolume, masterValueLabel);
            SetSlider(musicSlider, audioManager.MusicVolume, musicValueLabel);
            SetSlider(sfxSlider, audioManager.SfxVolume, sfxValueLabel);
        }

        private void RefreshLocalization()
        {
            SetText(shopButton != null ? shopButton.GetComponentInChildren<TextMeshProUGUI>(true) : null,
                "MENU_SHOP_LABEL", data != null ? data.EnglishShopLabel : "Shop");
            if (questButton != null && questButton.GetComponentInChildren<TextMeshProUGUI>(true) is { } questLabel)
                questLabel.text = MiningLocalization.Text("QUESTS", "NHIỆM VỤ");
            if (simpleMenu && openedFromGameplay && playButton != null &&
                playButton.GetComponentInChildren<TextMeshProUGUI>(true) is { } simplePlayLabel)
                simplePlayLabel.text = MiningLocalization.Text("Resume", "Tiếp tục");
            if(simpleMenu)return; // Keep the designer-authored button labels editable.
            if (data == null)
            {
                return;
            }
            SetText(titleLabel, "MENU_TITLE", data.EnglishTitle);
            SetText(subtitleLabel, "MENU_SUBTITLE", data.EnglishSubtitle);
            RefreshGemAmount();
            SetText(playLabel, "MENU_PLAY_LABEL", data.EnglishPlayLabel);
            SetText(shopLabel, "MENU_SHOP_LABEL", data.EnglishShopLabel);
            SetText(settingsLabel, "MENU_SETTINGS_LABEL", data.EnglishSettingsLabel);
            SetText(exitLabel, "MENU_EXIT_LABEL", data.EnglishExitLabel);
            SetText(settingsTitleLabel, "MENU_SETTINGS_LABEL", data.EnglishSettingsLabel);
            SetText(masterLabel, "MENU_MASTER_VOLUME", "MASTER VOLUME");
            SetText(musicLabel, "MENU_MUSIC", "MUSIC");
            SetText(sfxLabel, "MENU_SFX", "SOUND EFFECTS");
            SetText(languageLabel, "MENU_LANGUAGE_LABEL", data.EnglishLanguageLabel);
            SetText(backLabel, "MENU_BACK_LABEL", data.EnglishBackLabel);
            SetText(exitConfirmationTitleLabel, "MENU_EXIT_CONFIRMATION_TITLE",
                data.EnglishExitConfirmationTitle);
            SetText(exitConfirmationMessageLabel, "MENU_EXIT_CONFIRMATION_MESSAGE",
                data.EnglishExitConfirmationMessage);
            SetText(confirmExitLabel, "MENU_CONFIRM_LABEL", data.EnglishConfirmLabel);
            SetText(cancelExitLabel, "MENU_CANCEL_LABEL", data.EnglishCancelLabel);
        }

        private void AddListeners()
        {
            RemoveListeners();
            playButton?.onClick.AddListener(Play);
            shopButton?.onClick.AddListener(OpenShop);
            questButton?.onClick.AddListener(OpenQuest);
            settingsButton?.onClick.AddListener(OpenSettings);
            exitButton?.onClick.AddListener(ExitGame);
            confirmExitButton?.onClick.AddListener(ConfirmExit);
            cancelExitButton?.onClick.AddListener(CancelExit);
            backButton?.onClick.AddListener(CloseSettings);
            languageButton?.onClick.AddListener(ToggleLanguage);
            masterSlider?.onValueChanged.AddListener(SetMasterVolume);
            musicSlider?.onValueChanged.AddListener(SetMusicVolume);
            sfxSlider?.onValueChanged.AddListener(SetSfxVolume);
        }

        private void RemoveListeners()
        {
            playButton?.onClick.RemoveListener(Play);
            shopButton?.onClick.RemoveListener(OpenShop);
            questButton?.onClick.RemoveListener(OpenQuest);
            settingsButton?.onClick.RemoveListener(OpenSettings);
            exitButton?.onClick.RemoveListener(ExitGame);
            confirmExitButton?.onClick.RemoveListener(ConfirmExit);
            cancelExitButton?.onClick.RemoveListener(CancelExit);
            backButton?.onClick.RemoveListener(CloseSettings);
            languageButton?.onClick.RemoveListener(ToggleLanguage);
            masterSlider?.onValueChanged.RemoveListener(SetMasterVolume);
            musicSlider?.onValueChanged.RemoveListener(SetMusicVolume);
            sfxSlider?.onValueChanged.RemoveListener(SetSfxVolume);
        }

        private bool ResolveReferences()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }
            if (audioManager == null)
            {
                audioManager = FindAnyObjectByType<MiningAudioManager>(
                    FindObjectsInactive.Include);
            }
            if (wallet == null)
            {
                wallet = FindAnyObjectByType<PlayerWallet>(FindObjectsInactive.Include);
            }
            ResolvePlaySelection();
            if (shopPanel == null) shopPanel = FindAnyObjectByType<GemShopPanel>(FindObjectsInactive.Include);
            questPanel = FindAnyObjectByType<MiningQuestPanel>(FindObjectsInactive.Include);
            gameData ??= wallet != null ? wallet.GameData : null;
            if (simpleMenu) return data && canvasGroup && sharedSettingsPanel;
            return data != null && canvasGroup != null && card != null &&
                   mainView != null && settingsView != null && mainViewGroup != null &&
                   settingsViewGroup != null && playButton != null && settingsButton != null &&
                   exitButton != null && backButton != null && languageButton != null &&
                   transitionBar != null && transitionFlash != null &&
                   exitConfirmation != null && exitConfirmationGroup != null &&
                   exitConfirmationDialog != null && confirmExitButton != null &&
                   cancelExitButton != null;
        }

        private void ResolvePlaySelection()
        {
            if (playSelection == null)
            {
                playSelection = GetComponent<JuicyPlaySelection>() ??
                                GetComponentInChildren<JuicyPlaySelection>(true);
            }
        }

        private void HandleGemsChanged(float amount)
        {
            gemCounter.SetTarget(amount, gameData);
            RefreshGemAmount();
        }

        private void RefreshGemAmount()
        {
            if (gemAmountLabel == null || data == null)
            {
                return;
            }

            string format = MiningLocalization.TextKey("MENU_GEM_AMOUNT_FORMAT",
                data.EnglishGemAmountFormat);
            gemAmountLabel.text = string.Format(format,
                MiningMoneyFormatter.Format(gemCounter.Value));
        }

        private void PauseGameplay()
        {
            if(panelCoordinator){panelCoordinator.SetMainMenuOpen(true);return;}
            if (data == null || !data.PauseGameplay || ownsGameplayPause)
            {
                return;
            }
            timeScaleBeforeMenu = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            ownsGameplayPause = true;
        }

        private void ResetPlayTransition()
        {
            cinematicTransition?.ResetImmediate();
            card.anchoredPosition = cardHomePosition;
            card.localScale = Vector3.one;
            // Safe fallback when the cinematic component has not been wired yet. A dark cover
            // avoids the old cyan/white frame while the menu hands control to gameplay.
            transitionBar.color = new Color(0.55f, 0.20f, 0.045f, 1f);
            transitionFlash.color = new Color(0.025f, 0.012f, 0.01f, 1f);
            SetGraphicAlpha(transitionBar, 0f);
            SetGraphicAlpha(transitionFlash, 0f);
            transitionBar.gameObject.SetActive(false);
            transitionFlash.gameObject.SetActive(false);
        }

        private void SetMainButtonsInteractable(bool value)
        {
            if (playButton) playButton.interactable = value;
            if (shopButton != null)
            {
                shopButton.interactable = value;
            }
            if (questButton != null) questButton.interactable = value;
            if (settingsButton) settingsButton.interactable = value;
            if (exitButton) exitButton.interactable = value;
        }

        private void StopTransitions()
        {
            StopTransition(ref transition);
            StopTransition(ref pageTransition);
        }

        private static void StopTransition(ref Sequence sequence)
        {
            if (sequence.isAlive)
            {
                sequence.Stop();
            }
        }

        private void ReleaseGameplayPause()
        {
            if (quitting || standaloneProfile && !standaloneProfile.activeSelf) return;
            if(panelCoordinator){if(panelCoordinator.isActiveAndEnabled)panelCoordinator.SetMainMenuOpen(false);return;}
            if (!ownsGameplayPause)
            {
                return;
            }
            Time.timeScale = timeScaleBeforeMenu;
            ownsGameplayPause = false;
        }

        private static void SetText(TextMeshProUGUI label, string key, string english)
        {
            if (label != null)
            {
                label.text = MiningLocalization.TextKey(key, english);
            }
        }

        private static void SetSlider(Slider slider, float value, TextMeshProUGUI valueLabel)
        {
            slider?.SetValueWithoutNotify(value);
            SetPercent(valueLabel, value);
        }

        private static void SetPercent(TextMeshProUGUI label, float value)
        {
            if (label != null)
            {
                label.text = $"{Mathf.RoundToInt(value * 100f)}%";
            }
        }

        private static void SetGraphicAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null)
            {
                return;
            }
            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }

        private static void SelectButton(Button button)
        {
            if (button != null)
            {
                EventSystem.current?.SetSelectedGameObject(button.gameObject);
            }
        }
    }
}
