using System.Collections.Generic;
using UnityEngine;
using GameData.Player.Script;

namespace MiningSimulator.Ores
{
    public sealed partial class MiningCardSystem
    {
        [Header("Editable upgrade UI")]
        [SerializeField,Tooltip("Assign the view on your replacement panel. Its RectTransform, fonts and layout stay authored in the scene/prefab.")]
        UpgradePanelView panelView;
        RustUpgradeLayout rustLayout;
        TMPro.TMP_FontAsset defaultDraftHeading, defaultCardHeading;
        private readonly List<string> ownedNames = new(35);
        private readonly List<int> ownedLevels = new(35);
        private readonly List<Sprite> ownedIcons = new(35);

        void RefreshEditablePanel()
        {
            if(panelView)choicePanel=(RectTransform)panelView.transform;
            if(!choicePanel)return;
            if(!panelView||panelView.transform!=choicePanel)panelView=choicePanel.GetComponent<UpgradePanelView>();
            if(!panelView)return;
            if (data && data.rustCharcoalLayout && !rustLayout)
            {
                rustLayout = choicePanel.gameObject.AddComponent<RustUpgradeLayout>();
                rustLayout.Build(panelView, bodyFont, data.rustCharcoalBackdrop);
            }
            panelView.ResolveSlots();
            if(panelView.slots==null||panelView.slots.Length!=3)return;
            var view=panelView;
            title=view.title;
            if (title)
            {
                if (!defaultDraftHeading) defaultDraftHeading = title.font;
                title.font = orbChoice && player.CoreData.draftHeadingFont ? player.CoreData.draftHeadingFont : defaultDraftHeading;
            }
            choices=new UnityEngine.UI.Button[view.slots.Length];
            for(int i=0;i<choices.Length;i++)choices[i]=view.slots[i]?.button;
            if(!backdropPreferenceLoaded){transparentBackdrop=PlayerPrefs.GetInt(TransparentBackdropKey,0)!=0;backdropPreferenceLoaded=true;}
            UpgradePanelView.Text(view.title,orbChoice ? OrbText("DRAFT_LEVEL_UP", "Level up") : abilityChoice?OrbText("CHOICE_SKILL","CHOOSE AN ABILITY"):OrbText("CHOICE_STAT","CHOOSE AN UPGRADE"));
            int waiting = abilityChoice ? PendingAbilityUpgrades : PendingStatUpgrades;
            UpgradePanelView.Text(view.queueCount,orbChoice ? OrbText("DRAFT_LOADOUT", "Weapons & Blessings") : string.Format(OrbText("CHOICE_WAIT","Cards waiting · {0}"),waiting));
            UpgradePanelView.Text(view.playerLevel,player?player.Level.ToString():"1");
            if(rustLayout)rustLayout.SetAscension(orbChoice,player?player.Level:1);
            Wire(view.close,ClosePending);Wire(view.later,ClosePending);Wire(view.transparent,ToggleTransparentBackdrop);
            UpgradePanelView.Text(view.transparentLabel,transparentBackdrop?"TRANSPARENT: ON":"TRANSPARENT: OFF");
            if(view.sceneryCover!=null)foreach(var cover in view.sceneryCover)if(cover)cover.SetActive(!transparentBackdrop);
            if(coordinator)coordinator.SetModalBackdropTransparent(choicePanel,rustLayout || transparentBackdrop);
            var combat=player?player.GetComponent<SurvivorAutoCombat>():null;
            if (rustLayout) rustLayout.RefreshRunSummary(player, playerHealth, combat);
            else if(combat){UpgradePanelView.Text(view.damage,$"{GameplayNumberFormatter.FormatDamage(combat.EffectiveDamage * player.BlessDamageMultiplier)}");UpgradePanelView.Text(view.attackSpeed,$"{GameplayNumberFormatter.Format(combat.ShotsPerSecond)} /s");UpgradePanelView.Text(view.attackRange,$"{GameplayNumberFormatter.Format(combat.AttackRange)} m");UpgradePanelView.Text(view.projectileSpeed,$"{GameplayNumberFormatter.Format(combat.ProjectileSpeed)} m/s");}
            var names = ownedNames;
            var levels = ownedLevels;
            var icons = ownedIcons;
            names.Clear();
            levels.Clear();
            icons.Clear();
            if(player&&data&&data.survivorUpgrades)foreach(var def in data.survivorUpgrades.definitions){if(def==null||def.Retired)continue;int lv=player.UpgradeLevel(def.id);if(lv==0)continue;names.Add(data.survivorUpgrades.Title(def.id));levels.Add(lv);icons.Add(PanelIcon(def.id,def.icon));}
            if (rustLayout && player && player.CoreData)
            {
                AddEquipped(SurvivorUpgradeId.OrbRank, OrbWeapon ? player.EnergyOrbLevel : 0);
                AddEquipped(SurvivorUpgradeId.AuraRank, player.AuraLevel);
                AddEquipped(SurvivorUpgradeId.RapierRank, player.RapierLevel);
                AddEquipped(SurvivorUpgradeId.RocketRank, player.RocketLevel);
                for (int i = 0; i < player.BlessingCount; i++)
                {
                    var equipped = player.EquippedBlessing(i);
                    AddEquipped(equipped, player.UpgradeLevel(equipped));
                }
            }
            view.SetOwned(names, levels, icons);

            void AddEquipped(SurvivorUpgradeId item, int level)
            {
                if (level <= 0) return;
                names.Add(DraftItemName(item));
                levels.Add(level);
                icons.Add(DraftIcon(item));
            }
            RefreshSparklingCards();
            for(int i=0;i<view.slots.Length;i++){
                var slot=view.slots[i];if(slot==null||!slot.button)continue;
                bool has=i<offers.Count&&i<3;slot.button.gameObject.SetActive(has);slot.button.interactable=has;if(!has)continue;
                var offer=offers[i];
                if (slot.name)
                {
                    if (!defaultCardHeading) defaultCardHeading = slot.name.font;
                    slot.name.font = orbChoice && player.CoreData.draftHeadingFont ? player.CoreData.draftHeadingFont : defaultCardHeading;
                }
                if (orbChoice)
                {
                    RefreshOrbCard(view, slot, i, offer);
                    continue;
                }
                var def=data.survivorUpgrades.Find(offer.id);int lv=player?player.UpgradeLevel(offer.id):0;
                UpgradePanelView.Text(slot.name,data.survivorUpgrades.Title(offer.id));
                UpgradePanelView.Text(slot.description,def==null?"":def.Ability?data.survivorUpgrades.Description(offer.id):$"{def.description}: +{GameplayNumberFormatter.Format(offer.amount)}{def.unit}");
                var tier=SurvivorUpgradeData.RarityName(offer.rarity);
                UpgradePanelView.Text(slot.rarity,(offer.shiny?OrbText("CHOICE_SPARK","SPARKLING ·")+" ":"")+OrbText("CHOICE_"+tier,tier));
                UpgradePanelView.Text(slot.category,def!=null&&def.Ability?"ABILITY  /  PASSIVE":"CORE STAT  /  PERMANENT");
                UpgradePanelView.Text(slot.number,(i+1).ToString());UpgradePanelView.Text(slot.level,lv==0?OrbText("CHOICE_NEW","NEW · LEVEL 1"):string.Format(OrbText("CHOICE_LEVEL","LEVEL {0} → {1}"),lv,Mathf.Min(lv+1,99)));
                var value=UpgradePreview(offer);
                UpgradePanelView.Text(slot.previewCaption,rustLayout?RustPreviewCaption(offer.id,value):string.IsNullOrEmpty(value)?OrbText("CHOICE_PASSIVE","PASSIVE EFFECT"):OrbText("CHOICE_AFTER","AFTER THIS UPGRADE"));
                UpgradePanelView.Text(slot.previewValue,string.IsNullOrEmpty(value)?OrbText("CHOICE_GAIN","+1 ability level"):value);
                UpgradePanelView.Text(slot.actionLabel,"CHOOSE UPGRADE");if(slot.progress)slot.progress.fillAmount=(lv+1)/99f;
                view.SetIcon(slot,PanelIcon(offer.id,def?.icon));
                if (slot.button.TryGetComponent<UpgradeCardView>(out var card))
                {
                    card.RustStyle?.SetMetricVisible(!string.IsNullOrEmpty(value));
                    card.RustStyle?.UpdateOffer(offer, lv);
                }
                var fx=slot.button.GetComponent<UpgradeChoiceFx>();
                if(fx&&fx.enabled)fx.Configure(slot.frame,slot.action,slot.actionLabel,RarityAccent(offer),data?(abilityChoice?data.abilityQueueIcon:data.statQueueIcon):null);
                slot.button.onClick.RemoveListener(ChooseDamage);slot.button.onClick.RemoveListener(ChooseMagazine);slot.button.onClick.RemoveListener(ChooseBulletSpeed);
            }
            BindOfferClicks();
            RefreshOrbActions();
            if (rustLayout) rustLayout.RefreshDescriptions();
        }
        void RefreshOrbCards()
        {
            for (int i = 0; i < panelView.slots.Length; i++)
            {
                var slot = panelView.slots[i];
                if (slot == null || !slot.button) continue;
                bool shown = i < offers.Count;
                slot.button.gameObject.SetActive(shown);
                slot.button.interactable = shown;
                if (shown) RefreshOrbCard(panelView, slot, i, offers[i]);
            }
            RefreshOrbActions();
            if (rustLayout) rustLayout.RefreshDescriptions();
        }

