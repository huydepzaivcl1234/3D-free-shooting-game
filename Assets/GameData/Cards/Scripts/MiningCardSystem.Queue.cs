using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using GameData.Player.Script;
namespace MiningSimulator.Ores
{
    public sealed partial class MiningCardSystem
    {
        private const int AbilityDraftRerolls = 3;
        private bool IsAbilityDraft => currentUpgrade != null && data && currentUpgrade.tier == data.abilityCard && data.survivorUpgrades;

        private sealed class QueuedUpgrade
        {
            public MiningCardData.Tier tier;
            public float rarityMultiplier;
            public bool lootDraft, chestReveal;
            public int rerollsUsed;
            public List<SurvivorUpgradeData.Offer> rolled;
        }
        [System.Serializable]
        public sealed class SavedQueuedUpgrade
        {
            public bool ability, chestReveal;
            public bool lootDraft;
            public float rarityMultiplier;
            public int rerollsUsed;
            public List<SurvivorUpgradeData.Offer> rolled;
        }

        internal List<SavedQueuedUpgrade> CaptureRuntimeQueue()
        {
            var saved = new List<SavedQueuedUpgrade>(upgradeQueue.Count);
            if (!data) return saved;
            foreach (var entry in upgradeQueue)
                saved.Add(new SavedQueuedUpgrade
                {
                    ability = entry.tier == data.abilityCard,
                    lootDraft = entry.lootDraft,
                    rerollsUsed = entry.rerollsUsed,
                    chestReveal = entry.chestReveal,
                    rarityMultiplier = entry.rarityMultiplier,
                    rolled = entry.rolled == null ? null : new List<SurvivorUpgradeData.Offer>(entry.rolled)
                });
            return saved;
        }

        internal void RestoreRuntimeQueue(List<SavedQueuedUpgrade> saved)
        {
            if (saved == null || !data || data.tiers == null || data.tiers.Length == 0) return;
            upgradeQueue.Clear();
            foreach (var entry in saved)
            {
                if (entry == null || (data.survivorUpgrades && !entry.ability)) continue;
                var tier = entry.ability ? data.abilityCard : data.tiers[0];
                if (tier == null) continue;
                upgradeQueue.Add(new QueuedUpgrade
                {
                    tier = tier,
                    lootDraft = entry.lootDraft,
                    rerollsUsed = Mathf.Clamp(entry.rerollsUsed, 0, AbilityDraftRerolls),
                    chestReveal = entry.chestReveal,
                    rarityMultiplier = float.IsFinite(entry.rarityMultiplier) && entry.rarityMultiplier > 0
                        ? entry.rarityMultiplier : 1f,
                    rolled = RestoreAbilityOffers(entry.rolled)
                });
            }
            RefreshQueueHud();
        }

        private List<SurvivorUpgradeData.Offer> RestoreAbilityOffers(List<SurvivorUpgradeData.Offer> saved)
        {
            if (saved == null || saved.Count == 0) return null;
            if (data.survivorUpgrades)
                saved.RemoveAll(offer => data.survivorUpgrades.Find(offer.id) is not { Ability: true, Retired: false });
            return saved.Count > 0 ? saved : null;
        }

        private readonly List<QueuedUpgrade> upgradeQueue=new(16);
        private QueuedUpgrade currentUpgrade;
        private bool choiceOpen;
        private RectTransform queueHud;
        private Button statQueueButton,abilityQueueButton;
        private int shownStats=-1,shownAbilities=-1;
        private List<SurvivorUpgradeData.Offer> pendingAbilityReroll;
        public int PendingStatUpgrades=>PendingCount(false);
        public int PendingAbilityUpgrades=>PendingCount(true);
        internal bool CanOpenStoredAbility => data && data.survivorUpgrades && !choiceOpen && CanCollect &&
            PendingAbilityUpgrades > 0;
        private int PendingCount(bool ability){int count=0;foreach(var q in upgradeQueue)if((q.tier==data.abilityCard)==ability)count++;return count;}
        public bool Collect(MiningCardData.Tier tier,float rarityMultiplier=1f)
        {
            return (CanCollect || choiceOpen) && Enqueue(tier, rarityMultiplier);
        }

