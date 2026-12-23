using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class MainMenuSkinUIController
    {
        [SerializeField] private CanvasGroup questPage;
        [SerializeField] private RectTransform questRows, questRowTemplate;
        [SerializeField] private ScrollRect questScroll;
        private MiningQuestSystem quests;
        private MiningAudioSettingsPanel menuSettings;
        private MiningQuestPeriod questPeriod;
        private MiningQuestDefinition selectedQuest;
        [SerializeField] private TMP_Text dailyClock, weeklyClock, questTitle, questProgress, questReward, questClaimLabel, questNotice;
        [SerializeField] private UnityEngine.UI.Image questFill;
        [SerializeField] private Button questBack, claimQuest, dailyTab, weeklyTab;
        private readonly List<(MiningQuestDefinition definition, TMP_Text title, TMP_Text progress, UnityEngine.UI.Image edge, UnityEngine.UI.Image icon)> questViews = new();
        private float nextQuestRefresh;
        private float? claimedQuestGold;

        private void BindMenuPages(MiningAudioSettingsPanel settings)
        {
            menuSettings = settings;
            bevel = ((UnityEngine.UI.Image)playButton.targetGraphic).sprite;
            focusOutline = playButton.targetGraphic.transform.Find("Teal outline")?.GetComponent<UnityEngine.UI.Image>()?.sprite;
            if (!questPage) return;
            questBack.onClick.AddListener(() => ExitMenuPage(questButton));
            dailyTab.onClick.AddListener(() => SelectQuestPeriod(MiningQuestPeriod.Daily));
            weeklyTab.onClick.AddListener(() => SelectQuestPeriod(MiningQuestPeriod.Weekly));
            claimQuest.onClick.AddListener(ClaimSelectedQuest);
        }

        private bool fromCollection;
        internal CharacterSkinData ShopSelection => fromCollection ? selected : collection.Equipped;

        internal bool EnterShop()
        {
            if (!standalone || returningPage || startupTransition != null ||
                page is not (Page.MainMenu or Page.SkinSelect)) return false;
            fromCollection = page == Page.SkinSelect;
            selector.gameObject.SetActive(false);
            BeginApproach();
            page = Page.Shop;
            home.gameObject.SetActive(false);
            currencies.gameObject.SetActive(false);
            if (diorama && diorama.Avatar) diorama.Avatar.gameObject.SetActive(false);
            return true;
        }

        internal void LeaveShop()
        {
            if (page != Page.Shop) return;
            currencies.gameObject.SetActive(true);
            if (diorama && diorama.Avatar) diorama.Avatar.gameObject.SetActive(true);
            if (!isActiveAndEnabled) return;
            if (!fromCollection) { FinishMenuPage(shopButton); return; }
            fromCollection = false;
            page = Page.SkinSelect;
            ShowPage(true);
            Choose(selected);
            Focus(actionButton.interactable ? actionButton : backButton);
        }

        internal void PrepareSettingsPage()
        {
            if (page != Page.MainMenu || !menuSettings) return;
            menuSettings.ApplySurvivorTheme(style, bevel);
            menuSettings.PanelClosed += ReturnFromSettings;
            page = Page.Settings;
            home.gameObject.SetActive(false);
        }

        private void ReturnFromSettings()
        {
            menuSettings.PanelClosed -= ReturnFromSettings;
            if (page == Page.Settings && isActiveAndEnabled) ExitMenuPage(settingsButton);
        }

        private void CloseMenuPages()
        {
            LeaveShop();
            if (menuSettings) menuSettings.PanelClosed -= ReturnFromSettings;
            StopQuestListening();
            if (questPage) questPage.gameObject.SetActive(false);
        }

        private void ExitMenuPage(Button focus)
        {
            if (page == Page.Quests) BeginReturn(questPage);
            else FinishMenuPage(focus);
        }

        private void FinishMenuPage(Button focus)
        {
            if (page == Page.Quests)
            {
                StopQuestListening();
                questPage.gameObject.SetActive(false);
            }
            page = Page.MainMenu;
            ShowPage(false);
            Focus(focus);
        }

        internal bool OpenQuestPage()
        {
            if (page != Page.MainMenu) return false;
            quests = FindAnyObjectByType<MiningQuestSystem>();
            if (!quests || !quests.Data || !questPage) return false;
            page = Page.Quests;
            home.gameObject.SetActive(false);
            questPage.gameObject.SetActive(true);
            questPage.alpha = 0f;
            questPage.interactable = questPage.blocksRaycasts = true;
            detailsEntrance.Finish();
            catalogEntrance.Begin(journal, Vector2.down * 80f, .93f, .30f);
            quests.QuestsChanged += RefreshQuestPage;
            MiningLocalization.LanguageChanged += RefreshJournalLanguage;
            SelectQuestPeriod(questPeriod);
            nextQuestRefresh = 0f;
            TickQuestPage();
            Focus(questBack);
            return true;
        }

        private void StopQuestListening()
        {
            if (quests) quests.QuestsChanged -= RefreshQuestPage;
            MiningLocalization.LanguageChanged -= RefreshJournalLanguage;
        }

#if UNITY_EDITOR
        public void AuthorEditableSubpages(GameMainMenu menu)
        {
            bevel = ((UnityEngine.UI.Image)playButton.targetGraphic).sprite;
            focusOutline = playButton.targetGraphic.transform.Find("Teal outline")?.GetComponent<UnityEngine.UI.Image>()?.sprite;
            if (!questPage) BuildQuestPage();
            menu.SharedSettings?.AuthorMenuSettings(style, bevel);
        }

        private void BuildQuestPage()
        {
            questPage = Group(frame, "Quest selection");
            questBack = Action(questPage.transform, "Back", 89, 49, 251, 77, style.card, null, 31);
            var backText = Localize(questBack.GetComponentInChildren<TMP_Text>(), "MENU_BACK", "BACK");
            var icon = backButton.targetGraphic.transform.Find("IconBack")?.GetComponent<UnityEngine.UI.Image>()?.sprite;
            if (icon) Flat(questBack.targetGraphic.transform, "Back icon", 27, 20, 33, 33, Color.white).sprite = icon;
            backText.rectTransform.anchoredPosition = new Vector2(77, 0);
            backText.rectTransform.sizeDelta = new Vector2(160, 77);

            var list = Surface(questPage.transform, "Mission list", 89, 184, 532, 730, style.panel);
            Localize(Label(list, "", 26, 12, 480, 66, 47, style.ink, true), "MENU_QUEST", "QUEST");
            Flat(list, "Divider", 26, 82, 480, 2, style.edge);
            dailyTab = Action(list, "Daily", 26, 106, 229, 57, style.card, null, 29);
            weeklyTab = Action(list, "Weekly", 277, 106, 229, 57, style.card, null, 29);
            Localize(dailyTab.GetComponentInChildren<TMP_Text>(), "DAILY", "DAILY");
            Localize(weeklyTab.GetComponentInChildren<TMP_Text>(), "WEEKLY", "WEEKLY");
            dailyClock = Label(list, "", 26, 170, 229, 32, 23, style.muted, true);
            weeklyClock = Label(list, "", 277, 170, 229, 32, 23, style.muted, true);
            dailyClock.alignment = weeklyClock.alignment = TextAlignmentOptions.Center;

            var viewport = Flat(list, "Quest list viewport", 26, 224, 480, 477, Color.clear);
            viewport.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            questRows = Box(viewport.transform, "Quest rows", 0, 0, 480, 477);
            var rowsLayout = questRows.gameObject.AddComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = 10;
            rowsLayout.childControlWidth = rowsLayout.childControlHeight = false;
            rowsLayout.childForceExpandWidth = rowsLayout.childForceExpandHeight = false;
            questRows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            questRowTemplate = Box(questPage.transform, "Quest row template", 0, 0, 480, 88);
            var row = Action(questRowTemplate, "Quest row", 0, 0, 480, 88, style.card, null);
            var hit = row.targetGraphic.rectTransform;
            Outline(hit, 480, 88, style.accent).name = "Selected row outline";
            var rowTitle = row.GetComponentInChildren<TMP_Text>();
            rowTitle.name = "Quest name";
            rowTitle.rectTransform.anchoredPosition = new Vector2(19, -7);
            rowTitle.rectTransform.sizeDelta = new Vector2(442, 44);
            rowTitle.alignment = TextAlignmentOptions.MidlineLeft;
            rowTitle.fontSizeMin = 19;
            rowTitle.fontSizeMax = 29;
            Label(hit, "", 19, 50, 442, 26, 22, style.muted, true).name = "Quest progress";
            questRowTemplate.gameObject.SetActive(false);
            questScroll = viewport.gameObject.AddComponent<ScrollRect>();
            questScroll.viewport = viewport.rectTransform;
            questScroll.content = questRows;
            questScroll.horizontal = false;
            questScroll.movementType = ScrollRect.MovementType.Clamped;

            var details = Surface(questPage.transform, "Quest details", 1303, 264, 527, 482, style.panel);
            questTitle = Label(details, "", 31, 25, 465, 98, 47, style.ink, true);
            questTitle.font = style.headingFont;
            Flat(details, "Divider", 31, 126, 465, 2, style.edge);
            questProgress = Label(details, "", 31, 151, 465, 45, 30, style.ink, true);
            var track = Flat(details, "Progress track", 31, 201, 465, 14, style.slot);
            questFill = Flat(track.transform, "Progress fill", 0, 0, 465, 14, style.accent);
            questFill.rectTransform.anchorMin = Vector2.zero;
            questFill.rectTransform.anchorMax = Vector2.up;
            questFill.rectTransform.offsetMin = questFill.rectTransform.offsetMax = Vector2.zero;
            questReward = Label(details, "", 78, 235, 418, 48, 28, style.ink, true);
            Flat(details, "Gold icon", 31, 243, 34, 34, Color.white).sprite = goldIcon;
            claimQuest = Action(details, "Claim", 31, 313, 465, 78, PlayFill, null, 31);
            questClaimLabel = claimQuest.GetComponentInChildren<TMP_Text>();
            questNotice = Label(details, "", 31, 403, 465, 48, 22, style.muted, false);
            questPage.gameObject.SetActive(false);
        }
#endif

        private void SelectQuestPeriod(MiningQuestPeriod period)
        {
            questPeriod = period;
            foreach (Transform row in questRows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            questViews.Clear();
            selectedQuest = null;
            claimedQuestGold = null;
            foreach (var definition in quests.Data.Quests)
            {
                if (definition == null || !definition.IsValid || definition.Period != period) continue;
                var instance = Instantiate(questRowTemplate, questRows);
                instance.name = definition.QuestId;
                var row = instance.GetComponentInChildren<Button>(true);
                var hit = row.targetGraphic.transform;
                var edge = hit.Find("Selected row outline").GetComponent<UnityEngine.UI.Image>();
                var title = hit.Find("Quest name").GetComponent<TMP_Text>();
                var progress = hit.Find("Quest progress").GetComponent<TMP_Text>();
                instance.gameObject.SetActive(true);
                var targetQuest = definition;
                row.onClick.AddListener(() => { selectedQuest = targetQuest; claimedQuestGold = null; RefreshQuestPage(); });
                questViews.Add((definition, title, progress, edge, edge.transform.Find("Objective").GetComponent<UnityEngine.UI.Image>()));
                selectedQuest ??= definition;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(questRows);
            questScroll.StopMovement();
            questScroll.verticalNormalizedPosition = 1;
            dailyTab.interactable = period != MiningQuestPeriod.Daily;
            weeklyTab.interactable = period != MiningQuestPeriod.Weekly;
            RefreshQuestPage();
        }

        private void RefreshQuestPage()
        {
            if (page != Page.Quests) return;
            foreach (var item in questViews)
            {
                var definition = item.definition;
                item.title.text = definition.GetLocalizedName();
                item.progress.text = QuestState(definition, out int done);
                bool selectedRow = definition == selectedQuest;
                bool taken = quests.IsClaimed(definition.QuestId);
                bool ready = !taken && done >= definition.TargetAmount;
                item.edge.enabled = selectedRow;
                item.title.color = selectedRow ? Paper : InkBrown;
                item.progress.color = selectedRow ? Paper : ready ? ForestInk : Rust;
                if (ready || taken) item.progress.text = taken ? MiningLocalization.TextKey("CLAIMED","CLAIMED") :
                    MiningLocalization.TextKey("CLAIM","CLAIM");
                item.icon.sprite =
                    taken || ready ? stamp : ObjectiveArt(definition);
                item.icon.color =
                    taken ? new Color(1,1,1,.55f) : Color.white;
            }
            UpdateJournal();
            questNotice.text = claimedQuestGold.HasValue
                ? Format("MENU_QUEST_REWARD_RECEIVED", "+{0} GOLD", MiningMoneyFormatter.Format(claimedQuestGold.Value))
                : "";
            claimQuest.gameObject.SetActive(selectedQuest != null);
            if (selectedQuest == null)
            {
                questTitle.text = MiningLocalization.TextKey("MENU_QUEST_EMPTY", "No quests this period");
                questProgress.text = questReward.text = "";
                questFill.rectTransform.anchorMax = Vector2.up;
                return;
            }

            questTitle.text = selectedQuest.GetLocalizedName();
            questProgress.text = QuestState(selectedQuest, out int progress);
            questReward.text = selectedQuest.GetRewardPreview();
            questFill.rectTransform.anchorMax = new Vector2((float)progress / selectedQuest.TargetAmount, 1f);
            bool claimed = quests.IsClaimed(selectedQuest.QuestId);
            claimQuest.interactable = !claimed && progress >= selectedQuest.TargetAmount;
            questClaimLabel.text = claimed ? MiningLocalization.TextKey("CLAIMED", "CLAIMED") :
                claimQuest.interactable ? MiningLocalization.TextKey("CLAIM", "CLAIM") :
                MiningLocalization.TextKey("IN PROGRESS", "IN PROGRESS");
            questClaimLabel.color = claimQuest.interactable ? Paper : claimed ? ForestInk : Rust;
            claimQuest.targetGraphic.color = claimQuest.interactable ? ForestInk : Color.clear;
            claimStamp.enabled = claimed;
        }

        private string QuestState(MiningQuestDefinition definition, out int progress)
        {
            progress = Mathf.Min(quests.GetProgress(definition.QuestId), definition.TargetAmount);
            return Format("MENU_QUEST_PROGRESS", "{0:N0} / {1:N0}", progress, definition.TargetAmount);
        }

        private void ClaimSelectedQuest()
        {
            if (selectedQuest == null || !quests.TryClaimReward(selectedQuest.QuestId, out float reward)) return;
            claimedQuestGold = reward;
            RefreshQuestPage();
        }

        private void RefreshJournalLanguage()
        {
            RefreshQuestPage();
            nextQuestRefresh = 0;
            TickQuestPage();
        }

        private void TickQuestPage()
        {
            if (Time.unscaledTime < nextQuestRefresh) return;
            nextQuestRefresh = Time.unscaledTime + 1f;
            quests.RefreshPeriods();
            dailyClock.text = QuestCountdown(MiningQuestPeriod.Daily);
            weeklyClock.text = QuestCountdown(MiningQuestPeriod.Weekly);
        }

        private string QuestCountdown(MiningQuestPeriod period)
        {
            TimeSpan remaining = quests.GetTimeUntilReset(period);
            return remaining.Days > 0
                ? Format("MENU_QUEST_RESET_DAYS", "{0}d {1:00}:{2:00}:{3:00}",
                    remaining.Days, remaining.Hours, remaining.Minutes, remaining.Seconds)
                : Format("MENU_QUEST_RESET", "Reset {0:00}:{1:00}:{2:00}",
                    remaining.Hours, remaining.Minutes, remaining.Seconds);
        }
    }
}