        void RefreshOrbCard(UpgradePanelView view, UpgradePanelView.OfferSlot slot, int i, SurvivorUpgradeData.Offer offer)
        {
            bool fallback = offer.item == SurvivorUpgradeId.Count;
            bool blessing = BlessingData.IsBlessing(offer.item);
            int cap = blessing ? BlessingData.LevelCap : player.WeaponLevelCap;
            int weaponLevel = fallback ? 0 : player.LoadoutLevel(offer.item);
            UpgradePanelView.Text(slot.name, DraftItemName(offer.item));
            UpgradePanelView.Text(slot.description, OrbDetail(offer));
            UpgradePanelView.Text(slot.category, fallback ? "" : blessing ? OrbText("DRAFT_BLESSING", "Blessing") : OrbText("ENERGY_ORB_WEAPON", "Weapon"));
            UpgradePanelView.Text(slot.rarity, OrbText("ENERGY_ORB_RARITY_" + offer.rarity, SurvivorUpgradeData.RarityName(offer.rarity)));
            UpgradePanelView.Text(slot.number, (i + 1).ToString());
            UpgradePanelView.Text(slot.level, fallback ? "" :
                weaponLevel == 0 ? OrbText("DRAFT_EQUIP", "Equip · Lv. 1") :
                string.Format(OrbText("ENERGY_ORB_LEVEL", "Lv. {0} → {1}"), weaponLevel, weaponLevel + 1));
            UpgradePanelView.Text(slot.previewCaption, fallback ? "" : blessing ? OrbText("DRAFT_BLESSING", "Blessing") : OrbText("ENERGY_ORB_WEAPON", "Weapon"));
            UpgradePanelView.Text(slot.previewValue, fallback ? "" : string.Format(OrbText("DRAFT_MULTIPLIER", "Rarity ×{0:0.##}"), DraftRarity.Multiplier(offer.rarity)));
            string action = orbBanishMode ? OrbText("ENERGY_ORB_BANISH_ACTION", "Banish stat") : OrbText("ENERGY_ORB_SELECT", "Select");
            UpgradePanelView.Text(slot.actionLabel, action);
            if (slot.progress) slot.progress.fillAmount = (float)weaponLevel / cap;
            var icon = DraftIcon(offer.item);
            view.SetIcon(slot, icon);
            if (slot.button.TryGetComponent<UpgradeCardView>(out var orbCard))
            {
                orbCard.RustStyle?.SetMetricVisible(true);
                orbCard.RustStyle?.UpdateOffer(offer, weaponLevel, action, OrbText("ENERGY_ORB_SELECTED", "Selected"), DraftRarity.Color(offer.rarity), cap);
            }
            var orbFx = slot.button.GetComponent<UpgradeChoiceFx>();
            if (orbFx && orbFx.enabled) orbFx.Configure(slot.frame, slot.action, slot.actionLabel, DraftRarity.Color(offer.rarity), icon);
        }

