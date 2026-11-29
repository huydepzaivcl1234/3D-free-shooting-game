using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Designer-owned presentation and timing values for the startup main menu.</summary>
    [CreateAssetMenu(fileName = "MainMenuData",
        menuName = "Survivor/Game Data/Main Menu")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true,"MiningSimulator.Ores","Assembly-CSharp","MiningMainMenuData")]
    public sealed class MainMenuData : ScriptableObject
    {
        [Header("Startup")]
        [SerializeField] private bool showOnStart = true;
        [SerializeField] private bool pauseGameplay = true;

        [Header("Text")]
        [SerializeField] private string englishTitle = "MINING SIMULATOR";
        [SerializeField] private string vietnameseTitle = "MÔ PHỎNG ĐÀO MỎ";
        [SerializeField] private string englishSubtitle = "Mine ores • Hire miners • Upgrade";
        [SerializeField] private string vietnameseSubtitle = "Đào quặng • Thuê thợ mỏ • Nâng cấp";
        [SerializeField] private string englishGemAmountFormat = "GEMS: {0}";
        [SerializeField] private string vietnameseGemAmountFormat = "NGỌC: {0}";
        [SerializeField] private string englishPlayLabel = "PLAY";
        [SerializeField] private string vietnamesePlayLabel = "CHƠI";
        [SerializeField] private string englishShopLabel = "SHOP";
        [SerializeField] private string vietnameseShopLabel = "CỬA HÀNG";
        [SerializeField] private string englishSettingsLabel = "SETTINGS";
        [SerializeField] private string vietnameseSettingsLabel = "CÀI ĐẶT";
        [SerializeField] private string englishExitLabel = "EXIT";
        [SerializeField] private string vietnameseExitLabel = "THOÁT";
        [SerializeField] private string englishBackLabel = "BACK";
        [SerializeField] private string vietnameseBackLabel = "QUAY LẠI";
        [SerializeField] private string englishLanguageLabel = "LANGUAGE: ENGLISH";
        [SerializeField] private string vietnameseLanguageLabel = "NGÔN NGỮ: TIẾNG VIỆT";
        [SerializeField] private string englishReturnToMenuLabel = "MAIN MENU";
        [SerializeField] private string vietnameseReturnToMenuLabel = "MENU CHÍNH";
        [SerializeField] private string englishExitConfirmationTitle = "EXIT GAME?";
        [SerializeField] private string vietnameseExitConfirmationTitle = "THOÁT GAME?";
        [SerializeField] private string englishExitConfirmationMessage =
            "Are you sure you want to exit?";
        [SerializeField] private string vietnameseExitConfirmationMessage =
            "Bạn có chắc muốn thoát không?";
        [SerializeField] private string englishConfirmLabel = "YES, EXIT";
        [SerializeField] private string vietnameseConfirmLabel = "CÓ, THOÁT";
        [SerializeField] private string englishCancelLabel = "CANCEL";
        [SerializeField] private string vietnameseCancelLabel = "HỦY";
        [Header("Play Transition")]
        [Min(100f), SerializeField] private float playSlideDistance = 1400f;
        [Range(0.01f, 0.5f), SerializeField] private float playCollapseScaleX = 0.06f;
        [Min(0.05f), SerializeField] private float playSlideDuration = 0.55f;
        [Min(1f), SerializeField] private float transitionBarWidth = 42f;
        [SerializeField] private Color transitionBarColor = new(0.05f, 0.78f, 0.92f, 1f);
        [SerializeField] private Color transitionFlashColor = new(0.45f, 0.95f, 1f, 1f);
        [Min(0.01f), SerializeField] private float transitionFlashDuration = 0.10f;

        [Header("Survivor Startup Cinematic")]
        [Min(.2f), SerializeField] private float startupZoomIn = 1.15f;
        [Min(.2f), SerializeField] private float startupZoomOut = 1f;
        [Min(0f), SerializeField] private float startupBackstepDistance = .75f;

        public float StartupZoomIn => Mathf.Max(.2f, startupZoomIn);
        public float StartupZoomOut => Mathf.Max(.2f, startupZoomOut);
        public float StartupBackstepDistance => Mathf.Max(0f, startupBackstepDistance);

        [Header("PrimeTween Animation")]
        [Range(0.1f, 1f), SerializeField] private float entranceStartScale = 0.72f;
        [Min(0.01f), SerializeField] private float entranceDuration = 0.42f;
        [Range(0.1f, 1f), SerializeField] private float exitScale = 0.88f;
        [Min(0.01f), SerializeField] private float exitDuration = 0.24f;

        public bool ShowOnStart => showOnStart;
        public bool PauseGameplay => pauseGameplay;
        public string EnglishTitle => englishTitle;
        public string VietnameseTitle => vietnameseTitle;
        public string EnglishSubtitle => englishSubtitle;
        public string VietnameseSubtitle => vietnameseSubtitle;
        public string EnglishGemAmountFormat => string.IsNullOrWhiteSpace(englishGemAmountFormat)
            ? "GEMS: {0}"
            : englishGemAmountFormat;
        public string VietnameseGemAmountFormat => string.IsNullOrWhiteSpace(vietnameseGemAmountFormat)
            ? "NGỌC: {0}"
            : vietnameseGemAmountFormat;
        public string EnglishPlayLabel => englishPlayLabel;
        public string VietnamesePlayLabel => vietnamesePlayLabel;
        public string EnglishShopLabel => string.IsNullOrWhiteSpace(englishShopLabel)
            ? "SHOP"
            : englishShopLabel;
        public string VietnameseShopLabel => string.IsNullOrWhiteSpace(vietnameseShopLabel)
            ? "CỬA HÀNG"
            : vietnameseShopLabel;
        public string EnglishSettingsLabel => englishSettingsLabel;
        public string VietnameseSettingsLabel => vietnameseSettingsLabel;
        public string EnglishExitLabel => englishExitLabel;
        public string VietnameseExitLabel => vietnameseExitLabel;
        public string EnglishBackLabel => englishBackLabel;
        public string VietnameseBackLabel => vietnameseBackLabel;
        public string EnglishLanguageLabel => englishLanguageLabel;
        public string VietnameseLanguageLabel => vietnameseLanguageLabel;
        public string EnglishReturnToMenuLabel => englishReturnToMenuLabel;
        public string VietnameseReturnToMenuLabel => vietnameseReturnToMenuLabel;
        public string EnglishExitConfirmationTitle => englishExitConfirmationTitle;
        public string VietnameseExitConfirmationTitle => vietnameseExitConfirmationTitle;
        public string EnglishExitConfirmationMessage => englishExitConfirmationMessage;
        public string VietnameseExitConfirmationMessage => vietnameseExitConfirmationMessage;
        public string EnglishConfirmLabel => englishConfirmLabel;
        public string VietnameseConfirmLabel => vietnameseConfirmLabel;
        public string EnglishCancelLabel => englishCancelLabel;
        public string VietnameseCancelLabel => vietnameseCancelLabel;
        public float PlaySlideDistance => Mathf.Max(100f, playSlideDistance);
        public float PlayCollapseScaleX => Mathf.Clamp(playCollapseScaleX, 0.01f, 0.5f);
        public float PlaySlideDuration => Mathf.Max(0.05f, playSlideDuration);
        public float TransitionBarWidth => Mathf.Max(1f, transitionBarWidth);
        public Color TransitionBarColor => transitionBarColor.a > 0f
            ? transitionBarColor
            : new Color(0.05f, 0.78f, 0.92f, 1f);
        public Color TransitionFlashColor => transitionFlashColor.a > 0f
            ? transitionFlashColor
            : new Color(0.45f, 0.95f, 1f, 1f);
        public float TransitionFlashDuration => Mathf.Max(0.01f, transitionFlashDuration);
        public float EntranceStartScale => entranceStartScale;
        public float EntranceDuration => entranceDuration;
        public float ExitScale => exitScale;
        public float ExitDuration => exitDuration;

        private void OnValidate()
        {
            playSlideDistance = Mathf.Max(100f, playSlideDistance);
            playCollapseScaleX = Mathf.Clamp(playCollapseScaleX, 0.01f, 0.5f);
            playSlideDuration = Mathf.Max(0.05f, playSlideDuration);
            transitionBarWidth = Mathf.Max(1f, transitionBarWidth);
            transitionFlashDuration = Mathf.Max(0.01f, transitionFlashDuration);
            entranceStartScale = Mathf.Clamp(entranceStartScale, 0.1f, 1f);
            entranceDuration = Mathf.Max(0.01f, entranceDuration);
            exitScale = Mathf.Clamp(exitScale, 0.1f, 1f);
            exitDuration = Mathf.Max(0.01f, exitDuration);
        }

    }
}