        private bool Enqueue(MiningCardData.Tier tier, float rarityMultiplier, bool lootDraft = false)
        {
            if (!data || tier == null || data.tiers == null || data.tiers.Length == 0 ||
                (tier != data.tiers[0] && tier != data.abilityCard)) return false;
            if(data.survivorUpgrades&&!data.survivorUpgrades.HasEligible(player,tier==data.abilityCard))return false;
            upgradeQueue.Add(new QueuedUpgrade { tier = tier, rarityMultiplier = rarityMultiplier, lootDraft = lootDraft });
            RefreshQueueHud();
            return true;
        }
        private SurvivorDailyLoot lootDraftOwner;
        private Button lootRerollButton;
        private TMPro.TMP_Text lootRerollLabel;

        internal bool OpenShrineDraft(bool golden)
        {
            if (!CanCollect || choiceOpen || !data || !data.survivorUpgrades || data.tiers?.Length is not > 0)
                return false;
            var roll = data.survivorUpgrades.Roll(player, rarityMultiplier: golden ? 1000f : 1f);
            if (roll.Count == 0) return false;
            var request = new QueuedUpgrade { tier = data.abilityCard, rarityMultiplier = 1f, rolled = roll };
            upgradeQueue.Add(request);
            RefreshQueueHud();
            return OpenQueuedRequest(request);
        }

        internal bool QueueLootDraft(float rarityMultiplier) =>
            CanCollect && !choiceOpen && data && data.survivorUpgrades &&
            Enqueue(data.abilityCard, rarityMultiplier, lootDraft: true);

        private void RefreshLootReroll()
        {
            if (!IsAbilityDraft)
            {
                if (lootRerollButton) lootRerollButton.gameObject.SetActive(false);
                return;
            }
            if (IsChestChoice && !lootDraftOwner) lootDraftOwner = FindAnyObjectByType<SurvivorDailyLoot>();
            if (!lootRerollButton && rustLayout)
            {
                lootRerollButton = rustLayout.BuildReroll(out lootRerollLabel);
                lootRerollButton.onClick.AddListener(RerollLootDraft);
            }
            if (!lootRerollButton)
            {
                var rect = Box(choicePanel, "Lootbox reroll", Vector2.zero, Vector2.one, Hex("305260"));
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
                rect.pivot = new Vector2(.5f, 0);
                rect.sizeDelta = new Vector2(186, 42);
                rect.anchoredPosition = new Vector2(165, 22);
                var image = rect.GetComponent<Image>();
                image.raycastTarget = true;
                lootRerollButton = rect.gameObject.AddComponent<Button>();
                lootRerollButton.targetGraphic = image;
                lootRerollButton.onClick.AddListener(RerollLootDraft);
                lootRerollLabel = Label(rect, "Label", "", 0, 0, 186, 42, 17, Hex("F5E0AB"));
                lootRerollLabel.alignment = TMPro.TextAlignmentOptions.Center;
            }
            int remaining = AbilityDraftRerolls - currentUpgrade.rerollsUsed;
            lootRerollButton.transform.SetAsLastSibling();
            lootRerollButton.gameObject.SetActive(true);
            lootRerollButton.interactable = remaining > 0;
            lootRerollLabel.SetText(CardText("LOOTBOX_REROLL", "REROLL ({0})"), remaining);
        }

