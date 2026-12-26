using System;
using GameData.Player.Script;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace MiningSimulator.Ores
{
    internal sealed class FortuneView : IDisposable
    {
        readonly RectTransform root,stage,badges;
        readonly Sprite[] symbols=new Sprite[13];
        readonly Image[] tiles=new Image[3], next=new Image[3], shine=new Image[3], small=new Image[13];
        readonly TMP_Text[] labels=new TMP_Text[3], details=new TMP_Text[3], stacks=new TMP_Text[13];
        readonly RectTransform[] windows=new RectTransform[3];
        readonly int[] ids=new int[3], ticks=new int[3];
        readonly float[] start={0,1.68f,3.36f};
        readonly string[] titles=new string[13],descs=new string[13];
        readonly TMP_Text prompt;
        readonly AudioClip tick,lockSound,bonus;
        readonly AudioSource audio;
        readonly TMP_FontAsset font;
        int slots;
        static string L(string key)=>MiningLocalization.TextKey("FORTUNE_"+key,key);
        static RectTransform Box(Transform parent,string name,float x,float y,float w,float h)
        {
            var rt=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent,false);
            rt.anchoredPosition=new Vector2(x,y);
            rt.sizeDelta=new Vector2(w,h);
            return rt;
        }
        static Image Plate(Transform parent,float x,float y,float w,float h,Color tint)
        {
            var im=Box(parent,"Plate",x,y,w,h).gameObject.AddComponent<Image>();
            im.raycastTarget=false;
            im.color=tint;
            return im;
        }
        TMP_Text Label(Transform parent,float x,float y,float w,float h,int size)
        {
            var label=Box(parent,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font=font;
            label.raycastTarget=false;
            label.alignment=TextAlignmentOptions.Center;
            label.enableAutoSizing=true;
            label.fontSizeMax=label.fontSize=size;
            label.fontSizeMin=16;
            return label;
        }
        public FortuneView()
        {
            root=Box(null,"Fortune",0,0,0,0);
            var canvas=root.gameObject.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=30000;
            var scaler=root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            scaler.matchWidthOrHeight=.25f;
            font=UIStyle.Shared.bodyFont;
            var sheet=Resources.Load<Texture2D>("Fortune/Glyphs");
            for(int i=0;i<13;i++)symbols[i]=Sprite.Create(sheet,new Rect(64*i,0,64,64),Vector2.one*.5f,64,0,SpriteMeshType.FullRect);
            audio=root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake=false;audio.ignoreListenerPause=true;
            var manager=Object.FindAnyObjectByType<MiningAudioManager>();
            if(manager)manager.RegisterSfxSource(audio,.68f);
            tick=Resources.Load<AudioClip>("Fortune/Tick");
            lockSound=Resources.Load<AudioClip>("Fortune/Lock");
            bonus=Resources.Load<AudioClip>("Fortune/Jackpot");
            badges=Box(root,"Run effects",0,0,0,0);
            badges.anchorMin=badges.anchorMax=Vector2.one;
            for(int i=0;i<13;i++)
            {
                small[i]=Plate(badges,0,0,58,58,Color.white);
                small[i].sprite=symbols[i];
                stacks[i]=Label(small[i].transform,19,-21,46,25,22);
                stacks[i].fontStyle=FontStyles.Bold;
            }
            var hint=Plate(root,0,-188,340,54,new Color(.045f,.077f,.105f,.94f));
            prompt=Label(hint.transform,0,0,330,50,26);
            Prompt(false);
            stage=Box(root,"Reels",0,0,0,0);
            for(int i=0;i<3;i++)
            {
                var window=Box(stage,"Reel",0,0,220,220);
                windows[i]=window;
                var glow=Plate(window,0,0,236,236,Color.clear);
                shine[i]=glow;
                var rotor=Box(window,"Strip",0,0,220,220);
                rotor.gameObject.AddComponent<RectMask2D>();
                tiles[i]=Plate(rotor,0,0,220,220,Color.white);
                next[i]=Plate(rotor,0,220,220,220,Color.white);
                var plaque=Plate(window,0,-190,378,136,new Color(.034f,.067f,.086f,.96f));
                Plate(plaque.transform,0,66,378,4,i==0?new Color(1,.33f,.25f):i==1?new Color(1,.76f,.32f):new Color(.73f,.56f,1));
                labels[i]=Label(plaque.transform,0,36,362,44,30);
                details[i]=Label(plaque.transform,0,-18,350,78,22);
            }
            stage.gameObject.SetActive(false);
            Refresh();
            MiningLocalization.LanguageChanged+=Refresh;
        }

        void Refresh()
        {
            prompt.text=L("USE");
            for(int i=0;i<13;i++){titles[i]=L("NAME_"+i);descs[i]=L("DESC_"+i);}
        }
        public void Prompt(bool enabled)
        {
            if(prompt.transform.parent.gameObject.activeSelf!=enabled)prompt.transform.parent.gameObject.SetActive(enabled);
        }
        public void Badges(int[] counts)
        {
            int n=0;
            for(int i=0;i<13;i++)
            {
                small[i].gameObject.SetActive(counts[i]>0);
                if(counts[i]==0)continue;
                small[i].rectTransform.anchoredPosition=new Vector2(-45-64*(n%5),-314-66*(n/5));
                stacks[i].text=counts[i]>1?string.Format(L("STACK"),counts[i]):"";
                n++;
            }
        }
        public void Begin(int code,int[] counts)
        {
            Prompt(false);
            stage.gameObject.SetActive(true);
            ids[0]=code%10-1;ids[1]=code/10%10-1;ids[2]=7+code/100%100;
            slots=ids[2]==7?2:3;
            for(int i=0;i<3;i++)
            {
                windows[i].gameObject.SetActive(false);
                ticks[i]=-1;
                if(i>=slots)continue;
                int id=ids[i];
                labels[i].text=titles[id]+(counts[id]>1?"  "+string.Format(L("STACK"),counts[id]):"");
                labels[i].color=i==0?new Color(1,.48f,.4f):i==1?new Color(1,.83f,.43f):new Color(.85f,.66f,1);
                details[i].text=descs[id];
                if(id==8)
                {
                    var roll=new ChaosBlessing.Roll(code/10000,0);
                    var stat=ChaosBlessing.Pool[roll.Index];
                    details[i].SetText(MiningLocalization.TextKey(stat.Key,stat.Fallback),roll.Amount);
                }
            }
            Animate(0);
        }
        const int SpinSteps=12;
        static int ReelSymbol(int reel,int result,int step)
        {
            int first=reel*4;
            int count=reel==2?5:4;
            return first+(result-first+SpinSteps-step)%count;
        }
        static float Smooth(float f)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(f));
        public bool Animate(float t)
        {
            float exit=Smooth((t-start[slots-1]-3.45f)/.42f);
            for(int i=0;i<slots;i++)
            {
                float u=t-start[i];
                if(u<0)continue;
                var rt=windows[i];
                if(!rt.gameObject.activeSelf)rt.gameObject.SetActive(true);
                float settle=Smooth((u-1.36f)/.3f);
                float p=Mathf.Clamp01(u/1.35f);
                float spin=SpinSteps*(1-(1-p)*(1-p));
                int step=Mathf.FloorToInt(spin);
                int id=ids[i];
                bool special=id==3||id==7||i==2;
                if(step!=ticks[i])
                {
                    ticks[i]=step;
                    tiles[i].sprite=symbols[ReelSymbol(i,id,step)];
                    next[i].sprite=symbols[ReelSymbol(i,id,Math.Min(step+1,SpinSteps))];
                    audio.PlayOneShot(step==SpinSteps?(special?bonus:lockSound):tick,step==SpinSteps?1:.56f);
                }
                float y=-(spin-step)*220;
                tiles[i].rectTransform.anchoredPosition=new Vector2(0,y);
                next[i].rectTransform.anchoredPosition=new Vector2(0,y+220);
                float pulse=Mathf.Sin(p*Mathf.PI)*.05f+Mathf.Sin(settle*Mathf.PI)*.13f;
                float scale=(.6f+.4f*Smooth(u/.24f)+pulse)*(1-.76f*exit);
                rt.localScale=Vector3.one*scale;
                var to=new Vector2(i==0?-405:i==1?405:0,54);
                rt.anchoredPosition=Vector2.Lerp(Vector2.Lerp(new Vector2(0,54),to,settle),new Vector2(root.rect.width*.5f-210+68*i,root.rect.height*.5f-312),exit);
                var plaque=labels[i].transform.parent.gameObject;
                bool show=u>=1.45f && exit==0;
                if(show!=plaque.activeSelf)plaque.SetActive(show);
                shine[i].color=special && step==SpinSteps?new Color(1,.58f,.16f,.45f+.32f*Mathf.Cos(u*10)):Color.clear;
                shine[i].rectTransform.localRotation=Quaternion.Euler(0,0,special && step==SpinSteps?45+Mathf.Sin(u*5)*5:0);
            }
            return exit>=1;
        }
        public void End(int[] counts){stage.gameObject.SetActive(false);Badges(counts);}
        public void Dispose()
        {
            MiningLocalization.LanguageChanged-=Refresh;
            if(root)Object.Destroy(root.gameObject);
            foreach(var s in symbols)if(s)Object.Destroy(s);
        }
    }
}
