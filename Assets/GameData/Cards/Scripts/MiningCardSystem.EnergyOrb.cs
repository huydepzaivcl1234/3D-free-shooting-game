using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using GameData.Player.Script;

namespace MiningSimulator.Ores
{
    public sealed partial class MiningCardSystem
    {
        private readonly List<SurvivorUpgradeData.Offer> orbOffers = new(3);
        private readonly SurvivorUpgradeId[] orbCandidates = new SurvivorUpgradeId[15];
        private bool orbChoice, orbBanishMode, orbHiddenClose, orbHiddenLater;
        private RectTransform orbActions;
        private DraftRevealAnimator draftReveal;

        private void InitializeDraftReveal()
        {
            if (draftReveal || !panelView || !panelView.cardsRoot) return;
            var animator = GetComponent<DraftRevealAnimator>();
            if (!animator) animator = gameObject.AddComponent<DraftRevealAnimator>();
            if (animator.Initialize(this, panelView)) draftReveal = animator;
        }

        internal void PlayDraftHover() => panelAudio?.PlayCardHoverSfx();
        private Button orbReroll, orbBanish;
        private TMP_Text orbRerollText, orbBanishText, orbSkipText;
        private EnergyOrbWeaponData OrbWeapon => player && player.CoreData ? player.CoreData.energyOrb : null;
        private static string OrbText(string key, string fallback) => MiningLocalization.TextKey(key, fallback);

        private void OpenOrbDraft()
        {
            if (!OrbWeapon || player.PendingOrbDrafts <= 0 || !CanCollect ||
                !data || data.tiers == null || data.tiers.Length == 0 || !choicePanel) return;
            InitializeDraftReveal();
            RollOrbDraft();
            if (orbOffers.Count == 0)
            {
                player.ResolveOrbDraft(default, false, false);
                return;
            }
            orbChoice = true;
            draftReveal?.SuspendLegacy();
            if (!BeginChoice(data.tiers[0]))
            {
                draftReveal?.End();
                orbChoice = false;
                return;
            }
            RevealOffers();
        }

        private readonly SurvivorUpgradeId[] weaponStats = new SurvivorUpgradeId[6];
        private void RollOrbDraft(bool reroll = false)
        {
            int count = 0;
            AddCandidate(SurvivorUpgradeId.OrbRank);
            AddCandidate(SurvivorUpgradeId.AuraRank);
            AddCandidate(SurvivorUpgradeId.RapierRank);
            AddCandidate(SurvivorUpgradeId.RocketRank);
            if (player.CoreData.blessings != null)
                foreach (var blessing in player.CoreData.blessings)
                    if (blessing) AddCandidate(blessing.stat);

            if (reroll)
            {
                int fresh = 0;
                for (int i = 0; i < count; i++)
                {
                    var candidate = orbCandidates[i];
                    if (WasInOrbDraft(candidate)) continue;
                    (orbCandidates[fresh], orbCandidates[i]) = (orbCandidates[i], orbCandidates[fresh]);
                    fresh++;
                }
                if (fresh >= 3) count = fresh;
            }

            orbOffers.Clear();
            for (int i = 0; i < Mathf.Min(3, count); i++)
            {
                int swap = Random.Range(i, count);
                (orbCandidates[i], orbCandidates[swap]) = (orbCandidates[swap], orbCandidates[i]);
                orbOffers.Add(RollLoadoutOffer(orbCandidates[i], DraftRarity.Roll(player.LuckBonus, Random.value)));
            }

            void AddCandidate(SurvivorUpgradeId id)
            {
                if (count < orbCandidates.Length && player.CanDraftLoadout(id) &&
                    System.Array.IndexOf(orbCandidates, id, 0, count) < 0) orbCandidates[count++] = id;
            }
        }

        private bool WasInOrbDraft(SurvivorUpgradeId item)
        {
            foreach (var offer in orbOffers)
                if (offer.item == item) return true;
            return false;
        }