        private void RerollLootDraft()
        {
            if (!choiceOpen || pickFeedback != null || !IsAbilityDraft ||
                currentUpgrade.rerollsUsed >= AbilityDraftRerolls || (draftReveal && draftReveal.Busy)) return;
            List<SurvivorUpgradeData.Offer> roll;
            if (IsChestChoice)
            {
                roll = offers == chestReroll ? chestOffers : chestReroll;
                data.survivorUpgrades.RollInto(player, roll, 3, currentUpgrade.rarityMultiplier,
                    banned: lootDraftOwner ? lootDraftOwner.ChestBanishes : null);
            }
            else roll = data.survivorUpgrades.Roll(player, 3, currentUpgrade.rarityMultiplier);
            if (roll.Count == 0) return;
            currentUpgrade.rerollsUsed++;
            lootRerollButton.interactable = false;
            pendingAbilityReroll = currentUpgrade.rolled = roll;
            if (draftReveal) draftReveal.Reroll();
            else CompleteAbilityReroll();
        }

        private void CompleteAbilityReroll()
        {
            if (pendingAbilityReroll == null || !choiceOpen) return;
            offers = pendingAbilityReroll;
            pendingAbilityReroll = null;
            RefreshPresentation();
            RefreshLootReroll();
            RevealOffers();
            MonsterSpawnZone.CaptureWorldsIfDue(force: true);
        }

