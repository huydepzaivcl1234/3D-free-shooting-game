using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private sealed partial class SupplyBay
        {
            private RectTransform dial;
            private Button trialButton;
            private TMP_Text odds;
            private TMP_Text[] rates;
            private Image[] rows;
            private RectTransform[] symbols;
            private int trialIndex=-1;
            private float trialStart, startAngle, travel;
            private bool rolling;
            private float landedAt,angle;
            private MiningShopWheelReward Prize => shop.data.WheelRewards[trialIndex];
            private string PrizeName()=>Prize.Item?Prize.Item.DisplayName:Prize.GetDisplayName();
            private float PrizeQuantity()=>Prize.Item?Prize.ItemAmount:Prize.CurrencyAmount;

            // The standalone profile has no inventory. Preview the same roll table
            // without ever invoking the paid settlement or changing the wallet.
            private void BuildTrialWheel()
            {
                wheel.anchoredPosition=new Vector2(960,-540);
                wheel.sizeDelta=new Vector2(1920,1080);
                var rewards=shop.data.WheelRewards;
                int count=rewards.Count;
                dial=Rect(wheel,"Kite dial",1059,546,550,550);
                Finish(Box(wheel,"Odds panel",1522,549,340,514,Panel),"DetailWall");
                odds=Label(wheel,1522,340,284,50,34,Cream);
                rates=new TMP_Text[count];
                rows=new Image[count];
                symbols=new RectTransform[count];
                float height=402f/Mathf.Max(1,count);
                for(int i=0;i<count;i++)
                {
                    var reward=rewards[i];
                    float a=i*2f*Mathf.PI/count;
                    float x=275+Mathf.Sin(a)*143,y=275-Mathf.Cos(a)*143;
                    symbols[i]=Rect(dial,"Reward "+i,x,y,124,124);
                    Icon(symbols[i],62,47,91,reward?.Icon);
                    int quantity=reward==null?0:reward.RewardType==MiningShopWheelRewardType.Item
                        ?reward.ItemAmount:Mathf.RoundToInt(reward.CurrencyAmount);
                    Label(symbols[i],62,107,116,38,31,Cream).text=F("QTY","×{0}",quantity);
                    float cy=374+height*(i+.5f);
                    rows[i]=Box(wheel,"Odds "+i,1522,cy,278,height-7,Panel);
                    Box(wheel,"Enamel",1399,cy,12,height-24,Cabinet.Sector(i));
                    Icon(wheel,1440,cy,Mathf.Min(53,height-12),reward?.Icon);
                    Label(wheel,1498,cy,65,44,26,Cream).text=F("QTY","×{0}",quantity);
                    rates[i]=Label(wheel,1590,cy,118,44,27,Aqua);
                }
                trialButton=Control(wheel,"Trial spin",1256,892,432,76,Brass);
                trialButton.onClick.AddListener(StartTrial);
            }

            private void StartTrial()
            {
                if(rolling||tab!=2||shop.itemSystem||symbols.Length==0)return;
                if(!shop.data.TryRollWheelReward(out int index,out _))return;
                trialIndex=index;
                rolling=true;
                trialStart=Time.unscaledTime;
                startAngle=Mathf.Repeat(angle,360);
                name.text=K("WHEEL","LUCKY WHEEL");
                foreach(var icon in symbols)icon.localScale=Vector3.one;
                float end=360f*trialIndex/symbols.Length;
                travel=360f*shop.data.WheelSpinRotations+Mathf.Repeat(end-startAngle,360);
                Respond(Gesture.Spin);
                RefreshTrial();
            }

            private void TickTrial(float now)
            {
                if(!rolling)
                {
                    if(trialIndex<0 || now-landedAt>1.8f)return;
                    float elapsed=now-landedAt;
                    float pop=Mathf.Exp(-elapsed*4)*Mathf.Sin(elapsed*14);
                    symbols[trialIndex].localScale=Vector3.one*(1.07f+.22f*pop);
                    preview.Display.Turn(angle,false,elapsed);
                    return;
                }
                float t=Mathf.Clamp01((now-trialStart)/shop.data.WheelSpinDurationSeconds);
                // Brief wind-up, then a free spin with a long deceleration and a spring detent.
                float f=Mathf.Clamp01((t-.07f)/.93f);
                float coast=1-f;
                angle=startAngle+travel*(1-coast*coast*coast*(1+3*f));
                angle-=9*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.14f));
                float settle=Mathf.Clamp01((t-.85f)/.15f);
                angle+=3.2f*Mathf.Sin(settle*Mathf.PI*2)*(1-settle);
                if(t>=1)angle=360f*trialIndex/symbols.Length;
                dial.localRotation=Quaternion.Euler(0,0,angle);
                foreach(var icon in symbols)icon.localRotation=Quaternion.Euler(0,0,-angle);
                preview.Display.Turn(angle,t<1,t<1?-1:0);
                if(t<1)return;
                rolling=false;
                landedAt=now;
                Respond(shop.data.GetWheelRewardDisplayPercent(Prize)<=5?Gesture.Jackpot:Gesture.Prize);
                RefreshTrial();
                Focus();
            }

            private void RefreshTrial()
            {
                preview.Display.BuildWheel(symbols.Length);
                preview.Display.Turn(angle,rolling,trialIndex<0||rolling?-1:Time.unscaledTime-landedAt);
                notice.text=string.Empty;
                odds.text=K("CHANCE","ODDS");
                detail.text=K("TRIAL_NOTE","Practice spin. No gems spent or rewards granted.");
                Set(trialButton,rolling?K("TURNING","SPINNING…"):K("TRIAL","FREE PREVIEW"));
                trialButton.interactable=!rolling && symbols.Length>0;
                for(int i=0;i<rows.Length;i++)
                {
                    var reward=shop.data.WheelRewards[i];
                    bool landed=!rolling && trialIndex==i;
                    rows[i].color=landed?new Color32(31,115,110,255):Panel;
                    rates[i].text=F("RATE","{0:0.##}%",reward==null?0:shop.data.GetWheelRewardDisplayPercent(reward));
                    if(landed)name.text=F("TRIAL_RESULT","Preview: {0} ×{1}",
                        reward.Item?reward.Item.DisplayName:reward.GetDisplayName(),
                        reward.RewardType==MiningShopWheelRewardType.Item?reward.ItemAmount:reward.CurrencyAmount);
                }
            }

            private void StopTrial()
            {
                if(!dial)return;
                rolling=false;
                trialIndex=-1;
                angle=0;
                preview.Display.HideWheel();
                dial.localRotation=Quaternion.identity;
                foreach(var icon in symbols){icon.localRotation=Quaternion.identity;icon.localScale=Vector3.one;}
            }
        }
    }
}
