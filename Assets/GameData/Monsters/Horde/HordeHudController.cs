using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [RequireComponent(typeof(Canvas))]
    [DefaultExecutionOrder(100)]
    public sealed class HordeHudController : MonoBehaviour
    {
        private static readonly ProfilerMarker RefreshMarker = new("Horde.Hud.Refresh");
        [SerializeField] private UnityEngine.UI.Image xpFill;
        [SerializeField] private TMP_Text levelText, timerText, stageText, enemyText, goldText, alertText;
        [SerializeField] private CanvasGroup alert;
        [SerializeField, Min(.1f)] private float alertDuration = 4.5f;

        private MonsterSpawnZone director;
        private PlayerStats stats;
        private PlayerWallet wallet;
        private Canvas canvas, source;
        private RectTransform alertRect;
        private readonly System.Collections.Generic.Dictionary<Material,Material> readoutMaterials = new();

        // Keep a single outlined material per font atlas for the unboxed HUD labels.
        private void OutlineReadout(TMP_Text label)
        {
            var sourceMaterial = label.fontSharedMaterial;
            if (!readoutMaterials.TryGetValue(sourceMaterial, out var outlined))
            {
                outlined = StoneSettings.CreateHudOutline(sourceMaterial);
                readoutMaterials.Add(sourceMaterial, outlined);
            }
            label.fontSharedMaterial = outlined;
        }
        private Sprite xpSprite;
        private string levelFormat, stageFormat, enemyFormat, complete;
        private Image clockIcon;
        private Sprite clockNormal, clockOvertime;
        private float barTarget, displayedGold = -1f, alertRemaining;
        private int level = -1, stage = -1, enemies = -1, cap = -1, seconds = -1;
        private bool overtime, completed;

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
            canvas.enabled = false;
            xpSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f));
            xpFill.sprite = xpSprite;
            alertRect = (RectTransform)alert.transform;
            alert.alpha = 0f;
            clockNormal = SurvivorHudIcons.Load("Time");
            clockOvertime = SurvivorHudIcons.Load("Overtime");
            clockIcon = SurvivorHudIcons.Attach(timerText, clockNormal, 32f, -77f);
            SurvivorHudIcons.Attach(goldText, SurvivorHudIcons.Load("Gold"), 26f);
            StoneSettings.StyleCombatBar(xpFill, levelText, timerText, stageText, enemyText, goldText);
            WarmLabel(levelText);
            WarmLabel(timerText);
            WarmLabel(stageText);
            WarmLabel(enemyText);
            WarmLabel(goldText);
            WarmLabel(alertText);
            OutlineReadout(timerText);
            OutlineReadout(levelText);
            OutlineReadout(stageText);
            OutlineReadout(enemyText);
            OutlineReadout(goldText);

            RefreshLanguage();
            MiningLocalization.LanguageChanged += RefreshLanguage;
        }

        internal void Bind(MonsterSpawnZone waveDirector, PlayerStats playerStats, PlayerWallet playerWallet, Canvas gameplayCanvas)
        {
            if (director) director.OnFinalSwarmStarted -= StartAlert;
            if (stats) stats.ExperienceChanged -= SetXP;
            if (wallet) wallet.MoneyChanged -= SetGold;
            director = waveDirector;
            stats = playerStats;
            wallet = playerWallet;
            source = gameplayCanvas;
            director.OnFinalSwarmStarted += StartAlert;
            if (stats)
            {
                stats.ExperienceChanged += SetXP;
                SetXP(stats.Experience, stats.ExperienceRequired, stats.Level);
                xpFill.fillAmount = barTarget;
            }
            if (wallet) wallet.MoneyChanged += SetGold;
            SetGold(wallet ? wallet.CurrentMoney : 0f);
        }

        private void OnDestroy()
        {
            MiningLocalization.LanguageChanged -= RefreshLanguage;
            if (director) director.OnFinalSwarmStarted -= StartAlert;
            if (stats) stats.ExperienceChanged -= SetXP;
            if (wallet) wallet.MoneyChanged -= SetGold;
            foreach (var material in readoutMaterials.Values) Destroy(material);
            if (xpSprite) Destroy(xpSprite);
        }

        private static void WarmLabel(TMP_Text label)
        {
            label.SetText("01234567890123456789012345678901");
            label.ForceMeshUpdate(ignoreActiveState: true);
        }

        private void RefreshLanguage()
        {
            levelFormat = MiningLocalization.TextKey("HORDE_HUD_LEVEL", "LV. {0}");
            stageFormat = MiningLocalization.TextKey("HORDE_HUD_STAGE", "STAGE {0}");
            enemyFormat = MiningLocalization.TextKey("HORDE_HUD_ENEMIES", "ENEMIES {0} / {1}");
            complete = MiningLocalization.TextKey("HORDE_HUD_COMPLETE", "RUN COMPLETE");
            alertText.SetText(MiningLocalization.TextKey("HORDE_HUD_SWARM", "FINAL SWARM!"));
            stage = enemies = level = seconds = -1;
            displayedGold = -1f;
            if (stats) SetXP(stats.Experience, stats.ExperienceRequired, stats.Level);
            SetGold(wallet ? wallet.CurrentMoney : 0f);
        }

        public void SetXP(float current, float required, int currentLevel)
        {
            barTarget = Mathf.Clamp01(current / Mathf.Max(1f, required));
            if (level == currentLevel) return;
            level = currentLevel;
            levelText.SetText(levelFormat, level);
        }

        public void SetGold(float value)
        {
            if (value == displayedGold) return;
            displayedGold = value;
            goldText.SetText(MiningMoneyFormatter.Format(value));
        }

        private void StartAlert() => alertRemaining = alertDuration;

        private void LateUpdate()
        {
            bool show = director && source && source.enabled && !RunCheckpoint.IsRestoring;
            if (canvas.enabled != show) canvas.enabled = show;
            if (!show) return;
            using var marker = RefreshMarker.Auto();

            bool nowOvertime = director.IsOvertime;
            bool nowComplete = director.StageRunComplete;
            int nowSecond = Mathf.Max(0, Mathf.FloorToInt(director.SpawnElapsedSeconds));
            if (seconds != nowSecond || overtime != nowOvertime || completed != nowComplete)
            {
                seconds = nowSecond;
                overtime = nowOvertime;
                completed = nowComplete;
                SurvivorHudIcons.SetClock(clockIcon, clockNormal, clockOvertime, overtime);
                if (clockIcon) clockIcon.enabled = !completed;
                timerText.color = overtime ? new Color32(255, 66, 70, 255) : new Color32(250, 245, 231, 255);
                if (completed) timerText.SetText(complete);
                else timerText.SetText("{0:00}:{1:00}", (float)(seconds / 60), (float)(seconds % 60));
            }
            if (stage != director.CurrentStage)
            {
                stage = director.CurrentStage;
                stageText.SetText(stageFormat, stage);
            }

            int nowEnemies = director.HudEnemyCount, nowCap = director.HudEnemyCap;
            if (enemies != nowEnemies || cap != nowCap)
            {
                enemies = nowEnemies;
                cap = nowCap;
                enemyText.SetText(enemyFormat, (float)enemies, (float)cap);
            }

            float dt = Time.unscaledDeltaTime;
            if (xpFill.fillAmount != barTarget)
                xpFill.fillAmount = Mathf.MoveTowards(xpFill.fillAmount, barTarget, dt * 2.5f);

            if (alertRemaining > 0f)
            {
                if (!overtime || completed) alertRemaining = 0f;
                else alertRemaining = Mathf.Max(0f, alertRemaining - dt);
                float pulse = .5f + .5f * Mathf.Sin((alertDuration - alertRemaining) * 11f);
                alertRect.localScale = Vector3.one * (1f + .045f * pulse);
                alert.alpha = Mathf.Clamp01(alertRemaining * 4f) * (.83f + .17f * pulse);
            }
        }
    }

    internal static class SurvivorHudIcons
    {
        public static Sprite Load(string icon)
        {
            if(icon=="Gold" && UIStyle.Shared is { } style && style.goldCurrency) return style.goldCurrency;
            return Resources.Load<Sprite>("SurvivorHud" + icon);
        }

        public static Image Attach(TMP_Text label, Sprite sprite, float size, float centeredOffset = 0f)
        {
            if (!sprite) return null;
            var image = new GameObject(sprite.name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(label.transform, false);
            bool centered = centeredOffset != 0f;
            rect.anchorMin = rect.anchorMax = new Vector2(centered ? .5f : 0f, .5f);
            rect.sizeDelta = Vector2.one * size;
            rect.anchoredPosition = new Vector2(centered ? centeredOffset : size * .5f, 0f);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            if (!centered)
            {
                label.alignment = TextAlignmentOptions.MidlineLeft;
                Vector4 margin = label.margin;
                margin.x = size + 5f;
                label.margin = margin;
            }
            return image;
        }

        public static void SetClock(Image clock, Sprite normal, Sprite overtime, bool isOvertime)
        {
            Sprite sprite = isOvertime && overtime ? overtime : normal;
            if (clock && clock.sprite != sprite) clock.sprite = sprite;
        }
    }
}