        public bool OpenQueued(bool ability)
        {
            if (!data || (!choiceOpen && !CanCollect)) return false;
            foreach(var q in upgradeQueue)if((q.tier==data.abilityCard)==ability)return OpenQueuedRequest(q);
            return false;
        }
        private bool OpenQueuedRequest(QueuedUpgrade request)
        {
            currentUpgrade=request;
            bool ability = request.tier == data.abilityCard;
            if (ability)
            {
                InitializeDraftReveal();
                draftReveal?.SuspendLegacy();
            }
            if(request.rolled==null){
                if(!BeginChoice(request.tier,request.rarityMultiplier))
                {
                    if (ability) draftReveal?.End();
                    currentUpgrade=null;
                    return false;
                }
                request.rolled=offers;
            }else{
                if (ability && data.survivorUpgrades && request.rolled.Count < 3)
                {
                    // A draft saved by an older build can contain only two offers. Keep the shown cards and reroll count.
                    if (request.chestReveal && !lootDraftOwner) lootDraftOwner = FindAnyObjectByType<SurvivorDailyLoot>();
                    data.survivorUpgrades.FillMissingOffers(player, request.rolled, 3, request.rarityMultiplier,
                        request.chestReveal && lootDraftOwner ? lootDraftOwner.ChestBanishes : null);
                }
                offers=request.rolled;pending=request.tier;abilityChoice=request.tier==data.abilityCard;blueChoice=false;
                title.text=abilityChoice?"CHOOSE AN ABILITY":"CHOOSE AN UPGRADE";
                for(int i=0;i<choices.Length;i++){bool shown=i<offers.Count&&i<3;choices[i].gameObject.SetActive(shown);choices[i].interactable=shown;}
                RefreshPresentation();
                if(!pauseOwned){previousTimeScale=Time.timeScale;previousCursor=Cursor.lockState;previousCursorVisible=Cursor.visible;previousAudioPause=AudioListener.pause;pauseOwned=true;if(controller){controllerWasEnabled=controller.enabled;controller.enabled=false;}}
                choiceOpen=true;if(!coordinator&&!CoopRoom.Playing)Time.timeScale=0;AudioListener.pause=true;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
                if(coordinator)coordinator.OpenPanel(choicePanel);else choicePanel.gameObject.SetActive(true);
            }
            RefreshLootReroll();
            PanelAudio(true);
            SetChestActions(request.chestReveal);
            RevealOffers();
            return true;
        }
        private void CompleteQueuedChoice()
        {
            bool lootDraft = currentUpgrade?.lootDraft == true;
            if(currentUpgrade!=null)upgradeQueue.Remove(currentUpgrade);
            currentUpgrade=null;pending=null;offers=new();blueChoice=false;
            RefreshLootReroll();
            if (lootDraft) MonsterSpawnZone.CaptureWorldsIfDue(force: true);
            RefreshQueueHud();
            while (upgradeQueue.Count > 0)
            {
                var next = upgradeQueue[0];
                if (OpenQueuedRequest(next)) return;
                upgradeQueue.RemoveAt(0);
            }
            ClosePending();
        }
        public void ClosePending()
        {
            CancelPickFeedback();
            SetChestActions(false);
            if (orbChoice || abilityChoice) draftReveal?.End();
            pendingAbilityReroll = null;
            PanelAudio(false);
            choiceOpen=false;
            orbChoice = orbBanishMode = abilityChoice = false;
            RefreshOrbActions();
            if(coordinator&&coordinator.isActiveAndEnabled&&choicePanel)coordinator.NotifyExternalPanelClosed(choicePanel);
            if(choicePanel)choicePanel.gameObject.SetActive(false);
            RestorePause();RefreshQueueHud();
        }
        private void EnsureCloseButton()
        {
            var rect=Box(choicePanel,"ClosePending",Vector2.zero,Vector2.one,Hex("30383D"));Pixel(rect,1384,24,44,44);
            var image=rect.GetComponent<Image>();image.raycastTarget=true;var button=rect.GetComponent<Button>();if(!button)button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;
            button.onClick.RemoveListener(ClosePending);button.onClick.AddListener(ClosePending);
            Label(rect,"X","X",0,0,44,44,23,Color.white).alignment=TMPro.TextAlignmentOptions.Center;
        }
        private void RefreshQueueHud()
        {
            if(!Application.isPlaying||!data||!title)return;
            if(!queueHud){
                var statsPanel=FindAnyObjectByType<PlayerStatsPanel>();var anchor=statsPanel?statsPanel.OpenButtonRect:null;if(!anchor)return;
                queueHud=new GameObject("Queued upgrade cards",typeof(RectTransform)).GetComponent<RectTransform>();queueHud.SetParent(anchor.parent,false);
                queueHud.anchorMin=anchor.anchorMin;queueHud.anchorMax=anchor.anchorMax;queueHud.pivot=anchor.pivot;queueHud.sizeDelta=new Vector2(150,84);queueHud.anchoredPosition=anchor.anchoredPosition+new Vector2(0,anchor.rect.height+18);
                if (!data.survivorUpgrades) statQueueButton=QueueButton("Stat card",0,Hex("B94257"),false);
                abilityQueueButton=QueueButton("Ability card",data.survivorUpgrades ? 0 : 78,Hex("277FCA"),true);
            }
            bool showHud = !coordinator || !coordinator.IsMainMenuOpen;
            if (queueHud.gameObject.activeSelf != showHud) queueHud.gameObject.SetActive(showHud);
            int red=PendingStatUpgrades,blue=PendingAbilityUpgrades;if(red==shownStats&&blue==shownAbilities)return;
            shownStats=red;shownAbilities=blue;
            abilityQueueButton.gameObject.SetActive(blue>0);
            if (statQueueButton)
            {
                statQueueButton.gameObject.SetActive(red>0);
                Label((RectTransform)statQueueButton.transform.Find("CountBadge"),"Count",red.ToString(),0,0,26,26,17,Color.white).alignment=TMPro.TextAlignmentOptions.Center;
            }
            Label((RectTransform)abilityQueueButton.transform.Find("CountBadge"),"Count",blue.ToString(),0,0,26,26,17,Color.white).alignment=TMPro.TextAlignmentOptions.Center;
        }
        private Button QueueButton(string name,float x,Color color,bool ability)
        {
            var rect=Box(queueHud,name,Vector2.zero,Vector2.one,Color.white);Pixel(rect,x,0,66,82);
            var image=rect.GetComponent<Image>();image.sprite=ability?data.abilityQueueIcon:data.statQueueIcon;image.type=Image.Type.Simple;image.preserveAspect=true;image.raycastTarget=true;
            var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(()=>OpenQueued(ability));
            var badge=Box(rect,"CountBadge",Vector2.zero,Vector2.one,Hex("171B21"));Pixel(badge,40,0,26,26);
            if (ability && data.survivorUpgrades)
                Label(rect, "Keyboard shortcut", "[Q]", 0, 65, 66, 22, 16, Color.white).raycastTarget = false;
            return button;
        }
    }
}