        private SurvivorUpgradeData.Offer RollLoadoutOffer(SurvivorUpgradeId item, int rarity)
        {
            var offer = new SurvivorUpgradeData.Offer { item = item, rarity = rarity };
            if (BlessingData.IsBlessing(item))
            {
                offer.id = item;
                if (item == SurvivorUpgradeId.BlessChaos) return offer;
                var blessing = player.FindBlessing(item);
                offer.amount = (blessing ? blessing.amount : 1f) * DraftRarity.Multiplier(rarity);
                if (offer.id == SurvivorUpgradeId.BlessQuantity) offer.amount = Mathf.RoundToInt(offer.amount);
                return offer;
            }
            int count = 0;
            if (item == SurvivorUpgradeId.AuraRank)
            {
                if (player.CoreData.aura.damagePerUpgrade > 0f) weaponStats[count++] = SurvivorUpgradeId.AuraDamage;
                if (player.CoreData.aura.sizePerUpgrade > 0f) weaponStats[count++] = SurvivorUpgradeId.AuraSize;
            }
            else if (item == SurvivorUpgradeId.RapierRank)
            {
                for (var stat = SurvivorUpgradeId.RapierDamage; stat <= SurvivorUpgradeId.RapierAttackSpeed; stat++)
                    if (player.CoreData.magicRapier.Gain(stat, 0) > 0f) weaponStats[count++] = stat;
            }
            else if (item == SurvivorUpgradeId.RocketRank)
            {
                for (var stat = SurvivorUpgradeId.RocketDamage; stat <= SurvivorUpgradeId.RocketCritDamage; stat++)
                    if (player.CoreData.rocket.Gain(stat, 0) > 0f) weaponStats[count++] = stat;
            }
            else
            {
                for (int i = 0; i < EnergyOrbWeaponData.StatCount; i++)
                {
                    var stat = SurvivorUpgradeId.OrbDamage + i;
                    if (!player.OrbBanned(stat) && OrbWeapon.Gain(stat, 0) > 0f) weaponStats[count++] = stat;
                }
                // A weapon with every gain disabled may still be equipped.
            }
            int lines = Mathf.Min(count, rarity == 0 ? 1 : rarity == 4 && Random.value < .5f ? 3 : 2);
            for (int i = 0; i < lines; i++)
            {
                int swap = Random.Range(i, count);
                (weaponStats[i], weaponStats[swap]) = (weaponStats[swap], weaponStats[i]);
                var stat = weaponStats[i];
                float amount = item == SurvivorUpgradeId.AuraRank
                    ? DraftRarity.Multiplier(rarity) * (stat == SurvivorUpgradeId.AuraDamage
                        ? player.CoreData.aura.damagePerUpgrade : player.CoreData.aura.sizePerUpgrade)
                    : item == SurvivorUpgradeId.RapierRank ? player.CoreData.magicRapier.Gain(stat, rarity)
                    : item == SurvivorUpgradeId.RocketRank ? player.CoreData.rocket.Gain(stat, rarity) : OrbWeapon.Gain(stat, rarity);
                if (i == 0) { offer.id = stat; offer.amount = amount; }
                else if (i == 1) { offer.secondStat = stat; offer.secondAmount = amount; }
                else { offer.thirdStat = stat; offer.thirdAmount = amount; }
            }
            return offer;
        }

        private string DraftItemName(SurvivorUpgradeId item) => item switch
        {
            SurvivorUpgradeId.OrbRank => EnergyOrbWeaponData.Name,
            SurvivorUpgradeId.AuraRank => OrbText("DRAFT_AURA", "Aura"),
            SurvivorUpgradeId.RapierRank => MagicRapierWeaponData.DisplayName,
            SurvivorUpgradeId.RocketRank => RocketWeaponData.DisplayName,
            SurvivorUpgradeId.Count => OrbText("ENERGY_ORB_GOLD", "Gold reward"),
            _ => player.FindBlessing(item)?.DisplayName ?? item.ToString()
        };

        private Sprite DraftIcon(SurvivorUpgradeId item) => item switch
        {
            SurvivorUpgradeId.Count => SurvivorHudIcons.Load("Gold"),
            SurvivorUpgradeId.OrbRank => OrbWeapon.icon,
            SurvivorUpgradeId.AuraRank => player.CoreData.aura.icon,
            SurvivorUpgradeId.RapierRank => player.CoreData.magicRapier.icon,
            SurvivorUpgradeId.RocketRank => player.CoreData.rocket.icon,
            _ => player.FindBlessing(item)?.icon
        };

        private bool FinishOrbDraft(SurvivorUpgradeData.Offer offer, bool take, bool banish = false)
        {
            if (!orbChoice || !IsChoosing || !player.ResolveOrbDraft(offer, take, banish)) return false;
            orbOffers.Clear();
            offers = orbOffers;
            ClosePending();
            return true;
        }

        private void RerollOrbDraft()
        {
            if (!orbChoice || pickFeedback != null || (draftReveal && draftReveal.Busy) || !player.SpendOrbReroll()) return;
            orbBanishMode = false;
            if (draftReveal) draftReveal.Reroll();
            else CompleteDraftReroll();
        }

        internal void CompleteDraftReroll()
        {
            if (!orbChoice) { CompleteAbilityReroll(); return; }
            RollOrbDraft(reroll: true);
            if (panelView) RefreshOrbCards();
            else RefreshPresentation();
            RevealOffers();
        }

        private void ToggleOrbBanish()
        {
            if (!orbChoice || pickFeedback != null || (draftReveal && draftReveal.Busy) || player.OrbBanishes <= 0) return;
            orbBanishMode = !orbBanishMode;
            RefreshOrbCards();
        }

        private void SkipOrbDraft()
        {
            if (pickFeedback == null && (!draftReveal || !draftReveal.Busy)) FinishOrbDraft(default, false);
        }

