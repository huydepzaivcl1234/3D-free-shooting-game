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
        private const int ShrineChoiceCount = 3, ShrineIconCount = 12;
        private static readonly Color ShrineTeal = new Color32(67, 181, 159, 255);
        private static readonly Color ShrineGold = new Color32(250, 195, 90, 255);
        private static readonly Color ShrineDanger = new Color32(255, 119, 103, 255);

        private readonly struct ShrineStat
        {
            internal readonly SurvivorUpgradeId Id;
            internal readonly string NameKey, Fallback;
            internal readonly int IconIndex;

            internal ShrineStat(SurvivorUpgradeId id, string nameKey, string fallback, int iconIndex = -1)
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
            new(SurvivorUpgradeId.BlessProjectileSpeed, "DRAFT_BUILD_PROJECTILE_SPEED", "Projectile Speed"),
            new(SurvivorUpgradeId.ChaosSize, "DRAFT_TOTAL_WEAPON_SIZE", "Weapon Size"),
            new(SurvivorUpgradeId.MaxHealth, "SHRINE_STAT_MAX_HP", "Max HP", 4),
            new(SurvivorUpgradeId.Regeneration, "PLAYER_STATS_REGEN_SPEED", "HP Regen", 5),
            new(SurvivorUpgradeId.Armor, "PLAYER_STATS_ARMOR", "Armor", 6),
            new(SurvivorUpgradeId.MagicResistance, "PLAYER_STATS_MAGIC_RESISTANCE", "Magic Resistance"),
            new(SurvivorUpgradeId.ChaosEvasion, "DRAFT_TOTAL_EVASION", "Evasion"),
            new(SurvivorUpgradeId.BlessLifeSteal, "DRAFT_STAT_BlessLifeSteal", "Life Steal"),
            new(SurvivorUpgradeId.BlessSpeed, "PLAYER_STATS_MOVEMENT_SPEED", "Movement Speed", 7),
            new(SurvivorUpgradeId.BlessLuck, "DRAFT_STAT_BlessLuck", "Luck", 10),
            new(SurvivorUpgradeId.BlessCurse, "DRAFT_TOTAL_DIFFICULTY", "Difficulty"),
            new(SurvivorUpgradeId.AttackRange, "DRAFT_BUILD_ATTACK_RANGE", "Attack Range"),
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
            PaintShrineFrame(shrineHeader, goldenShrine ? ShrineFrame.Golden : ShrineFrame.Charge, 1.6f,
                Color.Lerp(Ink, accent, .28f));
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
                var sprite = entry.IconIndex >= 0 ? shrineStatIcons[entry.IconIndex] : null;
                shrineIconViews[i].sprite = sprite;
                shrineIconViews[i].enabled = sprite != null;
                shrineButtons[i].interactable = !closing;
                shrineEdges[i].color = shrineEdges[i].sprite
                    ? Color.Lerp(Color.white, danger ? ShrineDanger : accent, danger ? .36f : .16f)
                    : danger ? ShrineDanger : accent;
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
            foreach (var sprite in Resources.LoadAll<Sprite>("ChargeShrineStatIcons16"))
            {
                // Sprite name prefixes are the sheet's row-major cell indices.
                string name = sprite.name;
                if (name.Length < 3 || name[2] != '_') continue;
                int index = (name[0] - '0') * 10 + name[1] - '0';
                if ((uint)index < ShrineIconCount) shrineStatIcons[index] = sprite;
            }
        }

        private enum ShrineFrame { Outer, Charge, Golden, Option, Socket, Crimson }

        private readonly Sprite[] shrineFrames = new Sprite[6];
        private readonly Image[][] rewardColumns = new Image[3][];
        private readonly Dictionary<(Material source, float size), Material> shrineShadowMaterials = new();
        private readonly List<(TMP_Text label, Material original, Material shadow)> shrineTextShadows = new();

        private void CacheShrineFrames()
        {
            foreach (var sprite in Resources.LoadAll<Sprite>("ChargeShrineFrames"))
            {
                int index = sprite.name switch
                {
                    "OuterPanelFrame" => (int)ShrineFrame.Outer,
                    "ChargeHeaderBanner" => (int)ShrineFrame.Charge,
                    "GoldenHeaderBanner" => (int)ShrineFrame.Golden,
                    "OptionPlaqueFrame" => (int)ShrineFrame.Option,
                    "RecessedSocketFrame" => (int)ShrineFrame.Socket,
                    "CrimsonButtonFrame" => (int)ShrineFrame.Crimson,
                    _ => -1
                };
                if (index >= 0) shrineFrames[index] = sprite;
            }
        }

        private void PaintShrineFrame(Image image, ShrineFrame frame, float borderScale, Color fallback, bool active = true)
        {
            image.sprite = active ? shrineFrames[(int)frame] : null;
            image.type = image.sprite ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = borderScale;
            image.color = image.sprite ? Color.white : fallback;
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
                PaintShrineFrame(column[0], ShrineFrame.Outer, 1.9f, FrameEdge, active);
                for (int i = 1; i < column.Length; i++) column[i].enabled = !column[0].sprite;
            }
            foreach (var slot in weapons) SetSocket(slot);
            foreach (var slot in abilities) SetSocket(slot);
            foreach (var entry in shrineTextShadows)
                entry.label.fontSharedMaterial = active ? entry.shadow : entry.original;

            void SetSocket(InventorySlot slot)
            {
                PaintShrineFrame(slot.frame, ShrineFrame.Socket, 2.5f, FrameEdge, active);
                slot.inset.enabled = !slot.frame.sprite;
            }
        }

        private void BuildShrine(RectTransform parent)
        {
            CacheShrineIcons();
            shrineContent = MakeRect(parent, "Charge Shrine Offers", Vector2.zero, Vector2.zero);
            shrineHeader = MakeImage(shrineContent, "Charge Shrine Header", new Vector2(0, 263), new Vector2(564, 54), Ink);
            shrineTitle = MakeLabel(shrineHeader.transform, "Shrine Title", new Vector2(9, 0), new Vector2(522, 42), 26);
            shrineTitle.alignment = TextAlignmentOptions.MidlineLeft;
            shrineSubtitle = MakeLabel(shrineContent, "Direction", new Vector2(0, 207), new Vector2(522, 34), 20);
            shrineSubtitle.alignment = TextAlignmentOptions.MidlineLeft;

            for (int i = 0; i < shrineButtons.Length; i++)
            {
                var edge = MakeImage(shrineContent, "Stat Offer " + (i + 1), new Vector2(0, 130 - i * 111),
                    new Vector2(524, 92), ShrineTeal);
                edge.enabled = false;
                var button = MakeButton(edge.transform, "Choose Stat", Vector2.zero, edge.rectTransform.sizeDelta,
                    ShrineTeal, out var label);
                var plaque = (Image)button.targetGraphic;
                PaintShrineFrame(plaque, ShrineFrame.Option, 1.65f, ShrineTeal);
                shrineEdges[i] = plaque;
                label.enabled = false;
                shrineButtons[i] = button;
                button.gameObject.AddComponent<ShrineOfferHover>();
                int choice = i;
                button.onClick.AddListener(() => ResolveShrine(choice));
                var socket = MakeImage(button.transform, "Stat Icon Socket", new Vector2(-215, 0), new Vector2(44, 44), Ink);
                PaintShrineFrame(socket, ShrineFrame.Socket, 2.5f, Ink);
                var iconView = MakeImage(socket.transform, "Stat Icon", Vector2.zero, new Vector2(32, 32), Color.white);
                iconView.preserveAspect = true;
                iconView.enabled = false;
                shrineIconViews[i] = iconView;
                var badge = MakeImage(button.transform, "Tier Badge", new Vector2(-113, 24), new Vector2(107, 25), Ink);
                shrineBadges[i] = MakeLabel(badge.transform, "Tier", Vector2.zero, new Vector2(103, 23), 14);
                var stat = MakeLabel(button.transform, "Stat", new Vector2(41, -5), new Vector2(414, 36), 24);
                stat.alignment = TextAlignmentOptions.MidlineLeft;
                shrineNames[i] = stat;
                var detail = MakeLabel(button.transform, "Difficulty Preview", new Vector2(41, -29), new Vector2(414, 20), 14);
                detail.alignment = TextAlignmentOptions.MidlineLeft;
                detail.color = ShrineDanger;
                shrineDetails[i] = detail;
            }

            shrineIgnore = MakeButton(shrineContent, "Ignore Offers", new Vector2(0, -220), new Vector2(524, 47),
                new Color32(70, 41, 44, 255), out shrineIgnoreLabel);
            PaintShrineFrame((Image)shrineIgnore.targetGraphic, ShrineFrame.Crimson, 1.9f, new Color32(70, 41, 44, 255));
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
