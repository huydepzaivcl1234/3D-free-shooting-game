using System.Collections.Generic;
using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorChestRewardPanel
    {
        private const int ShrineChoiceCount = 3, ShrineIconCount = 19;
        private static readonly Color ShrineTeal = new Color32(116, 252, 201, 255);
        private static readonly Color ShrineGold = new Color32(250, 195, 90, 255);
        private static readonly Color ShrineDanger = new Color32(255, 119, 103, 255);

        private readonly struct ShrineStat
        {
            internal readonly SurvivorUpgradeId Id;
            internal readonly string NameKey, Fallback;
            internal readonly int IconIndex;

            internal ShrineStat(SurvivorUpgradeId id, string nameKey, string fallback, int iconIndex)
            {
                Id = id;
                NameKey = nameKey;
                Fallback = fallback;
                IconIndex = iconIndex;
            }
        }

        private static readonly ShrineStat[] ShrineStats =
        {
            new(SurvivorUpgradeId.BlessStrength, "DRAFT_BUILD_DAMAGE", "Damage", 0),
            new(SurvivorUpgradeId.BlessAttackSpeed, "DRAFT_BUILD_ATTACK_SPEED", "Attack Speed", 3),
            new(SurvivorUpgradeId.BlessPrecision, "DRAFT_STAT_BlessPrecision", "Crit Chance", 1),
            new(SurvivorUpgradeId.BlessCrit, "DRAFT_STAT_BlessCrit", "Crit Damage", 2),
            new(SurvivorUpgradeId.BlessProjectileSpeed, "DRAFT_BUILD_PROJECTILE_SPEED", "Projectile Speed", 12),
            new(SurvivorUpgradeId.ChaosSize, "DRAFT_TOTAL_WEAPON_SIZE", "Weapon Size", 13),
            new(SurvivorUpgradeId.MaxHealth, "SHRINE_STAT_MAX_HP", "Max HP", 4),
            new(SurvivorUpgradeId.Regeneration, "PLAYER_STATS_REGEN_SPEED", "HP Regen", 5),
            new(SurvivorUpgradeId.Armor, "PLAYER_STATS_ARMOR", "Armor", 6),
            new(SurvivorUpgradeId.MagicResistance, "PLAYER_STATS_MAGIC_RESISTANCE", "Magic Resistance", 14),
            new(SurvivorUpgradeId.ChaosEvasion, "DRAFT_TOTAL_EVASION", "Evasion", 15),
            new(SurvivorUpgradeId.BlessLifeSteal, "DRAFT_STAT_BlessLifeSteal", "Life Steal", 16),
            new(SurvivorUpgradeId.BlessSpeed, "PLAYER_STATS_MOVEMENT_SPEED", "Movement Speed", 7),
            new(SurvivorUpgradeId.BlessLuck, "DRAFT_STAT_BlessLuck", "Luck", 10),
            new(SurvivorUpgradeId.BlessCurse, "DRAFT_TOTAL_DIFFICULTY", "Difficulty", 17),
            new(SurvivorUpgradeId.AttackRange, "DRAFT_BUILD_ATTACK_RANGE", "Attack Range", 18),
            new(SurvivorUpgradeId.ChaosPickupRange, "DRAFT_TOTAL_PICKUP", "Pickup Range", 11),
            new(SurvivorUpgradeId.ChaosXpGain, "DRAFT_TOTAL_XP", "XP Gain", 9),
            new(SurvivorUpgradeId.ChaosGoldGain, "DRAFT_TOTAL_GOLD", "Gold Gain", 8)
        };

        private SupportUpgradePillar shrine;
        private PlayerStats shrinePlayer;
        private bool goldenShrine;
        private const float ShrineZoomSeconds = .28f, ShrineEntranceSeconds = .50f;
        private float shrineEntranceElapsed;
        private RectTransform chestContent, shrineContent;
        private Image shrineHeader;
        private TMP_Text shrineTitle, shrineSubtitle, shrineIgnoreLabel;
        private Button shrineIgnore;
        private readonly Button[] shrineButtons = new Button[ShrineChoiceCount];
        private readonly Image[] shrineEdges = new Image[ShrineChoiceCount];
        private readonly Image[] shrineIconViews = new Image[ShrineChoiceCount];
        private readonly Sprite[] shrineStatIcons = new Sprite[ShrineIconCount];
        private readonly TMP_Text[] shrineBadges = new TMP_Text[ShrineChoiceCount];
        private readonly TMP_Text[] shrineNames = new TMP_Text[ShrineChoiceCount];
        private readonly TMP_Text[] shrineDetails = new TMP_Text[ShrineChoiceCount];
        private readonly (int stat, int amount)[] shrineOffers = new (int, int)[ShrineChoiceCount];
        private readonly int[] shrineCandidates = new int[ShrineStats.Length];

        internal static bool ShowShrine(UiPanelCoordinator coordinator, SupportUpgradePillar shrine, PlayerStats player, bool golden)
        {
            if (!coordinator || !coordinator.isActiveAndEnabled || coordinator.BlocksGameplay || !shrine || !player ||
                Time.timeScale <= 0f || RunCheckpoint.IsRestoring) return false;

            Warm();
            instance.BeginShrine(coordinator, shrine, player, golden);
            return true;
        }

        private void BeginShrine(UiPanelCoordinator coordinator, SupportUpgradePillar source, PlayerStats player, bool golden)
        {
            this.coordinator = coordinator;
            shrine = source;
            shrinePlayer = player;
            goldenShrine = golden;
            closing = false;
            chestContent.gameObject.SetActive(false);
            shrineContent.gameObject.SetActive(true);
            SetShrineSkin(true);
            RollShrineOffers(player, golden);
            shrineEntranceElapsed = 0f;
            panel.localScale = Vector3.one * .55f;
            Activate();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(shrineButtons[0].gameObject);
        }

        private void TickShrineEntrance()
        {
            if (shrineEntranceElapsed >= ShrineEntranceSeconds) return;
            shrineEntranceElapsed += Time.unscaledDeltaTime;
            float scale = shrineEntranceElapsed < ShrineZoomSeconds
                ? Mathf.SmoothStep(.55f, 1.06f, shrineEntranceElapsed / ShrineZoomSeconds)
                : Mathf.SmoothStep(1.06f, 1f, (shrineEntranceElapsed - ShrineZoomSeconds) /
                    (ShrineEntranceSeconds - ShrineZoomSeconds));
            panel.localScale = Vector3.one * scale;
        }

        private void RollShrineOffers(PlayerStats player, bool golden)
        {
            int available = 0;
            for (int i = 0; i < ShrineStats.Length; i++)
            {
                bool eligible = ShrineStats[i].Id switch
                {
                    SurvivorUpgradeId.Regeneration => player.RegenAmount > 0f,
                    SurvivorUpgradeId.Armor => player.Armor > 0f,
                    SurvivorUpgradeId.MagicResistance => player.MagicResistance > 0f,
                    SurvivorUpgradeId.BlessLifeSteal => player.LifeStealChance < 1f,
                    SurvivorUpgradeId.ChaosEvasion => player.EvasionChance < .95f,
                    _ => true
                };
                if (eligible) shrineCandidates[available++] = i;
            }

            for (int i = 0; i < shrineOffers.Length; i++)
            {
                int slot = Random.Range(0, available);
                int stat = shrineCandidates[slot];
                shrineCandidates[slot] = shrineCandidates[--available];
                shrineOffers[i] = (stat, golden ? Random.Range(20, 31) : Random.Range(5, 11));
            }
        }

        private void ResolveShrine(int index)
        {
            if (closing || !shrine) return;
            if (index < 0)
            {
                if (!shrine.TryResolveChargeShrine(default, 0)) return;
            }
            else
            {
                var offer = shrineOffers[index];
                if (!shrine.TryResolveChargeShrine(ShrineStats[offer.stat].Id, offer.amount)) return;
            }

            foreach (var choice in shrineButtons) choice.interactable = false;
            shrineIgnore.interactable = false;
            Close();
        }

        private void RefreshShrine()
        {
            Color accent = goldenShrine ? ShrineGold : ShrineTeal;
            shrineHeader.color=Color.clear;
            if (goldenShrine && goldBanner)
            {
                shrineHeader.color=Color.white;
                shrineHeader.sprite = goldBanner;
                shrineHeader.type = Image.Type.Sliced;
                shrineHeader.pixelsPerUnitMultiplier = 1.6f;
            }
            shrineTitle.color = Cream;
            shrineTitle.text = goldenShrine ? L("SHRINE_TITLE_GOLDEN", "Golden Charge Shrine") : L("SHRINE_TITLE_CHARGE", "Charge Shrine");
            shrineSubtitle.text = L("SHRINE_CHOOSE_STAT", "Choose a stat bonus");
            shrineIgnoreLabel.text = L("SHRINE_IGNORE", "Ignore offers");
            shrineIgnore.interactable = !closing;

            for (int i = 0; i < shrineOffers.Length; i++)
            {
                var (stat, amount) = shrineOffers[i];
                var entry = ShrineStats[stat];
                shrineButtons[i].GetComponent<ShrineOfferHover>().SetAccent(accent);
                bool danger = entry.Id == SurvivorUpgradeId.BlessCurse;
                var sprite = shrineStatIcons[entry.IconIndex];
                shrineIconViews[i].sprite = sprite;
                shrineIconViews[i].enabled = sprite != null;
                shrineButtons[i].interactable = !closing;
                shrineEdges[i].color = danger ? new Color32(255, 126, 124, 255)
                    : goldenShrine ? new Color32(186, 160, 120, 255) : new Color32(207, 235, 245, 255);
                shrineNames[i].color = danger ? ShrineDanger : Cream;
                shrineBadges[i].color = accent;
                shrineBadges[i].text = goldenShrine ? L("SHRINE_TIER_GOLDEN", "GOLDEN") : L("SHRINE_TIER_COMMON", "COMMON");
                string name = L(entry.NameKey, entry.Fallback);
                shrineNames[i].SetText("+{0:0}% " + name, amount);
                shrineDetails[i].gameObject.SetActive(danger);
                if (danger)
                {
                    float difficulty = MonsterSpawnZone.DifficultyFor(shrinePlayer) * 100f;
                    shrineDetails[i].SetText(L("SHRINE_DIFFICULTY_CHANGE", "{0:0.0}% to {1:0.0}% difficulty"),
                        difficulty, difficulty + amount);
                }
            }
        }

        private void CacheShrineIcons()
        {
            CacheIcons(Resources.LoadAll<Sprite>("ChargeShrineStatIcons16"));
            CacheIcons(Resources.LoadAll<Sprite>("ChargeShrineExtra"));
        }

        private void CacheIcons(Sprite[] icons)
        {
            foreach (var sprite in icons)
            {
                // Sprite name prefixes are the sheet's row-major cell indices.
                string name = sprite.name;
                if (name.Length < 3 || name[2] != '_') continue;
                int index = (name[0] - '0') * 10 + name[1] - '0';
                if ((uint)index < ShrineIconCount) shrineStatIcons[index] = sprite;
            }
        }

        private Sprite goldBanner;
        private readonly Image[][] rewardColumns = new Image[3][];
        private readonly Dictionary<(Material source, float size), Material> shrineShadowMaterials = new();
        private readonly List<(TMP_Text label, Material original, Material shadow)> shrineTextShadows = new();

        private void CacheShrineFrames()
        {
            foreach (var sprite in Resources.LoadAll<Sprite>("ChargeShrineFrames"))
            {
                if (sprite.name == "GoldenHeaderBanner") goldBanner = sprite;
            }
        }

        private RectTransform MakeRewardColumn(int column, string name, Vector2 position, Vector2 size)
        {
            var inset = MakeFrame(panel, name, position, size);
            var rim = inset.parent;
            var recess = rim.parent;
            rewardColumns[column] = new[]
            {
                recess.parent.GetComponent<Image>(), recess.GetComponent<Image>(),
                rim.GetComponent<Image>(), inset.GetComponent<Image>()
            };
            return inset;
        }

        private void CacheShrineTextShadows()
        {
            foreach (var label in panel.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.transform.IsChildOf(chestContent)) continue;
                Material original = label.fontSharedMaterial;
                if (!original || !label.font || !original.HasProperty("_UnderlayOffsetX")) continue;

                var key = (original, label.fontSize);
                if (!shrineShadowMaterials.TryGetValue(key, out var shadow))
                {
                    float glyphScale = label.fontSize * label.font.faceInfo.scale / label.font.faceInfo.pointSize;
                    float offset = Mathf.Clamp(2f / (glyphScale * original.GetFloat("_GradientScale")), .1f, 2f);
                    shadow = new Material(original) { name = original.name + " Charge Shrine Shadow" };
                    shadow.EnableKeyword("UNDERLAY_ON");
                    shadow.DisableKeyword("UNDERLAY_INNER");
                    shadow.SetColor("_UnderlayColor", Color.black);
                    shadow.SetFloat("_UnderlayOffsetX", offset);
                    shadow.SetFloat("_UnderlayOffsetY", -offset);
                    shadow.SetFloat("_UnderlayDilate", 0f);
                    shadow.SetFloat("_UnderlaySoftness", 0f);
                    shrineShadowMaterials.Add(key, shadow);
                }
                shrineTextShadows.Add((label, original, shadow));
            }
        }

        private void SetShrineSkin(bool active)
        {
            foreach (var column in rewardColumns)
            {
                bool center=column==rewardColumns[1];
                if(!center) StoneSettings.Trim(column[0],Finish.Ink);
                column[0].enabled=!center;
                for (int i = 1; i < column.Length; i++) column[i].enabled=false;
            }
            foreach (var entry in shrineTextShadows)
                entry.label.fontSharedMaterial = active ? entry.shadow : entry.original;
        }

        private void BuildShrine(RectTransform parent)
        {
            CacheShrineIcons();
            shrineContent = MakeRect(parent, "Charge Shrine Offers", Vector2.zero, Vector2.zero);
            OutpostArt.Stage(shrineContent, OutpostStage.Shrine, 618, 698, 0, -9);
            shrineHeader = MakeImage(shrineContent, "Charge Shrine Header", new Vector2(53, 192), new Vector2(298, 54), Ink);
            OutpostArt.Put(shrineContent,OutpostSceneArt.Shrine,-142,167,128);
            shrineTitle = MakeLabel(shrineHeader.transform, "Shrine Title", Vector2.zero, new Vector2(287, 52), 32);
            shrineTitle.enableAutoSizing = true;
            shrineTitle.fontSizeMin = 17;
            shrineTitle.fontSizeMax = 32;
            shrineTitle.alignment = TextAlignmentOptions.Center;
            shrineSubtitle = MakeLabel(shrineContent, "Direction", new Vector2(53, 146), new Vector2(288, 39), 20);
            shrineSubtitle.alignment = TextAlignmentOptions.Center;
            shrineSubtitle.color=new Color32(146,242,229,255);

            for (int i = 0; i < shrineButtons.Length; i++)
            {
                var edge = MakeImage(shrineContent, "Stat Offer " + (i + 1), new Vector2(0, 65 - i * 100),
                    new Vector2(396, 87), ShrineTeal);
                edge.enabled = false;
                var button = MakeButton(edge.transform, "Choose Stat", Vector2.zero, edge.rectTransform.sizeDelta,
                    ShrineTeal, out var label);
                var plaque = (Image)button.targetGraphic;
                StoneSettings.Trim(plaque,Finish.Glass);
                shrineEdges[i] = plaque;
                label.enabled = false;
                shrineButtons[i] = button;
                button.gameObject.AddComponent<ShrineOfferHover>();
                int choice = i;
                button.onClick.AddListener(() => ResolveShrine(choice));
                var socket = MakeImage(button.transform, "Stat Icon Socket", new Vector2(-158, 0), new Vector2(64, 64), Ink);
                socket.color=Color.clear;
                var iconView = MakeImage(socket.transform, "Stat Icon", Vector2.zero, new Vector2(48, 48), Color.white);
                iconView.preserveAspect = true;
                iconView.enabled = false;
                shrineIconViews[i] = iconView;
                var badge = MakeImage(button.transform, "Tier Badge", new Vector2(-66, 22), new Vector2(107, 25), Ink);
                badge.color=Color.clear;
                shrineBadges[i] = MakeLabel(badge.transform, "Tier", Vector2.zero, new Vector2(103, 23), 14);
                shrineBadges[i].alignment=TextAlignmentOptions.MidlineLeft;
                var stat = MakeLabel(button.transform, "Stat", new Vector2(31, -4), new Vector2(300, 34), 22);
                stat.enableAutoSizing = true;
                stat.fontSizeMin = 14;
                stat.fontSizeMax = 22;
                stat.alignment = TextAlignmentOptions.MidlineLeft;
                shrineNames[i] = stat;
                var detail = MakeLabel(button.transform, "Difficulty Preview", new Vector2(31, -28), new Vector2(300, 20), 14);
                detail.alignment = TextAlignmentOptions.MidlineLeft;
                detail.color = ShrineDanger;
                shrineDetails[i] = detail;
            }

            shrineIgnore = MakeButton(shrineContent, "Ignore Offers", new Vector2(0, -228), new Vector2(196, 46),
                new Color32(70, 41, 44, 255), out shrineIgnoreLabel);
            StoneSettings.Trim((Image)shrineIgnore.targetGraphic,Finish.Ink);
            shrineIgnore.onClick.AddListener(() => ResolveShrine(-1));
            for (int i = 0; i < shrineButtons.Length; i++)
            {
                var navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i == 0 ? shrineIgnore : shrineButtons[i - 1],
                    selectOnDown = i + 1 == shrineButtons.Length ? shrineIgnore : shrineButtons[i + 1]
                };
                shrineButtons[i].navigation = navigation;
            }
            shrineIgnore.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = shrineButtons[^1],
                selectOnDown = shrineButtons[0]
            };
            shrineContent.gameObject.SetActive(false);
        }
    }
}