        private void RefreshOrbActions()
        {
            if (!orbChoice)
            {
                if (orbActions) orbActions.gameObject.SetActive(false);
                if (panelView && orbHiddenClose && panelView.close) panelView.close.gameObject.SetActive(true);
                if (panelView && orbHiddenLater && panelView.later) panelView.later.gameObject.SetActive(true);
                orbHiddenClose = orbHiddenLater = false;
                return;
            }
            if (panelView && panelView.close && panelView.close.gameObject.activeSelf)
            { panelView.close.gameObject.SetActive(false); orbHiddenClose = true; }
            if (panelView && panelView.later && panelView.later.gameObject.activeSelf)
            { panelView.later.gameObject.SetActive(false); orbHiddenLater = true; }
            if (!orbActions)
            {
                orbActions = Box(rustLayout ? rustLayout.DraftRoot : choicePanel, "Energy Orb draft actions", Vector2.zero, Vector2.one, Color.clear);
                orbActions.anchorMin = orbActions.anchorMax = new Vector2(1f, 0f);
                orbActions.pivot = new Vector2(1f, 0f);
                orbActions.anchoredPosition = rustLayout ? new Vector2(-64f, 41f) : new Vector2(-64f, 36f);
                orbActions.sizeDelta = new Vector2(584f, 42f);
                orbActions.GetComponent<Image>().raycastTarget = false;
                orbReroll = MakeButton("Orb reroll", 0f, RerollOrbDraft, out orbRerollText);
                orbBanish = MakeButton("Orb banish", 200f, ToggleOrbBanish, out orbBanishText);
                MakeButton("Orb skip", 400f, SkipOrbDraft, out orbSkipText);
            }
            orbActions.SetAsLastSibling();
            orbActions.gameObject.SetActive(true);
            bool canUpgrade = orbOffers.Count > 0;
            orbReroll.interactable = canUpgrade && player.OrbRerolls > 0;
            orbBanish.interactable = canUpgrade && player.OrbBanishes > 0;
            orbRerollText.SetText(OrbText("ENERGY_ORB_REROLL", "Reroll ({0})"), player.OrbRerolls);
            orbBanishText.SetText(orbBanishMode ? OrbText("ENERGY_ORB_BANISH_PICK", "Select stat") :
                OrbText("ENERGY_ORB_BANISH", "Banish ({0})"), player.OrbBanishes);
            orbSkipText.text = OrbText("ENERGY_ORB_SKIP", "Skip");

            Button MakeButton(string name, float x, UnityEngine.Events.UnityAction callback, out TMP_Text label)
            {
                var rect = Box(orbActions, name, Vector2.zero, Vector2.one, Hex("315363"));
                Pixel(rect, x, 0f, 184f, rustLayout ? 36f : 42f);
                var image = rect.GetComponent<Image>();
                image.raycastTarget = true;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                StoneSettings.RewardButton(button, destructive: name == "Orb banish");
                if(rustLayout && name=="Orb reroll")image.color=new Color32(112,238,229,255);
                button.onClick.AddListener(callback);
                label = Label(rect, "Label", "", 0, 0, 184, rustLayout ? 36 : 42, 17, StoneSettings.Ink);
                label.alignment = TextAlignmentOptions.Center;
                return button;
            }
        }

        private string OrbDetail(SurvivorUpgradeData.Offer offer)
        {
            if (offer.item == SurvivorUpgradeId.Count)
                return string.Format(OrbText("ENERGY_ORB_GOLD_DETAIL", "+{0} Gold"), MiningMoneyFormatter.Format(offer.amount));
            if (offer.item == SurvivorUpgradeId.BlessChaos)
                return OrbText("CHAOS_BLESS_PREVIEW", "+1 Random Stat");
            if (offer.amount <= 0f) return OrbText("DRAFT_NO_STAT_BONUS", "No stat bonus");
            string first = Line(offer.id, offer.amount);
            if (offer.secondAmount > 0) first += "\n" + Line(offer.secondStat, offer.secondAmount);
            if (offer.thirdAmount > 0) first += "\n" + Line(offer.thirdStat, offer.thirdAmount);
            return first;

            string Line(SurvivorUpgradeId id, float amount)
            {
                string name = EnergyOrbWeaponData.IsStat(id) ? EnergyOrbWeaponData.StatName(id) : OrbText("DRAFT_STAT_" + id, id.ToString());
                bool percent = EnergyOrbWeaponData.IsPercent(id) || MagicRapierWeaponData.IsPercent(id) || id is SurvivorUpgradeId.RocketSpeed or SurvivorUpgradeId.RocketSize or SurvivorUpgradeId.RocketCritChance or SurvivorUpgradeId.RocketCritDamage || BlessingData.IsBlessing(id) && id != SurvivorUpgradeId.BlessQuantity ||
                    id == SurvivorUpgradeId.MaxHealth;
                string display = percent ? GameplayNumberFormatter.Format(amount) : GameplayNumberFormatter.FormatCompact(amount);
                return string.Format(OrbText("ENERGY_ORB_STAT_DETAIL", "{0} +{1}{2}"),
                    name, display, percent ? "%" : id == SurvivorUpgradeId.AuraSize ? " m" : "");
            }
        }
    }
}
