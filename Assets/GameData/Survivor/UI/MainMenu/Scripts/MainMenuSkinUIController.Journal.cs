using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class MainMenuSkinUIController
    {
        private static readonly Color InkBrown = new Color32(62,34,22,255);
        private static readonly Color Paper = new Color32(255,239,193,255);
        private static readonly Color Rust = new Color32(131,52,25,255);
        private static readonly Color ForestInk = new Color32(18,84,75,255);
        private static readonly Color Rule = new Color32(157,91,42,128);
        private RectTransform journal;
        private Sprite duel, xpShard, bossCrown, rebirth, stamp;
        private readonly System.Collections.Generic.Dictionary<QuestMonsterSpecies,Sprite> portraits = new();
        private UnityEngine.UI.Image illustration, claimStamp;
        private TMP_Text entryNumber, rewardCaption;

        private static Sprite JournalSprite(string key) => Resources.Load<Sprite>("FieldJournal/"+key);
        private static void Place(Transform child, float x, float y, float w, float h)
        {
            var rect = (RectTransform)child;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x,-y);
            rect.sizeDelta = new Vector2(w,h);
        }

        private static void Letter(TMP_Text t, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            Place(t.transform,x,y,w,h);
            t.enableAutoSizing = true;
            t.fontSizeMin = size*.63f;
            t.fontSize = t.fontSizeMax = size;
            t.color = color;
            t.alignment = alignment;
        }

        private void StyleDestinations()
        {
            duel = JournalSprite("Duel");
            var play = playButton.targetGraphic.transform;
            // Frame the actual forest gate. Keep the right-hand arch clear for both Play and Resume.
            var rim = Flat(play,"Outpost vista",0,0,580,120,Color.white);
            rim.sprite = MakeSprite("Gate inlay",290,60,(x,y) =>
            {
                int u=Mathf.Min(x,289-x), v=Mathf.Min(y,59-y);
                int edge=Mathf.Min(u,v,u+v-8);
                if(edge<1) return new Color32(10,19,25,255);
                if(edge==1) return y>29 ? Paper : new Color32(170,115,55,255);
                if(edge==2) return InkBrown;
                if(edge==3 && u+v<24) return StoneSettings.Gold;
                float shade = 1f-Mathf.SmoothStep(0,1,(x-135)/82f);
                return new Color(.018f,.042f,.115f,shade*.64f);
            });
            var playText=play.GetComponentInChildren<TMP_Text>(true);
            playText.transform.SetAsLastSibling();
            Letter(playText,106,-3,322,120,60,Paper);
            var shadow=playText.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            shadow.effectColor=new Color32(9,14,25,245);
            shadow.effectDistance=new Vector2(3,-4);
            Destination(skinsButton,"Cloak",new Color32(65,38,93,255),new Color32(195,140,229,255));
            Destination(shopButton,"Merchant",new Color32(17,62,71,255),new Color32(95,216,202,255));
            Destination(questButton,"Diary",new Color32(101,49,31,255),new Color32(252,181,77,255));
        }

        private void Destination(Button button,string key,Color ground,Color trim)
        {
            var face = (UnityEngine.UI.Image)button.targetGraphic;
            var icon = face.transform.GetComponentsInChildren<UnityEngine.UI.Image>(true);
            foreach (var part in icon)
                if (part.name.StartsWith("Icon")) part.gameObject.SetActive(false);
            // Velvet pennant, striped market awning, and parchment with rolled edges.
            bool parchment=button==questButton, awning=button==shopButton;
            face.sprite=MakeSprite(key+" crest",60,48,(x,y)=>{
                int u=Mathf.Min(x,59-x),v=Mathf.Min(y,47-y);
                if (parchment)
                {
                    if (v>4 && u<3 || u+v<2) return Color.clear;
                    if (v==0 || v==5 || u==0 || (v>5 && u==3)) return InkBrown;
                    if (v<5) return v==3 ? trim : new Color32(170,88,38,255);
                    if (u<6 || v==6) return new Color32(209,145,73,255);
                    return (x*13+y*37)%79==0 ? new Color32(236,192,119,255) : Paper;
                }
                if (awning)
                {
                    if (u+v<3) return Color.clear;
                    if (u==0 || v==0 || y==40) return InkBrown;
                    if (y>=41) return ((x+1)/10)%2==0 ? new Color32(194,66,46,255) : Paper;
                    if (u==1 || y==1) return trim;
                    if (u<4) return new Color32(148,88,37,255);
                    return ground;
                }
                int hem=y-u/5;
                if (hem<0 || u+v<2) return Color.clear;
                if (u==0 || hem==0 || y==47) return InkBrown;
                if (u==2 || hem==2 || y==45) return trim;
                return u<6 ? ground*.78f + new Color(0,0,0,.22f) : ground;
            });
            face.type=UnityEngine.UI.Image.Type.Simple;
            var art=Flat(face.transform,key,37,awning?5:-16,106,106,Color.white);
            art.sprite=JournalSprite(key);
            art.preserveAspect=true;
            var label=face.GetComponentInChildren<TMP_Text>(true);
            Letter(label,8,awning?94:83,164,40,31,parchment?InkBrown:Paper);
            if(button.transform.parent.Find(button.name+" shadow") is Transform shadow)
                shadow.GetComponent<UnityEngine.UI.Image>().sprite=face.sprite;
            var palette=button.colors;
            palette.highlightedColor=new Color(1.18f,1.18f,1.18f);
            button.colors=palette;
        }

        private void BindJournal()
        {
            var root = questPage.transform;
            StoneSettings.StyleButton(questBack, punch:false);
            foreach (QuestMonsterSpecies species in System.Enum.GetValues(typeof(QuestMonsterSpecies)))
                if (species != QuestMonsterSpecies.None) portraits[species] = JournalSprite(species.ToString());
            var list = (RectTransform)root.Find("Mission list");
            var details = (RectTransform)root.Find("Quest details");
            var dim = Flat(root,"Evening shade",0,0,1920,1080,new Color32(2,15,28,132));
            dim.transform.SetAsFirstSibling();
            var book = Flat(root,"Field journal",210,153,1500,860,Color.white);
            book.sprite = JournalSprite("Book");
            journal = book.rectTransform;
            journal.SetSiblingIndex(1);
            foreach (var panel in new[]{list,details})
            {
                var shadow=root.Find(panel.name+" shadow");
                if (shadow) shadow.gameObject.SetActive(false);
                panel.SetParent(journal,false);
                panel.GetComponent<UnityEngine.UI.Image>().enabled=false;
                foreach(var key in new[]{"Top bevel","Bottom bevel","Divider"})
                    panel.Find(key)?.gameObject.SetActive(false);
            }
            Place(list,113,78,565,641);
            Place(details,820,78,565,641);
            xpShard=JournalSprite("Xp");
            bossCrown=JournalSprite("Boss");
            stamp=JournalSprite("Stamp");
            rebirth=JournalSprite("Rebirth");
            var title=list.Find("Label").GetComponent<TMP_Text>();
            Localize(title,"JOURNAL_TITLE","Quest log");
            Letter(title,74,0,483,60,45,InkBrown,TextAlignmentOptions.MidlineLeft);
            Flat(list,"Bound volume",4,-2,63,63,Color.white).sprite=JournalSprite("Diary");
            var ribbon=MakeSprite("Ribbon",92,18,(x,y)=>{
                int cut=Mathf.Min(y,17-y);
                if(x<4-cut/2 || x>87+cut/2) return Color.clear;
                return cut==0 ? new Color(.78f,.70f,.58f) : Color.white;
            });
            JournalButton(dailyTab,0,73,274,53);
            JournalButton(weeklyTab,291,73,274,53);
            ((UnityEngine.UI.Image)dailyTab.targetGraphic).sprite=ribbon;
            ((UnityEngine.UI.Image)weeklyTab.targetGraphic).sprite=ribbon;
            Letter(dailyClock,0,128,274,37,24,Rust);
            Letter(weeklyClock,291,128,274,37,24,Rust);
            Place(questScroll.transform,0,177,565,464);
            Place(questRows,0,0,565,464);
            questRows.GetComponent<VerticalLayoutGroup>().spacing=4;
            Place(questRowTemplate,0,0,565,54);
            var row=questRowTemplate.GetComponentInChildren<Button>(true);
            JournalButton(row,0,0,565,54);
            row.targetGraphic.color=Color.clear;
            var edge=row.targetGraphic.transform.Find("Selected row outline").GetComponent<UnityEngine.UI.Image>();
            edge.sprite=null;
            edge.type=UnityEngine.UI.Image.Type.Simple;
            edge.color=ForestInk;
            Place(edge.transform,0,0,565,54);
            edge.transform.SetAsFirstSibling();
            Flat(edge.transform,"Objective",10,5,44,44,Color.white).preserveAspect=true;
            Flat(row.targetGraphic.transform,"Rule",6,53,553,1,Rule);
            var text=row.targetGraphic.transform.Find("Quest name").GetComponent<TMP_Text>();
            Letter(text,65,0,346,54,28,InkBrown,TextAlignmentOptions.MidlineLeft);
            Letter(row.targetGraphic.transform.Find("Quest progress").GetComponent<TMP_Text>(),413,0,140,54,23,Rust,TextAlignmentOptions.MidlineRight);

            entryNumber = Label(details,"",0,0,565,46,28,Rust,true);
            entryNumber.alignment=TextAlignmentOptions.Center;
            Flat(details,"Rule left",24,22,118,3,Rule);
            Flat(details,"Rule right",423,22,118,3,Rule);
            illustration=Flat(details,"Quest illustration",182,48,201,201,Color.white);
            illustration.preserveAspect=true;
            Letter(questTitle,0,250,565,93,43,InkBrown);
            Letter(questProgress,0,348,565,45,32,ForestInk);
            var track = questFill.transform.parent;
            Place(track,37,402,491,16);
            track.GetComponent<UnityEngine.UI.Image>().color=new Color32(191,146,86,255);
            questFill.color=ForestInk;
            questFill.raycastTarget=false;
            rewardCaption=Label(details,"",40,443,225,56,29,Rust,true);
            var coin=details.Find("Gold icon");
            Place(coin,271,450,42,42);
            Letter(questReward,325,443,208,56,30,InkBrown,TextAlignmentOptions.MidlineLeft);
            JournalButton(claimQuest,58,518,449,74);
            ((UnityEngine.UI.Image)claimQuest.targetGraphic).sprite=ribbon;
            claimStamp=Flat(details,"Wax seal",426,506,92,92,Color.white);
            claimStamp.rectTransform.localRotation=Quaternion.Euler(0,0,-14);
            Letter(questNotice,0,596,565,48,26,ForestInk);
        }

        private void JournalButton(Button b,int x,int y,int w,int h)
        {
            b.transform.parent.Find(b.name+" shadow")?.gameObject.SetActive(false);
            Place(b.transform,x,y,w,h);
            var face=(UnityEngine.UI.Image)b.targetGraphic;
            Place(face.transform,0,0,w,h);
            face.sprite=null;
            face.type=UnityEngine.UI.Image.Type.Simple;
            face.transform.Find("Top bevel")?.gameObject.SetActive(false);
            face.transform.Find("Bottom bevel")?.gameObject.SetActive(false);
            var outline=face.transform.Find("Teal outline");
            Place(outline,0,0,w,h);
            outline.GetComponent<UnityEngine.UI.Image>().color=StoneSettings.Gold;
            var colors=b.colors;
            colors.normalColor=colors.disabledColor=colors.selectedColor=Color.white;
            colors.highlightedColor=new Color(1.22f,1.22f,1.22f);
            b.colors=colors;
            Letter(face.GetComponentInChildren<TMP_Text>(true),6,0,w-12,h,30,Paper);
        }

        private Sprite ObjectiveArt(MiningQuestDefinition quest) => quest.Objective switch
        {
            MiningQuestObjective.KillMonster when portraits.TryGetValue(quest.Species,out var icon) && icon => icon,
            MiningQuestObjective.CollectXp => xpShard,
            MiningQuestObjective.KillBoss => bossCrown,
            MiningQuestObjective.Rebirth => rebirth,
            _ => duel
        };

        private void UpdateJournal()
        {
            void Tab(Button b,bool active)
            {
                b.targetGraphic.color=active?Rust:new Color32(224,183,115,255);
                b.GetComponentInChildren<TMP_Text>(true).color=active?Paper:InkBrown;
            }
            Tab(dailyTab,questPeriod==MiningQuestPeriod.Daily);
            Tab(weeklyTab,questPeriod==MiningQuestPeriod.Weekly);
            bool has=selectedQuest!=null;
            rewardCaption.text=has?MiningLocalization.TextKey("JOURNAL_REWARD","Reward"):"";
            illustration.enabled=has;
            claimStamp.enabled=false;
            claimStamp.sprite=stamp;
            questFill.transform.parent.gameObject.SetActive(has);
            questReward.transform.parent.Find("Gold icon").gameObject.SetActive(has);
            entryNumber.text=has?Format("JOURNAL_ENTRY","Entry {0} / {1}",
                questViews.FindIndex(row=>row.definition==selectedQuest)+1,questViews.Count):"";
            if(has) illustration.sprite=ObjectiveArt(selectedQuest);
        }
    }
}