        private static string RustPreviewCaption(SurvivorUpgradeId id, string preview) => id switch
        {
            SurvivorUpgradeId.PhysicalDamage => "DAMAGE PER HIT",
            SurvivorUpgradeId.AttackSpeed => "ATTACKS PER SECOND",
            SurvivorUpgradeId.MaxHealth => "MAXIMUM HEALTH",
            SurvivorUpgradeId.AttackRange => "ATTACK RANGE",
            SurvivorUpgradeId.ProjectileSpeed => "PROJECTILE SPEED",
            SurvivorUpgradeId.Burn => OrbText("CHOICE_BURN","BURN DAMAGE"),
            SurvivorUpgradeId.ChargedCube => "CHARGE TIME",
            _ => string.IsNullOrEmpty(preview) ? OrbText("CHOICE_PASSIVE","PASSIVE EFFECT") : OrbText("CHOICE_AFTER","AFTER THIS UPGRADE")
        };
        void RefreshSparklingCards()
        {
            if(!data||!data.sparklingWipe)return;
            if(!TryGetComponent<UpgradeSparkVfx>(out var wipe))wipe=gameObject.AddComponent<UpgradeSparkVfx>();
            if(wipe.enabled)wipe.Refresh(choices,offers,data.sparklingWipe);
        }
        Sprite PanelIcon(SurvivorUpgradeId id,Sprite dataIcon)
        {
            if(id==SurvivorUpgradeId.OrbBarrage)return OutpostGlyphs.Get(OutpostGlyphs.Mark.Volley);
            if(id==SurvivorUpgradeId.Airborne)return OutpostGlyphs.Get(OutpostGlyphs.Mark.Wing);
            if(id==SurvivorUpgradeId.LifeSpring)return OutpostGlyphs.Get(OutpostGlyphs.Mark.Heart);
            if(id==SurvivorUpgradeId.ArmorStrike)return OutpostGlyphs.Get(OutpostGlyphs.Mark.Shield);
            if(id==SurvivorUpgradeId.PowerSurge)return OutpostGlyphs.Get(OutpostGlyphs.Mark.Blade);
            if(dataIcon&&UsesCustomCardIcon(id))return dataIcon;
            var art=panelView&&panelView.iconSource==UpgradePanelView.IconSource.SanctuaryArtwork?Artwork(id):null;
            return art!=null&&art.icon?art.icon:dataIcon?dataIcon:starIcon;
        }
        static bool UsesCustomCardIcon(SurvivorUpgradeId id)=>id is SurvivorUpgradeId.ChargedCube or
            SurvivorUpgradeId.Burn or SurvivorUpgradeId.MaxHealth or SurvivorUpgradeId.AttackSpeed or SurvivorUpgradeId.PhysicalDamage;
        static void Wire(UnityEngine.UI.Button button,UnityEngine.Events.UnityAction callback){if(!button)return;button.onClick.RemoveListener(callback);button.onClick.AddListener(callback);}
        void BindOfferClicks()
        {
            if(choices==null)return;
            if(choices.Length>0)Wire(choices[0],ChooseDamage);
            if(choices.Length>1)Wire(choices[1],ChooseMagazine);
            if(choices.Length>2)Wire(choices[2],ChooseBulletSpeed);
        }
        Color RarityAccent(SurvivorUpgradeData.Offer offer)=>Hex(offer.id==SurvivorUpgradeId.Burn?"F1B66B":offer.id==SurvivorUpgradeId.ChargedCube?"CCA2F6":offer.id==SurvivorUpgradeId.MaxHealth?"CAA5F1":offer.rarity==0?"B7C5CF":offer.rarity==1?"8BD4C5":offer.rarity==2?"91BFF1":offer.rarity==3?"CCA2F6":"F1C56B");
    }
}
