using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        internal void ChangePartySize(float factor)
        {
            for(int i=0;i<Count;i++)
            {
                if(affiliations[i]!=0) continue;
                currentHPs[i]*=factor;
                maxHPs[i]*=factor;
                pendingBars[handles[i].index].pending*=factor;
                if(species[speciesIds[i]].skullBoss) skullHealth*=factor;
            }
        }
    }

    internal sealed partial class CoopRoom
    {
        // Transport ownership never changes. Simulation follows the player still in the scene.
        bool authority, absent, deciding, requested, returning, ending;
        internal bool Away { get; private set; }
        internal bool Waiting { get; private set; }
        GameSaveStore parked;
        GameObject decision;
        float previousScale;
        bool cursorVisible;
        CursorLockMode previousLock;
        CharacterSkinManager appearance;
        CharacterSkinData[] catalog;
        int localSkin, remoteSkin=-1;
        internal float PartnerHealth {get; private set;}
        internal float PartnerMax {get; private set;}
        RectTransform fill;

        internal void SetAppearance(CharacterSkinManager manager, CharacterSkinData[] skins)
        {
            appearance=manager;
            catalog=skins;
            localSkin=Array.IndexOf(skins,manager.Equipped);
        }

        void ApplyAppearance()
        {
            if(avatar && catalog!=null && (uint)remoteSkin<catalog.Length)
                appearance.ApplySkin(catalog[remoteSkin],avatar.GetComponentsInChildren<Renderer>(true));
        }

        void CreateBar()
        {
            var canvas=new GameObject("Partner health",typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            var root=(RectTransform)canvas.transform;
            root.SetParent(nameTag,false);
            root.sizeDelta=new Vector2(154,12);
            root.localScale=Vector3.one*.01f;
            root.localPosition=Vector3.down*.26f;
            var track=root.gameObject.AddComponent<Image>();
            track.color=new Color(.03f,.08f,.09f,.94f);
            track.raycastTarget=false;
            var image=new GameObject("HP",typeof(RectTransform)).AddComponent<Image>();
            image.color=new Color32(89,233,157,255);
            image.raycastTarget=false;
            fill=image.rectTransform;
            fill.SetParent(root,false);
            fill.pivot=new Vector2(0,.5f);
            fill.anchoredPosition=new Vector2(-75,0);
            UpdateBar();
        }

        void UpdateBar()
        {
            if(fill && PartnerMax>0) fill.sizeDelta=new Vector2(150*PartnerHealth/PartnerMax,8);
        }

        bool Signal(Msg kind)
        {
            if(disposed || !Begin(kind,out var w) || driver.EndSend(w)<0)return false;
            driver.ScheduleFlushSend().Complete();
            return true;
        }

        void ResetLink()
        {
            if(avatar)Destroy(avatar);
            avatar=null;
            alive=false;
            lastPose=0;
            cursor=0;
            hits.Clear();dead.Clear();drops.Clear();outgoingChests.Clear();
            Array.Clear(replicas,0,Limit);
            Array.Clear(inverse,0,Limit);
        }

        internal GameSaveStore TakeStore()
        {
            var store=parked;
            parked=null;
            return store;
        }

        internal void Park()
        {
            if(ending || !started || disposed)return;
            if(absent){GameSaveHost.SaveBeforeLeavingRun();return;}
            GameSaveHost.SaveBeforeLeavingRun();
            if(!Signal(Msg.Away))return;
            parked=GameSave.Store;
            Away=true;
            started=false;
            Status=null;
            ResetLink();
        }

        internal void RequestReturn(GameMainMenu owner)
        {
            if(!Away || Waiting)return;
            menu=owner;
            if(!Signal(Msg.Return)){Close();return;}
            Waiting=true;
            Status="ROOM_AWAIT";
        }

        bool Control(Msg kind)
        {
            switch(kind)
            {
                case Msg.Away:
                    if(Away){Close();return true;}
                    if(started&&!ending)PartnerLeft();
                    return true;
                case Msg.Return:
                    if(started && absent && !ending)
                    {
                        requested=true;
                        if(!deciding)AcceptReturn();
                    }
                    return true;
                case Msg.Accepted:
                    if(Away && Waiting)
                    {
                        SaveRoute(parked);
                        Away=Waiting=false;
                        authority=false;
                        offset=returning=true;
                        StartRun();
                    }
                    return true;
                case Msg.Finish:
                    if(Away){Forget();Close();}
                    return true;
                default:return false;
            }
        }

        void ScaleCrowd(float factor)
        {
            var run=NativeHordeRuntime.ActiveRun;
            if(run)run.Enemies?.ChangePartySize(factor);
            foreach(var enemy in CharacterHealth.ActiveMonsters)
                if(enemy && !enemy.IsSupportAlly)enemy.RestoreSavedHealth(enemy.Health*factor);
        }

        void PartnerLeft()
        {
            if(absent)return;
            absent=authority=deciding=true;
            ResetLink();
            ScaleCrowd(.5f);
            StartCoroutine(ShowDecision());
        }

        void AcceptReturn()
        {
            if(disposed || !requested)return;
            if(!Signal(Msg.Accepted)){Fail("ROOM_LOST");return;}
            requested=absent=false;
            ScaleCrowd(2);
            foreach(var pair in layout)
                outgoingChests.Enqueue((pair.Key,pair.Value.point,pair.Value.shiny));
        }

        void Decide(bool stop)
        {
            if(!deciding)return;
            deciding=false;
            HideDecision();
            if(!stop){AcceptReturn();return;}
            ending=true;
            Forget();
            Signal(Msg.Finish);
            StartCoroutine(ReturnHome());
        }

        void RecoverFromMenu()
        {
            if(!deciding || joined)return;
            deciding=false;
            HideDecision();
            if(!MenuSceneHandoff.ReturnToMenu(_=>Close()))Close();
        }

        void HideDecision()
        {
            if(!decision)return;
            Destroy(decision);
            decision=null;
            Time.timeScale=previousScale;
            Cursor.lockState=previousLock;
            Cursor.visible=cursorVisible;
        }

        System.Collections.IEnumerator ShowDecision()
        {
            while(MenuSceneHandoff.InTransition || RunCheckpoint.IsRestoring || FortuneRun.Rolling)yield return null;
            if(!deciding || !GameSave.InRoom)yield break;
            previousScale=Time.timeScale;
            previousLock=Cursor.lockState;
            cursorVisible=Cursor.visible;
            decision=new GameObject("Partner left",typeof(RectTransform));
            var canvas=decision.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=32000;
            var scaler=decision.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=.5f;
            decision.AddComponent<GraphicRaycaster>();
            decision.AddComponent<Image>().color=new Color(0,.035f,.06f,.78f);
            RectTransform Box(Transform parent,string label,int x,int y,int w,int h)
            {
                var rect=(RectTransform)new GameObject(label,typeof(RectTransform)).transform;
                rect.SetParent(parent,false);
                rect.sizeDelta=new Vector2(w,h);
                rect.anchoredPosition=new Vector2(x,y);
                return rect;
            }
            void Label(Transform parent,string value,int y,int w,int h)
            {
                var t=Box(parent,"Label",0,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
                if(NameFont)t.font=NameFont;
                t.richText=false;t.raycastTarget=false;
                t.alignment=TextAlignmentOptions.Center;
                t.fontSize=32;t.enableAutoSizing=true;t.fontSizeMin=20;t.fontSizeMax=32;
                t.text=value;
            }
            var panel=Box(decision.transform,"Question",0,0,900,410);
            panel.gameObject.AddComponent<Image>().sprite=Resources.Load<Sprite>("StoneSettings/MenuTablet");
            Label(panel,MiningLocalization.TextKey("ROOM_LEFT","{0} left. End this match?").Replace("{0}",PartnerName),62,770,145);
            void Choice(string key,string title,int x,bool stop)
            {
                var b=Box(panel,key,x,-82,345,86);
                var face=b.gameObject.AddComponent<Image>();
                face.sprite=Resources.Load<Sprite>("StoneSettings/Stone");
                var button=b.gameObject.AddComponent<Button>();
                button.targetGraphic=face;
                button.onClick.AddListener(()=>Decide(stop));
                Label(b,MiningLocalization.TextKey(key,title),0,315,74);
            }
            Choice("ROOM_CONTINUE","Continue",-185,false);
            Choice("ROOM_END","End match",185,true);
            if(!joined)
            {
                var back=Box(panel,"ROOM_RECONNECT",0,-155,450,54);
                var face=back.gameObject.AddComponent<Image>();
                face.color=new Color(.06f,.18f,.19f,.96f);
                var button=back.gameObject.AddComponent<Button>();
                button.targetGraphic=face;
                button.onClick.AddListener(RecoverFromMenu);
                Label(back,MiningLocalization.TextKey("ROOM_RECONNECT","Back to menu to reconnect"),0,426,46);
            }
            while(deciding)
            {
                Time.timeScale=0;
                Cursor.lockState=CursorLockMode.None;
                Cursor.visible=true;
                yield return null;
            }
        }
    }
}
