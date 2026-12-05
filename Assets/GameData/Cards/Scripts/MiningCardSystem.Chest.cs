using GameData.Player.Script;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

namespace MiningSimulator.Ores
{
    public sealed partial class MiningCardSystem
    {
        private readonly List<SurvivorUpgradeData.Offer> chestOffers = new(3);
        private readonly List<SurvivorUpgradeData.Offer> chestReroll = new(3);
        private bool chestBanishMode;
        private RectTransform chestActions;
        private Button chestSkip, chestBanish;
        private TMP_Text chestBanishLabel;
        private bool IsChestChoice => choiceOpen && currentUpgrade?.chestReveal == true;

        internal bool QueueRewardLootDraft(SurvivorDailyLoot host, float multiplier)
        {
            if (!CanCollect || choiceOpen || !host || !data || data.abilityCard == null ||
                !data.survivorUpgrades || !choicePanel || !data.survivorUpgrades.HasEligible(player, true)) return false;
            var rolled = new List<SurvivorUpgradeData.Offer>(3);
            data.survivorUpgrades.RollInto(player, rolled, 3, multiplier, banned: host.ChestBanishes);
            if (rolled.Count == 0) return false;

            upgradeQueue.Add(new QueuedUpgrade
            {
                tier = data.abilityCard, rarityMultiplier = multiplier, rolled = rolled,
                lootDraft = true, chestReveal = true
            });
            RefreshQueueHud();
            return true;
        }

        private void BuildChestActions()
        {
            if (chestActions || !choicePanel) return;
            chestActions = Box(choicePanel, "Chest actions", new Vector2(.5f, 0), new Vector2(.5f, 0), Color.clear);
            chestActions.GetComponent<Image>().raycastTarget = false;
            chestActions.anchoredPosition = new Vector2(0, 42);
            chestActions.sizeDelta = new Vector2(420, 46);
            chestSkip = Make("Skip chest", -108, "Bỏ qua", "SKIP", out _);
            chestBanish = Make("Banish chest reward", 108, "Loại bỏ", "BANISH", out chestBanishLabel);
            chestSkip.onClick.AddListener(SkipChest);
            chestBanish.onClick.AddListener(ToggleChestBanish);
            chestActions.gameObject.SetActive(false);

            Button Make(string name, float x, string vi, string en, out TMP_Text label)
            {
                var rect = Box(chestActions, name, Vector2.one * .5f, Vector2.one * .5f, Hex("442D26"));
                rect.sizeDelta = new Vector2(184, 44);
                rect.anchoredPosition = Vector2.right * x;
                var image = rect.GetComponent<Image>();
                image.raycastTarget = true;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                label = Label(rect, "Action", MiningLocalization.Text(en, vi), 0, 0, 184, 44, 17, Color.white);
                label.alignment = TextAlignmentOptions.Center;
                return button;
            }
        }

        private void SetChestActions(bool show)
        {
            chestBanishMode = false;
            if (!chestActions) return;
            chestActions.gameObject.SetActive(show);
            if (show)
            {
                chestActions.SetAsLastSibling();
                chestBanishLabel.SetText(MiningLocalization.Text("BANISH", "LOẠI BỎ"));
            }
        }

        private void SkipChest()
        {
            if (IsChestChoice && (!draftReveal || !draftReveal.Busy)) CompleteQueuedChoice();
        }

        private void ToggleChestBanish()
        {
            if (!IsChestChoice || (draftReveal && draftReveal.Busy)) return;
            chestBanishMode = !chestBanishMode;
            chestBanishLabel.SetText(chestBanishMode
                ? MiningLocalization.Text("SELECT A CARD", "CHỌN THẺ")
                : MiningLocalization.Text("BANISH", "LOẠI BỎ"));
        }

        private bool TryBanishChestCard(int index)
        {
            if (!chestBanishMode || !IsChestChoice || !lootDraftOwner) return false;
            lootDraftOwner.BanishChestAbility(offers[index].id);
            CompleteQueuedChoice();
            return true;
        }
    }
}
