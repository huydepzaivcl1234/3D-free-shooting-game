using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private SupplyBay bay;

        // The standalone menu borrows the existing wheel. The in-run modal keeps its own layout.
        private enum Gesture { Idle, Sale, Equip, Short, Spin, Prize, Jackpot }

        private sealed partial class SupplyBay
        {
            private readonly GemShopPanel shop;
            private readonly MainMenuSkinUIController owner;
            private readonly RectTransform root, stage, wheel;
            private readonly CanvasGroup group;
            private readonly Image noticePlate, speech, tradeIcon;
            private readonly TMP_Text line;
            private float speechUntil;
            private Gesture response;
            private CharacterSkinData soldSkin;
            private readonly List<(Transform child,int index)> wheelChildren = new();
            private readonly List<int> packs = new();
            private readonly Button[] tabs = new Button[3], slots = new Button[6];
            private readonly TMP_Text[] captions = new TMP_Text[6], prices = new TMP_Text[6];
            private readonly Image[] currency = new Image[6];
            private readonly Image[] plaques = new Image[6];
            private readonly TMP_Text title, name, detail, gold, gems, notice;
            private readonly Button action, cancel, back, prev, next;
            private readonly Sprite trim;
            private readonly Texture2D corners;
            private readonly BayModels preview;

            private int tab, selected, page;
            private bool confirming;
            private Vector2 lastSize;
            private static readonly Color Midnight = new Color32(11,23,47,255), Ink = new Color32(17,38,54,255),
                Brass = new Color32(255,189,71,255), Cream = new Color32(255,242,198,255),
                Aqua = new Color32(102,255,234,255), Panel = new Color32(15,40,60,249);
            private static string L(string key,string fallback) => MiningLocalization.TextKey(key,fallback);
            private static string K(string key,string fallback) => L("KITE_SHOP_"+key,fallback);
            private static string F(string key,string fallback,params object[] args) => string.Format(K(key,fallback),args);

            internal SupplyBay(GemShopPanel shop, MainMenuSkinUIController owner)
            {
                this.shop = shop;
                this.owner = owner;
                EngraveKeys();
                corners = new Texture2D(32,32,TextureFormat.RGBA32,false) {filterMode=FilterMode.Point};
                for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                    corners.SetPixel(x,y,Mathf.Min(x,31-x)+Mathf.Min(y,31-y)<10 ? Color.clear : Color.white);
                corners.Apply(false,true);
                trim = Sprite.Create(corners,new Rect(0,0,32,32),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(14,14,14,14));
                root = Rect(shop.panelRoot,"Kite Supply Bay",0,0,0,0);
                root.anchorMin=Vector2.zero; root.anchorMax=Vector2.one;
                group = root.gameObject.AddComponent<CanvasGroup>();
                var backdrop=root.gameObject.AddComponent<RawImage>();
                backdrop.color=Color.clear;
                stage=Rect(root,"Showcase",0,0,1920,1080);
                stage.anchorMin=stage.anchorMax=Vector2.one*.5f;
                stage.anchoredPosition=Vector2.zero;
                preview=new BayModels(owner);
                speech=Box(stage,"Kite speech",337,207,570,95,Midnight);
                Finish(speech,"MenuWallet");
                Box(speech.rectTransform,"Tail",285,83,29,29,new Color32(26,39,38,255)).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                line=Label(speech.rectTransform,285,46,518,70,31,Aqua,true);
                speech.gameObject.SetActive(false);
                // Sign lettering hangs independently from the interactive keys.
                Box(stage,"Sign beam",325,144,438,4,Brass);
                foreach(int side in new[]{-1,1})
                    Box(stage,"Sign pin",325+side*223,144,15,15,Aqua).rectTransform.localRotation=Quaternion.Euler(0,0,45);
                title=Label(stage,325,83,532,93,68,Cream);
                title.outlineColor=new Color32(8,18,28,255);
                title.outlineWidth=.22f;
                Finish(Box(stage,"Wallet",1698,66,390,82,Panel),"MenuWallet");
                Icon(stage,1543,66,45,owner.ShopCurrency(false));
                gold=Label(stage,1632,66,132,52,33,Cream);
                Icon(stage,1731,66,43,owner.ShopCurrency(true));
                gems=Label(stage,1815,66,124,52,33,Aqua);

                Finish(Box(stage,"Mosswood console",338,784,598,350,Panel),"DetailWall");
                Finish(Box(stage,"Pilot tag",338,624,202,58,Panel),"MenuWallet");
                Label(stage,338,621,165,40,29,Aqua).text=K("SELLER","KITE");
                name=Label(stage,338,696,520,75,49,Cream);
                detail=Label(stage,338,780,506,94,33,Color.white,true);
                action=Control(stage,"Trade",338,881,506,78,Brass);
                tradeIcon=action.targetGraphic.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
                cancel=Control(stage,"Cancel",205,881,234,78,Panel);
                back=Control(stage,"Back",185,1003,264,76,Panel);
                back.onClick.AddListener(shop.Close);
                cancel.onClick.AddListener(()=>CancelConfirmation());
                action.onClick.AddListener(Trade);
                BuildExchangeReadout();

                for(int i=0;i<6;i++)
                {
                    int index=i;
                    var slot=slots[i]=Control(stage,"Shelf "+i,0,0,270,243,Color.clear);
                    // The keyboard cursor moves independently of the product being inspected.
                    slot.transition=Selectable.Transition.ColorTint;
                    slot.onClick.AddListener(()=>Select(page*6+index));
                    var t=(RectTransform)slot.transform;
                    
                    plaques[i]=Box(t,"Price plate",135,214,267,76,Panel);
                    captions[i]=Label(t,135,198,225,34,26,Cream);
                    prices[i]=Label(t,135,227,223,30,23,Aqua);
                    currency[i]=Icon(t,96,227,26,null);
                    AddShelfCursor(slot,t,i);
                }
                noticePlate=Box(stage,"Message",1255,895,716,57,Midnight);
                Finish(noticePlate,"MenuWallet");
                notice=Label(stage,1255,895,686,51,29,Cream);
                prev=Control(stage,"Previous",847,887,74,56,Panel);
                next=Control(stage,"Next",1663,887,74,56,Panel);
                Set(prev,"<"); Set(next,">");
                prev.onClick.AddListener(()=>Select((page-1)*6));
                next.onClick.AddListener(()=>Select((page+1)*6));
                for(int i=0;i<3;i++)
                {
                    int index=i;
                    tabs[i]=Control(stage,"Department "+i,918+340*i,1003,326,80,Panel);
                    tabs[i].onClick.AddListener(()=>Switch(index));
                }
                wheel=Rect(stage,"Wheel station",867,619,1320,820);
                foreach(Transform child in shop.shopCard)
                    if(child.name=="Wheel Result Panel" || (shop.itemSystem && child.name is ("Wheel Root" or "Wheel Pointer" or "SuppliedWheelHub" or "Spin Once Button" or "Spin Ten Button")))
                        wheelChildren.Add((child,child.GetSiblingIndex()));
                foreach(var part in wheelChildren) part.child.SetParent(wheel,false);
                shop.wheelResultPanel.SetParent(stage,false);
                if(!shop.itemSystem) BuildTrialWheel();

                shop.wheelResultPanel.anchoredPosition+=new Vector2(292,0);
                for(int i=0;i<shop.data.CoinPacks.Count;i++)
                    if(shop.data.CoinPacks[i]?.IsValid==true)packs.Add(i);
                shop.wallet.MoneyChanged+=BalanceChanged;
                owner.ShopCollection.OnEquippedChanged+=Changed;
                selected=Mathf.Max(0,System.Array.IndexOf(owner.ShopSkins,owner.ShopSelection));
                page=selected/6;
                Refresh();
                Tick();
            }

            private void Changed(CharacterSkinData _) => Refresh();
            private void BalanceChanged(float _) => Refresh();
            private RectTransform Rect(RectTransform parent,string key,float x,float y,float w,float h)
            {
                var t=new GameObject(key,typeof(RectTransform)).GetComponent<RectTransform>();
                t.SetParent(parent,false);
                t.anchorMin=t.anchorMax=Vector2.up;
                t.sizeDelta=new Vector2(w,h);
                t.anchoredPosition=new Vector2(x,-y);
                return t;
            }

            private Image Box(RectTransform parent,string key,float x,float y,float w,float h,Color c)
            {
                var b=Rect(parent,key,x,y,w,h).gameObject.AddComponent<Image>();
                b.sprite=trim; b.type=Image.Type.Sliced; b.color=c; b.raycastTarget=false;
                return b;
            }

            private Image Icon(RectTransform parent,float x,float y,float size,Sprite sprite)
            {
                var icon=Rect(parent,"Icon",x,y,size,size).gameObject.AddComponent<Image>();
                icon.raycastTarget=false; icon.sprite=sprite; icon.preserveAspect=true;
                return icon;
            }

            private TMP_Text Label(RectTransform parent,float x,float y,float w,float h,float size,Color color,bool wrap=false)
            {
                var label=Rect(parent,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
                label.font=wrap ? owner.ShopStyle.bodyFont : owner.ShopStyle.Pixel;
                if(!label.font)label.font=shop.titleLabel.font;
                label.color=color; label.raycastTarget=false;
                label.enableAutoSizing=true; label.fontSizeMax=size; label.fontSizeMin=size*.62f;
                label.textWrappingMode=wrap?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
                label.alignment=TextAlignmentOptions.Center;
                return label;
            }

            private Button Control(RectTransform parent,string key,float x,float y,float w,float h,Color color)
            {
                var rim=Box(parent,key,x,y,w,h,Color.clear);
                rim.raycastTarget=true;
                var t=rim.rectTransform;
                Button b=color.a==0 ? t.gameObject.AddComponent<Button>() : t.gameObject.AddComponent<KiteKey>();
                b.targetGraphic=rim;
                if(color.a!=0)
                {
                    Finish(rim,"MenuWallet");
                    rim.color=new Color32(64,74,82,255);
                    var cap=Box(t,"Cap",0,0,w,h,color);
                    var rect=cap.rectTransform;
                    rect.anchorMin=Vector2.zero;
                    rect.anchorMax=Vector2.one;
                    rect.sizeDelta=Vector2.zero;
                    rect.anchoredPosition=Vector2.zero;
                    Finish(cap,color==Brass?"MenuStart":"Stone");
                    glyphs.TryGetValue(key,out var symbol);
                    if(key=="Department 1") symbol=owner.ShopCurrency(false);
                    if(symbol)
                    {
                        var icon=Icon(rect,46,h*.47f,51,symbol);
                        icon.rectTransform.anchorMin=icon.rectTransform.anchorMax=new Vector2(0,.5f);
                        icon.rectTransform.anchoredPosition=new Vector2(47,3);
                    }
                    var label=Label(rect,0,0,w,h,31,Cream);
                    var text=label.rectTransform;
                    text.anchorMin=Vector2.zero;
                    text.anchorMax=Vector2.one;
                    text.offsetMin=new Vector2(symbol?74:8,9);
                    text.offsetMax=new Vector2(symbol?-27:-8,-3);
                    var tint=b.colors;
                    tint.highlightedColor=new Color(1.23f,1.24f,1.15f);
                    tint.selectedColor=new Color(1.15f,1.18f,1.1f);
                    tint.pressedColor=new Color(.64f,.83f,.78f);
                    tint.disabledColor=new Color(.69f,.74f,.73f);
                    b.colors=tint;
                    b.targetGraphic=cap;
                }
                var sound=t.gameObject.AddComponent<MiningButtonSfx>();
                sound.MainMenuOnly=true; sound.UseMainMenuSounds=true;
                sound.HoverOnly=key is "Trade" or "Trial spin";
                sound.ClickCue=key switch
                {
                    "Back" or "Cancel" => MenuCue.Back,
                    "Previous" or "Next" => MenuCue.Page,
                    _ when key.StartsWith("Shelf ") => MenuCue.Shelf,
                    _ => MenuCue.Tab
                };
                return b;
            }
            private static void Set(Button b,string value) => b.GetComponentInChildren<TMP_Text>(true).text=value;
            private int Count => tab==0 ? owner.ShopSkins.Length : tab==1 ? packs.Count : 0;

            private void Switch(int index)
            {
                if(shop.spinning||shop.wheelResultPanel.gameObject.activeSelf)return;
                if(tab==2 && index==2) return;
                if(tab==2) StopTrial();
                tab=index; Select(0); Focus();
            }

            private void Select(int index)
            {
                if(index<0||index>=Count&&tab!=2)return;
                selected=index; page=index/6;
                if(response!=Gesture.Idle) Respond(Gesture.Idle);
                confirming=false; shop.status=ShopStatus.None;
                shop.RefreshStatus();
                Refresh();
            }

            internal void Focus()
            {
                var button=tab==2?(shop.itemSystem?shop.spinOnceButton:trialButton):slots[selected%6];
                EventSystem.current?.SetSelectedGameObject(button.gameObject);
            }

            internal bool CancelConfirmation()
            {
                if(!confirming)return false;
                confirming=false; Refresh(); Focus(); return true;
            }

            private void Trade()
            {
                if(shop.spinning||selected>=Count)return;
                if(tab==1)
                {
                    var pack = shop.data.CoinPacks[packs[selected]];
                    if (!confirming && shop.wallet.CurrentGems >= pack.GemCost)
                    {
                        Respond(Gesture.Idle);
                        shop.audioManager?.PlayMenuCue(MenuCue.Ask);
                        confirming = true;
                        Refresh();
                        EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
                        return;
                    }
                    confirming = false;
                    shop.BuyProduct(packs[selected]);
                    Refresh();
                    if(shop.status==ShopStatus.Purchased)
                    {
                        Respond(Gesture.Sale);
                        Focus();
                    }
                    else if(shop.status==ShopStatus.NotEnoughGems) Respond(Gesture.Short);
                    return;
                }
                var skin=owner.ShopSkins[selected];
                var collection=owner.ShopCollection;
                bool buy=!collection.IsOwned(skin);
                if(buy&&!collection.CanBuy(skin))
                {
                    Respond(Gesture.Short);
                    return;
                }
                if(buy&&!confirming)
                {
                    Respond(Gesture.Idle);
                    shop.audioManager?.PlayMenuCue(MenuCue.Ask);
                    confirming=true; Refresh();
                    EventSystem.current?.SetSelectedGameObject(cancel.gameObject);
                    return;
                }
                confirming=false;
                if(collection.Equip(skin,buy))
                {
                    Respond(buy ? Gesture.Sale : Gesture.Equip,skin);
                }
                Refresh(); Focus();
            }
            private void Respond(Gesture value,CharacterSkinData skin=null)
            {
                if(value!=Gesture.Idle)
                    shop.audioManager?.PlayMenuCue(value switch
                    {
                        Gesture.Short => MenuCue.Short,
                        Gesture.Sale => MenuCue.Sale,
                        Gesture.Equip => MenuCue.Equip,
                        Gesture.Spin => MenuCue.Spin,
                        Gesture.Jackpot => MenuCue.Jackpot,
                        _ => MenuCue.Prize
                    });
                response=value;
                soldSkin=skin;
                preview.React(value);
                speechUntil=Time.unscaledTime+2.35f;
                speech.gameObject.SetActive(value!=Gesture.Idle);
                RefreshSpeech();
            }

            private void RefreshSpeech()
            {
                line.text=response switch
                {
                    Gesture.Sale when soldSkin => F("THANKS","Thanks! {0} is yours!",MainMenuSkinUIController.ShopText(soldSkin,false)),
                    Gesture.Sale => K("CREDITED","Your coins are ready!"),
                    Gesture.Equip => K("FIT","Looks good on you!"),
                    Gesture.Short => K("SHORT","A little short this time."),
                    Gesture.Prize => F("WIN","It landed on {0} ×{1}!",PrizeName(),PrizeQuantity()),
                    Gesture.Jackpot => F("RARE","Rare spin! {0} ×{1}!",PrizeName(),PrizeQuantity()),
                    Gesture.Spin => K("LUCK","Here we go!"),
                    _ => string.Empty
                };
            }

            internal void Refresh()
            {
                RefreshSpeech();
                title.text=K("TITLE","Kite’s Shop");
                Set(back,L("MENU_BACK","BACK"));
                Set(cancel,L("MENU_CANCEL","CANCEL"));
                Set(tabs[0],L("MENU_SKINS","SKINS"));
                Set(tabs[1],K("COINS","COINS"));
                Set(tabs[2],K("WHEEL","LUCKY WHEEL"));
                for(int i=0;i<3;i++)
                {
                    Finish((Image)tabs[i].targetGraphic,i==tab?"MenuStart":"Stone");
                    tabs[i].interactable=!shop.spinning && (i!=1||packs.Count>0);
                }
                wheel.gameObject.SetActive(tab==2);
                back.interactable=!shop.spinning;
                notice.text=shop.statusLabel ? shop.statusLabel.text : string.Empty;
                gold.text=MiningMoneyFormatter.Format(shop.wallet.CurrentMoney);
                gems.text=MiningMoneyFormatter.Format(shop.wallet.CurrentGems);
                prev.gameObject.SetActive(page>0);
                next.gameObject.SetActive(Count>(page+1)*6);
                if(tab==2&&!shop.itemSystem)notice.text=K("PREVIEW","Preview only · Inventory unavailable");
                action.gameObject.SetActive(tab!=2);
                readout.gameObject.SetActive(tab==1);
                detail.gameObject.SetActive(tab!=1);
                Finish((UnityEngine.UI.Image)action.targetGraphic,"MenuStart");
                tradeIcon.sprite=glyphs["Trade"];
                name.color=tab==1 ? Brass : Cream;
                name.rectTransform.anchoredPosition=new Vector2(338,tab==1?-686:-696);
                cancel.gameObject.SetActive(confirming);
                var button=(RectTransform)action.transform;
                float width=confirming?254:506;
                button.sizeDelta=new Vector2(width,78);
                button.anchoredPosition=new Vector2(confirming?462:338,-881);
                if(tab==2)
                {
                    name.text=K("WHEEL","LUCKY WHEEL");
                    detail.text=K("SPIN","Pick a spin below to try your luck!");
                    if(!shop.itemSystem) RefreshTrial();
                }
                preview.Shelves(tab!=2);
                int columns=Count-page*6<=4?2:3;
                for(int i=0;i<6;i++)
                {
                    int id=page*6+i;
                    slots[i].gameObject.SetActive(id<Count);
                    if(id>=Count){ preview.Hide(i); continue; }
                    bool current=id==selected;
                    pointers[i].gameObject.SetActive(current);
                    float x=1258+(i%columns-(columns-1)*.5f)*(columns==2?414:312);
                    ((RectTransform)slots[i].transform).anchoredPosition=new Vector2(x,-(i/columns==0?416:688));
                    preview.Slot(i,x,i/columns,current);
                    
                    Finish(plaques[i],"MenuWallet");
                    plaques[i].color=current?new Color(1f,.88f,.64f):Color.white;
                    captions[i].color=current?Brass:Cream;
                    prices[i].color=current?Brass:Aqua;
                    if(tab==0)
                    {
                        var skin=owner.ShopSkins[id];
                        preview.Skin(i,skin);
                        var collection=owner.ShopCollection;
                        bool equipped=collection.Equipped==skin,owned=collection.IsOwned(skin);
                        string cost=MainMenuSkinUIController.ShopCost(skin);
                        string display=MainMenuSkinUIController.ShopText(skin,false);
                        captions[i].text=display;
                        prices[i].text=equipped?L("MENU_SKIN_EQUIPPED","EQUIPPED"):
                            owned?L("MENU_SKIN_OWNED","OWNED"):cost;
                        bool gem=skin.unlockCostGems>0;
                        SetCurrency(i,!owned && (gem ^ (skin.unlockCostGold>0)),gem,gem?skin.unlockCostGems:skin.unlockCostGold);
                        if(!current)continue;
                        name.text=confirming?L("MENU_SKIN_CONFIRM_TITLE","UNLOCK SKIN?"):display;
                        detail.text=confirming?F("ASK","Unlock {0} for {1}?",display,cost):
                            MainMenuSkinUIController.ShopText(skin,true);
                        action.interactable=!equipped;
                        Set(action,confirming?L("MENU_CONFIRM","CONFIRM"):equipped?prices[i].text:
                            owned?L("MENU_SKIN_EQUIP","EQUIP"):F("BUY","BUY  •  {0}",cost));
                    }
                    else
                    {
                        var pack = shop.data.CoinPacks[packs[id]];
                        preview.Coins(i, pack.Icon);
                        captions[i].text = pack.DisplayName;
                        SetCurrency(i,true,true,pack.GemCost);
                        if (!current) continue;
                        ShowExchange(pack);
                    }
                }
            }

            private void SetCurrency(int i,bool show,bool gem,float amount)
            {
                currency[i].enabled=show;
                prices[i].rectTransform.anchoredPosition=new Vector2(show?151:135,-227);
                if(!show)return;
                currency[i].sprite=owner.ShopCurrency(gem);
                currency[i].rectTransform.sizeDelta=Vector2.one*(gem?26:30);
                prices[i].text=tab==1 ? amount.ToString("0") : MiningMoneyFormatter.Format(amount);
                currency[i].rectTransform.anchoredPosition=new Vector2(132-prices[i].preferredWidth*.5f,-227);
            }

            internal void Fade(float alpha)
            {
                group.alpha=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.963f,1,alpha));
                preview.Travel(alpha);
            }

            internal void Tick()
            {
                var size=root.rect.size;
                if(size!=lastSize)
                {
                    lastSize=size;
                    float scale=Mathf.Min(size.x/1920f,size.y/1080f);
                    stage.localScale=Vector3.one*scale;
                }
                noticePlate.enabled=!string.IsNullOrEmpty(notice.text);
                float t=Time.unscaledTime;
                if(response!=Gesture.Idle && t>=speechUntil) Respond(Gesture.Idle);
                if(tab==2 && !shop.itemSystem) TickTrial(t);
                preview.Tick(t);
            }

            internal void Dispose()
            {
                StopTrial();
                shop.wallet.MoneyChanged-=BalanceChanged;
                owner.ShopCollection.OnEquippedChanged-=Changed;
                shop.wheelResultPanel.anchoredPosition-=new Vector2(292,0);
                foreach(var part in wheelChildren)
                {
                    part.child.SetParent(shop.shopCard,false);
                    part.child.SetSiblingIndex(part.index);
                }
                preview.Dispose();
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
                ReleaseKeys();
                Destroy(trim); Destroy(corners);
            }
        }
    }
}
