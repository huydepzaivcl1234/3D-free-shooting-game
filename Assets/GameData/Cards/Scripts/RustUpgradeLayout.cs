using GameData.Player.Script;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Unity.VectorGraphics;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    internal sealed class RustUpgradeLayout : MonoBehaviour
    {
        private const float Width = 1440f, Height = 810f;
        private static UIStyle sharedStyle;
        private static Color Teal => StoneSettings.Selected;
        private static Color Ink => StoneSettings.Ink;
        private static readonly Color Muted = C(0xC1CFCA), Line = C(0x927745);
        private static readonly Color Card = C(0x152427);
        private static readonly Color Back = C(0x081213), Shadow = C(0x060B0C);
        private static readonly Color ButtonFill = C(0x23423C), ButtonEdge = C(0xB79657);
        private Texture2D relics;

        private RectTransform design;
        internal RectTransform DraftRoot => design;
        private TMP_FontAsset body, pixel;
        private readonly UpgradeCardView[] cards = new UpgradeCardView[3];
        private bool descriptionsDirty;
        private LevelAscensionArt ascent;
        private TMP_Text rankTitle, rankHint, summaryTitle;
        private readonly System.Collections.Generic.List<GameObject> standardArt=new();

        internal void SetAscension(bool active,int level)
        {
            if(!ascent)
            {
                ascent=Rect(design,"Ascension",0,0,Width,Height).gameObject.AddComponent<LevelAscensionArt>();
                ascent.raycastTarget=false;
                ascent.transform.SetSiblingIndex(1);
                Flat(ascent.transform,"Aurora",22,21,1396,155,new Color32(67,90,139,255)).sprite =
                    Resources.Load<Sprite>("RunArt/Sky");
                var shard=Flat(ascent.transform,"Experience shard",700,24,40,40,Color.white);
                shard.sprite=Resources.Load<Sprite>("FieldJournal/Xp");
                shard.preserveAspect=true;
                rankTitle=Label(ascent.transform,"Rank gained","",460,60,520,64,51,StoneSettings.Gold,TextAlignmentOptions.Center,heading:true);
                rankTitle.enableAutoSizing=true;
                rankTitle.fontSizeMax=51;rankTitle.fontSizeMin=32;
                rankHint=Label(ascent.transform,"Upgrade prompt","",314,121,812,35,21,Ink,TextAlignmentOptions.Center);
                var side=design.Find("Run summary");
                summaryTitle=side.Find("Current stats").GetComponent<TMP_Text>();
                foreach(string key in new[]{"Window masonry","Recessed card tray","Heading rule","Mode","Subtitle","Title","Queued cards",
                    "Run summary/Run summary frame","Run summary/Level badge","Run summary/Level badge shadow","Run summary/Player level"})
                {
                    var graphic=design.Find(key);
                    if(graphic) standardArt.Add(graphic.gameObject);
                }
            }
            ascent.gameObject.SetActive(active);
            foreach(var graphic in standardArt)graphic.SetActive(!active);
            summaryTitle.rectTransform.anchoredPosition=new Vector2(active?103:116,-211);
            summaryTitle.color=active?C(0x77ECE3):Ink;
            if(!active)return;
            rankNumber=level;
            RefreshRank();
        }

        private int rankNumber;
        private void OnEnable()=>MiningLocalization.LanguageChanged+=RefreshRank;
        private void OnDisable()=>MiningLocalization.LanguageChanged-=RefreshRank;
        private void RefreshRank()
        {
            if(!ascent || !ascent.gameObject.activeSelf)return;
            // The gameplay scene can contain an older baked Lean CSV cache.
            var title=MiningLocalization.TextKey("DRAFT_LEVEL_UP","Level up");
            rankTitle.text=string.Format(MiningLocalization.TextKey("DRAFT_ASCEND",title+"  ·  {0}"),rankNumber);
            rankHint.text=MiningLocalization.TextKey("DRAFT_ASCEND_HINT",
                MiningLocalization.Text("Choose one weapon or blessing upgrade","Chọn một nâng cấp vũ khí hoặc phước lành"));
        }

        internal void Build(UpgradePanelView view, TMP_FontAsset fallback, Material backdrop)
        {
            if (design) return;
            sharedStyle = UIStyle.Shared;
            body = sharedStyle ? sharedStyle.bodyFont : TMP_Settings.defaultFontAsset;
            if (!body) body = fallback;
            pixel = sharedStyle ? sharedStyle.Pixel : body;

            var root = (RectTransform)transform;
            foreach (Transform child in root) child.gameObject.SetActive(false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            if (TryGetComponent<Image>(out var oldImage)) oldImage.enabled = false;
            if (TryGetComponent<Outline>(out var oldOutline)) oldOutline.enabled = false;

            var dimmer = Flat(root, "Live backdrop", 0, 0, 0, 0, new Color(Back.r, Back.g, Back.b, .65f));
            Stretch(dimmer.rectTransform);
            dimmer.raycastTarget = true;
            if (backdrop && backdrop.shader.isSupported &&
                UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                    is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset { supportsCameraOpaqueTexture: true })
            {
                dimmer.material = backdrop;
                dimmer.color = Color.white;
            }

            design = Rect(root, "Rust and Charcoal", 0, 0, Width, Height);
            design.anchorMin = design.anchorMax = design.pivot = new Vector2(.5f, .5f);
            design.anchoredPosition = Vector2.zero;
            Fit();
            Surface(design, "Window shadow", 24, 24, 1398, 768, Shadow, Shadow, Shadow, 6, 0);
            var sanctuary=Flat(design,"Window masonry",21,21,1398,768,Color.white);
            sanctuary.color = Color.clear;
            OutpostArt.Stage(sanctuary.transform, OutpostStage.Manuscript, 1438, 803);
            var tome=Flat(sanctuary.transform,"Spellbook",41,12,152,152,Color.white);
            tome.sprite=OutpostArt.Get(OutpostSceneArt.Grimoire);
            tome.preserveAspect=true;
            Flat(design, "Recessed card tray", 41, 184, 1354, 532, new Color32(9,12,26,120));
            
            Localize(Label(design, "Mode", "SURVIVOR / THE SANCTUARY", 222, 41, 640, 25, 17, Teal, bold:true), "DRAFT_HEADER");
            view.title = Label(design, "Title", "", 221, 57, 845, 91, 50, StoneSettings.Gold, heading:true);
            view.title.enableAutoSizing=true;
            view.title.fontSizeMin=34;
            view.title.fontSizeMax=50;
            Localize(Label(design, "Subtitle", "One choice. A stronger run.", 224, 137, 680, 31, 20, Muted), "DRAFT_SUBTITLE");
            view.queueCount = Label(design, "Queued cards", "", 1050, 127, 324, 36, 19, Muted, TextAlignmentOptions.MidlineRight, bold:true);
            view.close = Control(design, "Close", 1322, 58, 48, 45, "×", out _);
            BuildOwned(view);

            view.cardsRoot = Rect(design, "Offers", 0, 0, Width, Height);
            view.slots = new UpgradePanelView.OfferSlot[3];
            for (int i = 0; i < view.slots.Length; i++)
            {
                cards[i] = BuildCard(view.cardsRoot, i);
                view.slots[i] = cards[i].bindings;
            }
            Flat(design, "Footer divider", 50, 721, 1338, 1, Line);
            view.later = Control(design, "Later", 53, 733, 164, 33, MiningLocalization.TextKey("CHOICE_LATER","LATER"), out var later);
            later.alignment = TextAlignmentOptions.MidlineLeft;
            later.margin = new Vector4(15, 0, 0, 0);
            Label((RectTransform)view.later.transform, "Esc", "Esc", 104, 0, 43, 33, 13, Muted, TextAlignmentOptions.MidlineRight);
            Label(design, "Keys", "1–3", 420, 733, 42, 33, 17, Teal, bold:true);
            Localize(Label(design, "Hint", "Choose an offer", 463, 733, 250, 33, 15, Ink), "DRAFT_KEYBOARD_HINT");
            view.transparent = null;
            view.transparentLabel = null;
            view.sceneryCover = null;
        }

        internal Button BuildReroll(out TMP_Text label)
        {
            return Control(design, "Lootbox reroll", 1190, 733, 187, 33, "", out label);
        }

        private void BuildOwned(UpgradePanelView view)
        {
            var sidebar = Rect(design, "Run summary", 1000, 0, 0, 0);
            StoneSettings.Trim(Flat(sidebar, "Run summary frame", 48, 192, 341, 512, Color.white), Finish.Ink);
            Raised(sidebar, "Level badge", 65, 209, 39, 34, ButtonFill, ButtonEdge, 3);
            view.playerLevel = Label(sidebar, "Player level", "", 65, 209, 39, 34, 20, Ink, TextAlignmentOptions.Center, bold:true);
            Localize(Label(sidebar, "Current stats", "CURRENT STATS", 116, 211, 205, 32, 22, Ink, heading:true), "DRAFT_CURRENT_STATS");
            Flat(sidebar, "Stats divider", 67, 251, 303, 1, Line);
            BuildStats(sidebar, design, 66, 263, 288, false);

            Flat(sidebar, "Inventory divider", 67, 557, 303, 1, Line);
            Localize(Label(sidebar, "Owned cards", "OWNED CARDS", 67, 565, 190, 25, 17, Ink, heading:true), "DRAFT_OWNED_CARDS");
            view.ownedCount = Label(sidebar, "Owned count", "", 284, 567, 81, 20, 12, Muted, TextAlignmentOptions.MidlineRight, bold:true);
            var scroll = SummaryScroll(sidebar, "Owned scroll", 66, 596, 302, 91);
            view.ownedContent = Rect(scroll.viewport, "Owned list", 0, 0, 302, 0);
            scroll.content = view.ownedContent;
            var group = view.ownedContent.gameObject.AddComponent<VerticalLayoutGroup>();
            group.spacing = 2;
            group.childControlHeight = false;
            group.childControlWidth = false;
            group.childForceExpandHeight = false;
            group.childForceExpandWidth = false;
            view.ownedContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            view.ownedEmpty = Localize(Label(view.ownedContent, "Empty", "Your journey begins here.", 0, 0, 302, 36, 15, Muted), "DRAFT_OWNED_EMPTY");
            var row = view.ownedRowTemplate = Rect(view.ownedContent, "Owned row template", 0, 0, 302, 41);
            Icons(row, 0, 3, 32, out _, out _);
            Label(row, "Name", "", 44, 0, 171, 38, 17, Ink);
            Label(row, "Level", "", 216, 0, 84, 38, 14, Muted, TextAlignmentOptions.MidlineRight, bold:true);
            Flat(row, "Divider", 44, 38, 256, 1, Line);
            row.gameObject.SetActive(false);

        }

        internal void BuildChestStats(RectTransform parent, TMP_FontAsset font)
        {
            chestStats = true;
            body = font;
            pixel = font;
            Localize(Label(parent, "Stats", "STATS", 15, 14, 230, 38, 23, Ink, heading:true), "SUPPORT_CHEST_STATS");
            BuildStats(parent, parent, 14, 64, 540, true);
        }

        private void BuildStats(RectTransform sidebar, Transform tooltipParent, float x, float y, float height, bool grouped)
        {
            var stats = SummaryScroll(sidebar, "Stats", x, y, 302, height);
            stats.content = Rect(stats.viewport, "Stat rows", 0, 0, 302, 0);
            statsValues = new TMP_Text[22];
            int index = 0;
            float top = 0f;
            Stat("Difficulty", "DRAFT_TOTAL_DIFFICULTY");
            Group("Survival", "PLAYER_STATS_SURVIVAL");
            Stat("Health", "PLAYER_STATS_HEALTH");
            Stat("HP regeneration", "PLAYER_STATS_REGEN_SPEED");
            Stat("Armor", "PLAYER_STATS_ARMOR");
            Stat("Magic resistance", "PLAYER_STATS_MAGIC_RESISTANCE");
            Stat("Evasion", "DRAFT_TOTAL_EVASION");
            Stat("Life steal", "DRAFT_STAT_BlessLifeSteal");
            Group("Offense", "SUPPORT_CHEST_OFFENSE");
            Stat("Damage", "DRAFT_BUILD_DAMAGE");
            Stat("Attack speed", "DRAFT_BUILD_ATTACK_SPEED");
            Stat("Critical chance", "DRAFT_STAT_BlessPrecision");
            Stat("Critical damage", "DRAFT_STAT_BlessCrit");
            Stat("Attack range", "DRAFT_BUILD_ATTACK_RANGE");
            Stat("Projectile speed", "DRAFT_BUILD_PROJECTILE_SPEED");
            Stat("Bonus projectiles", "DRAFT_TOTAL_BONUS_PROJECTILES");
            Stat("Weapon size", "DRAFT_TOTAL_WEAPON_SIZE");
            Group("Run modifiers", "SUPPORT_CHEST_RUN_MODIFIERS");
            Stat("Movement speed", grouped ? "SUPPORT_CHEST_WALK_RUN" : "PLAYER_STATS_MOVEMENT_SPEED");
            Stat("Extra jumps", "DRAFT_TOTAL_JUMPS");
            Stat("Luck", "DRAFT_STAT_BlessLuck");
            Stat("Pickup range", "DRAFT_TOTAL_PICKUP");
            Stat("XP gain", "DRAFT_TOTAL_XP");
            Stat("Gold gain", "DRAFT_TOTAL_GOLD");
            Stat("Stamina", "PLAYER_STATS_STAMINA");
            stats.content.sizeDelta = new Vector2(302f, top);

            chaosIcon = Flat(sidebar, "Chaos Bless history", grouped ? 278 : 333, grouped ? 15 : 208, 35, 35, Color.white);
            chaosIcon.preserveAspect = true;
            chaosIcon.raycastTarget = true;
            var trigger = chaosIcon.gameObject.AddComponent<EventTrigger>();
            BindHover(trigger, EventTriggerType.PointerEnter, true);
            BindHover(trigger, EventTriggerType.PointerExit, false);
            chaosTooltip = Rect(tooltipParent, "Chaos Stat History", grouped ? -290 : 758, grouped ? 55 : 250, 611, 60);
            chaosTooltipBackground = Surface(chaosTooltip, "Background", 0, 0, 611, 60, Back, ButtonEdge, ButtonEdge, 4, 2).rectTransform;
            Localize(Label(chaosTooltip, "Heading", "Chaos Bless", 14, 8, 578, 24, 20, Ink, heading:true), "CHAOS_HISTORY_TITLE");
            chaosEmpty = Localize(Label(chaosTooltip, "Empty", "No Chaos rolls recorded yet", 14, 36, 578, 22, 15, Muted), "CHAOS_HISTORY_EMPTY");
            chaosRows = new TMP_Text[ChaosBlessing.Pool.Length];
            for (int i = 0; i < chaosRows.Length; i++)
                chaosRows[i] = Label(chaosTooltip, "Roll", "", 14, 36, 284, 22, 15, Ink);
            chaosTooltip.gameObject.SetActive(false);
            chaosIcon.gameObject.SetActive(false);

            void Group(string name, string key)
            {
                if (!grouped) return;
                var title = Label(stats.content, name, name, 3, top, 290, 23, 14, Teal, bold:true);
                title.overflowMode = TextOverflowModes.Truncate;
                Localize(title, key);
                top += 24f;
            }

            void Stat(string name, string key)
            {
                var rowRoot = Rect(stats.content, name, 0, top, 302, 18);
                if (!grouped && (index & 1)==0) Flat(rowRoot,"Readout",0,0,302,18,new Color(.45f,.79f,.98f,.055f));
                if (grouped)
                {
                    if ((index & 1) != 0) Flat(rowRoot, "Row shading", 0, 0, 302, 18, new Color(1, 1, 1, .04f));
                    Flat(rowRoot, "Row divider", 0, 17, 302, 1, new Color(1, 1, 1, .09f));
                }
                top += 18f;
                Localize(Label(rowRoot, "Name", name, 3, -2, 191, 22, 14, Muted), key);
                statsValues[index++] = Label(rowRoot, "Value", "", 188, -2, 109, 22, 14, Ink, TextAlignmentOptions.MidlineRight);
            }
        }

        private static ScrollRect SummaryScroll(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var root = Rect(parent, name, x, y, width, height);
            Flat(root, "Scroll target", 0, 0, width, height, Color.clear).raycastTarget = true;
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 27f;
            scroll.viewport = Rect(root, "Viewport", 0, 0, width, height);
            scroll.viewport.gameObject.AddComponent<RectMask2D>();
            var track = Flat(root, "Scrollbar track", width + 3f, 0, 5f, height, Line);
            var handle = Flat(track.transform, "Scrollbar handle", 0, 0, 5f, height, ButtonEdge);
            Stretch(handle.rectTransform);
            track.raycastTarget = true;
            handle.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.targetGraphic = handle;
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        private bool chestStats;
        private TMP_Text[] statsValues, chaosRows;
        private TMP_Text chaosEmpty;
        private Image chaosIcon;
        private RectTransform chaosTooltip, chaosTooltipBackground;

        private void BindHover(EventTrigger trigger, EventTriggerType type, bool show)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ =>
            {
                chaosTooltip.gameObject.SetActive(show);
                if (show)
                {
                    chaosTooltip.SetAsLastSibling();
                }
            });
            trigger.triggers.Add(entry);
        }

        internal void RefreshRunSummary(PlayerStats stats, CharacterHealth health, SurvivorAutoCombat combat)
        {
            if (statsValues == null || !stats) return;
            static string Number(float value) => GameplayNumberFormatter.Format(value);
            static string Percent(float value) => Number(value) + "%";
            int row = 0;
            statsValues[row++].SetText(Percent(MonsterSpawnZone.DifficultyFor(stats) * 100f));
            statsValues[row++].SetText(GameplayNumberFormatter.FormatHealthPair(health ? health.Health : stats.MaxHealth, stats.MaxHealth));
            float regen = health ? health.EffectiveRegenAmount : stats.RegenAmount;
            float interval = health ? health.RegenInterval : stats.RegenInterval;
            statsValues[row++].SetText(Number(regen / Mathf.Max(.01f, interval)) + " HP/s");
            statsValues[row++].SetText(Number(health ? health.Armor : stats.Armor));
            statsValues[row++].SetText(Number(health ? health.MagicResistance : stats.MagicResistance));
            statsValues[row++].SetText(Percent(stats.EvasionChance * 100f));
            statsValues[row++].SetText(Percent(stats.LifeStealChance * 100f));
            statsValues[row++].SetText(GameplayNumberFormatter.FormatDamage((combat ? combat.EffectiveDamage : stats.Damage) * stats.BlessDamageMultiplier));
            statsValues[row++].SetText(Number(combat ? combat.ShotsPerSecond : stats.AttackSpeed) + " /s");
            statsValues[row++].SetText(Percent(stats.CriticalChance * 100f));
            statsValues[row++].SetText(Percent(stats.CriticalMultiplier * 100f));
            statsValues[row++].SetText(Number(combat ? combat.AttackRange : 0f) + " m");
            statsValues[row++].SetText(Number(combat ? combat.ProjectileSpeed : 0f) + " m/s");
            statsValues[row++].SetText("+{0:0}", stats.BonusProjectileCount);
            statsValues[row++].SetText(Percent(stats.WeaponSizeMultiplier * 100f));
            if (chestStats) statsValues[row++].SetText(Number(stats.WalkSpeed) + " / " + Number(stats.RunSpeed) + " m/s");
            else statsValues[row++].SetText(Number(stats.WalkSpeed) + " m/s");
            statsValues[row++].SetText("+{0:0}", stats.ExtraJumps);
            statsValues[row++].SetText("+" + Percent(stats.LuckBonus * 100f));
            statsValues[row++].SetText(Percent(stats.PickupRangeMultiplier * 100f));
            statsValues[row++].SetText(Percent(100f + stats.UpgradeBonus(SurvivorUpgradeId.ChaosXpGain)));
            statsValues[row++].SetText(Percent(stats.GoldGainMultiplier * 100f));
            var stamina = stats.GetComponent<AnimationRunMana>();
            if (stamina && stats.CoreData) statsValues[row].SetText("{0:0} / {1:0}", stamina.CurrentMana, stats.CoreData.maxStamina);
            else statsValues[row].SetText("—");

            var blessing = stats.FindBlessing(SurvivorUpgradeId.BlessChaos);
            bool equipped = blessing && stats.UpgradeLevel(SurvivorUpgradeId.BlessChaos) > 0;
            chaosTooltip.gameObject.SetActive(false);
            chaosIcon.gameObject.SetActive(equipped);
            if (!equipped) return;
            chaosIcon.sprite = blessing.icon;
            int visible = 0;
            for (int i = 0; i < chaosRows.Length; i++)
            {
                float total = stats.ChaosTotal(i);
                var label = chaosRows[i];
                label.gameObject.SetActive(total > 0f);
                if (total <= 0f) continue;
                var stat = ChaosBlessing.Pool[i];
                label.SetText(MiningLocalization.TextKey(stat.Key, stat.Fallback), total);
                label.rectTransform.anchoredPosition = new Vector2(14f + 293f * (visible % 2), -36f - 22f * (visible / 2));
                visible++;
            }
            chaosEmpty.gameObject.SetActive(visible == 0);
            chaosTooltipBackground.sizeDelta = new Vector2(611f, 46f + 22f * Mathf.Max(1, (visible + 1) / 2));
        }

        private static TMP_Text Localize(TMP_Text label, string key)
        {
            var translation = label.gameObject.AddComponent<Lean.Localization.LeanLocalizedTextMeshProUGUI>();
            translation.TranslationName = key;
            return label;
        }

        private UpgradeCardView BuildCard(RectTransform parent, int index)
        {
            const float x = 50, y = 192, width = 312, height = 512;
            var root = Rect(parent, "Offer " + (index + 1), x + index * 329, y, width, height);
            root.pivot = new Vector2(.5f, .5f);
            root.anchoredPosition = new Vector2(x + index * 329 + width * .5f, -y - height * .5f);
            var row = root.gameObject.AddComponent<UpgradeCardView>();
            var slot = row.bindings;
            slot.button = root.gameObject.AddComponent<Button>();
            slot.button.transition = Selectable.Transition.None;
            var frame = Raised(root, "Card border", 0, 0, 312, 512, Card, Back, 4);
            slot.button.targetGraphic = frame;
            frame.raycastTarget = true;
            if (!relics) relics = Resources.Load<Texture2D>("DraftRelics");
            // Each 180 x 280 portrait includes a 12-pixel transparent halo on every side.
            var portrait = Rect(root, "Relic frame", -24, -24, 360, 560).gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;
            portrait.texture = relics;
            root.gameObject.AddComponent<UpgradeChoiceFx>();
            slot.rarity = Label(root, "Rarity", "", 43, 21, 226, 27, 20, Muted, TextAlignmentOptions.Center, heading:true);
            slot.rarity.enableAutoSizing = true;
            slot.rarity.fontSizeMin = 12;
            slot.rarity.fontSizeMax = 20;
            slot.number = Label(root, "Shortcut", "", 264, 22, 24, 24, 15, Ink, TextAlignmentOptions.Center, bold:true);
            Icons(root, 96, 70, 120, out slot.rasterIcon, out slot.vectorIcon);
            slot.name = Label(root, "Title", "", 22, 230, 268, 45, 29, Ink, TextAlignmentOptions.Center, heading:true);
            slot.name.enableAutoSizing = true;
            slot.name.fontSizeMin = 18;
            slot.name.fontSizeMax = 29;
            var description = Rect(root, "Description scroll", 24, 276, 264, 83);
            var scroll = description.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 22;
            var viewport = Rect(description, "Description viewport", 0, 0, 256, 83);
            viewport.gameObject.AddComponent<RectMask2D>();
            Flat(viewport, "Description scroll target", 0, 0, 256, 83, Color.clear).raycastTarget = true;
            slot.description = Label(viewport, "Description", "", 0, 0, 256, 83, 15, Muted);
            slot.description.textWrappingMode = TextWrappingModes.Normal;
            slot.description.overflowMode = TextOverflowModes.Overflow;
            scroll.viewport = viewport;
            scroll.content = slot.description.rectTransform;
            var track = Flat(description, "Description scroll track", 260, 0, 4, 83, Line);
            var handle = Flat(track.transform, "Handle", 0, 0, 4, 83, ButtonEdge);
            Stretch(handle.rectTransform);
            handle.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.targetGraphic = handle;
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            var metric=Flat(root, "Stat preview", 24, 365, 264, 48, new Color32(4,11,21,146));
            slot.previewCaption = Label(root, "Metric", "", 34, 365, 242, 20, 13, Muted, bold:true);
            slot.previewValue = Label(root, "Value", "", 34, 385, 242, 24, 20, Ink, bold:true);
            slot.previewValue.enableAutoSizing = true;
            slot.previewValue.fontSizeMin = 12;
            slot.previewValue.fontSizeMax = 20;
            slot.previewCaption.enableAutoSizing=true;
            slot.previewCaption.fontSizeMin=11; slot.previewCaption.fontSizeMax=13;
            slot.level = Label(root, "Level", "", 24, 420, 264, 26, 14, Muted, bold:true);
            var progress = new Image[10];
            for (int i = 0; i < progress.Length; i++)
            {
                Flat(root, "Track " + (i + 1), 24 + i * 27, 449, 21, 8, C(0x364949));
                progress[i] = Flat(root, "Progress " + (i + 1), 24 + i * 27, 449, 21, 8, Color.clear);
            }
            var action = Raised(root, "Select upgrade", 22, 467, 268, 33, ButtonFill, ButtonEdge, 3);
            var seal = Flat(root, "Seal highlight", 26, 471, 260, 2, Color.white);
            slot.actionLabel = Label(root, "Action", "SELECT UPGRADE", 22, 469, 268, 29, 14, Ink, TextAlignmentOptions.Center, bold:true);
            row.RustStyle = new CardStyle(frame, action, portrait, seal, progress, slot.rarity, slot.actionLabel, scroll, slot.description,metric,slot.previewCaption,slot.previewValue);
            return row;
        }

        internal sealed class CardStyle
        {
            private readonly UpgradePixelSurface frame, action;
            private readonly RawImage portrait;
            private readonly Image seal;
            private readonly Image[] cells;
            private readonly TMP_Text rarityLabel, actionLabel;
            private string selectText, selectedText;
            private readonly ScrollRect descriptionScroll;
            private readonly TMP_Text description,caption,value;
            private readonly Image metric;
            private Color accent;
            internal CardStyle(UpgradePixelSurface frame, UpgradePixelSurface action, RawImage portrait, Image seal,
                Image[] cells, TMP_Text rarityLabel, TMP_Text actionLabel, ScrollRect descriptionScroll, TMP_Text description,Image metric,TMP_Text caption,TMP_Text value)
            {
                this.frame = frame; this.action = action; this.portrait = portrait; this.seal = seal;
                this.cells = cells; this.rarityLabel = rarityLabel; this.actionLabel = actionLabel;
                this.descriptionScroll = descriptionScroll; this.description = description;
                this.metric=metric;this.caption=caption;this.value=value;
            }

            internal void UpdateOffer(SurvivorUpgradeData.Offer offer, int level, string action = null, string selected = null, Color? draftAccent = null, int draftCap = 0)
            {
                selectText = action;
                selectedText = selected;
                int rarity = Mathf.Clamp(offer.rarity, 0, 4);
                portrait.uvRect = new Rect(rarity * .2f, 0, .2f, 1);
                accent = draftAccent ?? DraftRarity.Color(rarity);
                rarityLabel.color = Color.Lerp(accent, Color.white, .46f);
                seal.color = Color.Lerp(accent, Color.white, .25f);
                int maximum = draftCap > 0 ? draftCap : SurvivorUpgradeData.LevelCap;
                float progress = level * cells.Length / (float)maximum;
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i].color = accent;
                    cells[i].rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Round(21 * Mathf.Clamp01(progress - i)));
                }
                PaintFocus(false, false);
            }

            internal void SetMetricVisible(bool visible)
            {
                // For passive cards the level row already explains what will be gained.
                if(metric.gameObject.activeSelf==visible)return;
                metric.gameObject.SetActive(visible);
                caption.gameObject.SetActive(visible);
                value.gameObject.SetActive(visible);
                float height=visible?83:133;
                var axis=RectTransform.Axis.Vertical;
                ((RectTransform)descriptionScroll.transform).SetSizeWithCurrentAnchors(axis,height);
                descriptionScroll.viewport.SetSizeWithCurrentAnchors(axis,height);
                descriptionScroll.viewport.Find("Description scroll target").GetComponent<RectTransform>().SetSizeWithCurrentAnchors(axis,height);
                ((RectTransform)descriptionScroll.verticalScrollbar.transform).SetSizeWithCurrentAnchors(axis,height);
            }

            internal void FitDescription()
            {
                const float width = 256;
                float viewportHeight=descriptionScroll.viewport.rect.height;
                description.fontSize = 18;
                if (description.GetPreferredValues(description.text, width, Mathf.Infinity).y > viewportHeight)
                    description.fontSize = 15;
                float height = Mathf.Ceil(description.GetPreferredValues(description.text, width, Mathf.Infinity).y) + 2;
                descriptionScroll.vertical = height > viewportHeight;
                description.alignment = descriptionScroll.vertical ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
                description.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(viewportHeight, height));
                descriptionScroll.StopMovement();
                description.rectTransform.anchoredPosition = Vector2.zero;
            }

            internal void PaintFocus(bool focused, bool acquired)
            {
                var edge = Color.Lerp(accent, Color.white, focused ? .68f : .14f);
                Paint(frame, Card, edge, 4);
                Paint(action, Color.Lerp(Back, accent, focused ? .49f : .26f), edge, 3);
                actionLabel.text = acquired ? selectedText ?? "ACQUIRED" : selectText ?? MiningLocalization.TextKey("CHOICE_TAKE","SELECT UPGRADE");
                actionLabel.color = focused ? Color.white : Ink;
            }
        }

        private Button Control(RectTransform parent, string name, float x, float y, float w, float h, string text, out TMP_Text label)
        {
            var root = Rect(parent, name, x, y, w, h);
            var graphic = Flat(root, "Face", 0, 0, w, h, Color.white);
            graphic.raycastTarget = true;
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            StoneSettings.RewardButton(button);
            if(name=="Lootbox reroll")
            {
                StoneSettings.Trim(graphic,Finish.Arcane);
                Flat(root,"Shuffle",8,5,23,23,Color.white).sprite=OutpostGlyphs.Get(OutpostGlyphs.Mark.Reroll);
            }
            label = Label(root, "Label", text, 0, 0, w, h, 14, Ink, TextAlignmentOptions.Center, bold:true);
            return button;
        }

        private static void Icons(RectTransform p, float x, float y, float size, out Image raster, out SVGImage vector)
        {
            raster = Flat(p, "Raster icon", x, y, size, size, Color.white);
            raster.preserveAspect = true;
            vector = Rect(p, "Vector icon", x, y, size, size).gameObject.AddComponent<SVGImage>();
            vector.preserveAspect = true;
            vector.raycastTarget = false;
        }

        private TMP_Text Label(Transform parent, string name, string value, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, bool heading = false, bool bold = false)
        {
            var text = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            if (heading && pixel) text.font = pixel;
            else if (body) text.font = body;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = text.font != null && text.font.HasCharacter('\u2026') ? TextOverflowModes.Ellipsis : TextOverflowModes.Truncate;
            text.richText = false;
            text.raycastTarget = false;
            text.alignment = alignment;
            text.color = color;
            text.text = value;
            return text;
        }

        private static Color C(uint hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
        private static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Image Flat(Transform p, string name, float x, float y, float w, float h, Color color)
        {
            var image = Rect(p, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static UpgradePixelSurface Raised(Transform p, string name, float x, float y, float w, float h, Color face, Color edge, float notch)
        {
            Surface(p, name + " shadow", x + 3, y + 3, w, h, Shadow, Shadow, Shadow, notch, 0);
            return Surface(p, name, x, y, w, h, face, Light(edge), Dark(edge), notch, 2);
        }

        private static void Paint(UpgradePixelSurface surface, Color face, Color edge, float notch) =>
            surface.Paint(face, Light(edge), Dark(edge), notch, 2);
        private static Color Light(Color edge) => Color.Lerp(edge, Ink, .22f);
        private static Color Dark(Color edge) => Color.Lerp(edge, Back, .36f);

        private static UpgradePixelSurface Surface(Transform p, string name, float x, float y, float w, float h,
            Color face, Color light, Color dark, float notch, float line, bool recessed = false)
        {
            var g = Rect(p, name, x, y, w, h).gameObject.AddComponent<UpgradePixelSurface>();
            g.raycastTarget = false;
            g.Paint(face, light, dark, notch, line, recessed);
            return g;
        }

        private void Fit()
        {
            if (!design) return;
            var area = ((RectTransform)transform).rect;
            if (area.width > 0 && area.height > 0)
                design.localScale = Vector3.one * Mathf.Min(area.width / Width, area.height / Height);
        }

        private void OnRectTransformDimensionsChange() => Fit();

        internal void RefreshDescriptions() => descriptionsDirty = true;

        private void LateUpdate()
        {
            if (!descriptionsDirty) return;
            descriptionsDirty = false;
            // TMP measures the text after the coordinator activates the card panel.
            foreach (var card in cards)
                if (card && card.gameObject.activeInHierarchy) card.RustStyle.FitDescription();
        }

    }
}

