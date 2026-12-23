using UnityEngine;
using UnityEngine.Rendering;


namespace MiningSimulator.Ores
{
    public sealed partial class GemShopPanel
    {
        private sealed class BayModels
        {
            private readonly MainMenuSkinUIController owner;
            private readonly MenuForestStage forest;
            private readonly Transform studio, kite, left, right;
            private readonly MeshFilter face;
            private readonly Mesh calm, smile;
            private readonly Transform[] slots=new Transform[6], skins=new Transform[6];
            private readonly SpriteRenderer[] coins=new SpriteRenderer[6];
            private readonly Renderer[][] racks=new Renderer[6][];
            private readonly Cabinet cabinet;
            private Gesture gesture;
            private float started;
            private int focus;
            internal BayModels(MainMenuSkinUIController owner)
            {
                this.owner=owner;
                forest=owner.Market;
                forest.Shopping=true;
                studio=new GameObject("Kite • folding counter").transform;
                studio.SetParent(forest.transform,false);
                studio.gameObject.layer=forest.gameObject.layer;
                cabinet=new Cabinet(studio);
                kite=forest.roadKite;
                left=kite.Find("Left"); right=kite.Find("Right");
                face=kite.Find("Body").GetComponent<MeshFilter>();
                calm=face.sharedMesh;
                smile=Resources.Load<Mesh>("KiteCourier/Happy");
                var lamp=new GameObject("Counter light").AddComponent<Light>();
                lamp.transform.SetParent(studio,false);
                lamp.transform.localPosition=new Vector3(20,620,-680);
                lamp.type=LightType.Point;
                lamp.range=3.8f; lamp.intensity=1.15f;
                lamp.cullingMask=1<<studio.gameObject.layer;
                for(int i=0;i<6;i++)
                {
                    var slot=slots[i]=new GameObject("Sample "+i).transform;
                    slot.SetParent(studio,false);
                    var actor=skins[i]=Instantiate(owner.ShopAvatar,slot,false);
                    actor.gameObject.SetActive(true);
                    if(actor.TryGetComponent<Animator>(out var anim))
                    {
                        anim.Update(0);
                        anim.enabled=false;
                    }
                    // The menu avatar's origin is at its soles. Its skinned bounds include animation padding.
                    actor.localPosition=Vector3.zero;
                    actor.localScale=Vector3.one*61;
                    actor.localRotation=Quaternion.Euler(0,169,0);
                    racks[i]=actor.GetComponentsInChildren<Renderer>(true);
                    foreach(var r in racks[i]) r.gameObject.layer=studio.gameObject.layer;
                }
                Travel(0);
            }

            internal void Travel(float alpha)
            {
                owner.Approach=alpha;
                float open=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.21f,.89f,alpha));
                studio.localPosition=Vector3.Lerp(new Vector3(-.64f,1,2),MenuForestStage.Counter,open);
                studio.localScale=new Vector3(.002f,.002f*Mathf.Max(.06f,open),.002f)*Mathf.Max(.001f,open);
                studio.gameObject.SetActive(open>.001f);
                forest.phone.localScale=Vector3.one*(.74f*(1-open));
                forest.phone.gameObject.SetActive(open<1);
            }

            internal Cabinet Display => cabinet;
            internal void Shelves(bool visible)=>cabinet.Show(visible);
            internal void Hide(int i) { slots[i].gameObject.SetActive(false); cabinet.Hide(i); }
            internal void Slot(int i,float x,int row,bool current)
            {
                if(current) focus=i;
                slots[i].gameObject.SetActive(true);
                slots[i].localPosition=new Vector3((x-1258)*1.025f+7,row==0?500:228,38);
                cabinet.Stand(i,slots[i].localPosition);
            }
            internal void Skin(int i,CharacterSkinData skin)
            {
                cabinet.ClearRibbon(slots[i]);
                if(coins[i]) coins[i].gameObject.SetActive(false);
                skins[i].gameObject.SetActive(true);
                owner.ShopCollection.ApplySkin(skin,racks[i]);
            }
            internal void Coins(int i, Sprite icon)
            {
                skins[i].gameObject.SetActive(false);
                if (!coins[i])
                {
                    var stand = new GameObject("Coin pack " + i);
                    stand.layer = studio.gameObject.layer;
                    stand.transform.SetParent(slots[i], false);
                    coins[i] = stand.AddComponent<SpriteRenderer>();
                    coins[i].shadowCastingMode = ShadowCastingMode.Off;
                }
                var display = coins[i];
                display.sprite = icon;
                display.gameObject.SetActive(true);
                var bounds = icon.bounds;
                float scale = Mathf.Min(156f / Mathf.Max(.001f, bounds.size.y), 215f / Mathf.Max(.001f, bounds.size.x));
                display.transform.localScale = Vector3.one * scale;
                display.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, 0f) * scale;
            }
            internal void React(Gesture response)
            {
                gesture=response;
                started=Time.unscaledTime;
            }

            internal void Tick(float time)
            {
                float amount=1-Mathf.Exp(-10*Time.unscaledDeltaTime);
                for(int i=0;i<6;i++)
                {
                    if(!slots[i].gameObject.activeSelf)continue;
                    float target=i==focus ? 1.035f : 1;
                    slots[i].localScale=Vector3.Lerp(slots[i].localScale,Vector3.one*target,amount);
                    slots[i].localRotation=Quaternion.Slerp(slots[i].localRotation,
                        Quaternion.Euler(0,i==focus?12:0,0),amount);
                }
                float elapsed=time-started;
                if(elapsed>2.1f) gesture=Gesture.Idle;
                float strength = Mathf.SmoothStep(0, 1, elapsed / .16f) *
                    (1 - Mathf.SmoothStep(0, 1, (elapsed - 1.45f) / .65f));
                float pitch = 0, roll = 0, turn = 0, lift = 0, armL = 0, armR = 0;
                switch (gesture)
                {
                    case Gesture.Sale:
                        lift = .14f + .09f * Mathf.Sin(elapsed * 8);
                        roll = 8 * Mathf.Sin(elapsed * 7);
                        pitch = -14 * Mathf.Sin(elapsed * 8);
                        armL = 69 + 18 * Mathf.Sin(elapsed * 11);
                        armR = 82 + 26 * Mathf.Cos(elapsed * 12);
                        break;
                    case Gesture.Short:
                        turn = 17 * Mathf.Sin(elapsed * 14) * Mathf.Clamp01(1.5f - elapsed);
                        pitch = -9;
                        armL = armR = -10;
                        break;
                    case Gesture.Equip:
                        pitch = 15 * Mathf.Sin(elapsed * 9);
                        turn = -10;
                        armR = 58;
                        break;
                    case Gesture.Prize:
                    case Gesture.Jackpot:
                        float excitement=gesture==Gesture.Jackpot?1.35f:1;
                        lift=excitement*(.11f+.075f*Mathf.Sin(elapsed*10));
                        pitch=-10*Mathf.Sin(elapsed*12);
                        roll=excitement*7*Mathf.Sin(elapsed*8);
                        turn=-18*Mathf.Cos(elapsed*3);
                        armL=48*excitement+20*Mathf.Cos(elapsed*12);
                        armR=90+21*Mathf.Sin(elapsed*12);
                        break;
                    case Gesture.Spin:
                        armR = 84 + 18 * Mathf.Sin(elapsed * 7);
                        turn = -19;
                        roll = -9;
                        break;
                }
                face.sharedMesh = smile && (gesture is Gesture.Sale or Gesture.Equip or Gesture.Prize or Gesture.Jackpot) ? smile : calm;
                float travel=owner.Approach;
                float arc=Mathf.Sin(travel*Mathf.PI);
                kite.localRotation = Quaternion.Euler((-4 + strength * pitch)*travel, (-10 + strength * turn)*travel, strength * roll+arc*14);
                kite.localScale=Vector3.one*Mathf.Lerp(.46f,.30f,travel);
                var goal=new Vector3(-1.84f,1.16f+lift*.4f+.008f*Mathf.Sin(time*1.65f),1.35f)
                    -kite.localRotation*(Vector3.up*.54f);
                kite.localPosition=Vector3.Lerp(MenuForestStage.Hover(time),goal,travel)+new Vector3(-1.32f,.52f,-1.15f)*arc;
                left.localRotation = Quaternion.Euler(0, 0, -20 - strength * armL);
                right.localRotation = Quaternion.Euler(0, 0, 20 + strength * armR);
            }

            internal void Dispose()
            {
                forest.Shopping=false;
                forest.phone.localScale=Vector3.one*.74f;
                forest.phone.gameObject.SetActive(true);
                face.sharedMesh=calm;
                kite.localScale=Vector3.one*.46f;
                kite.localRotation=left.localRotation=right.localRotation=Quaternion.identity;
                kite.localPosition=MenuForestStage.Hover(Time.unscaledTime);
                studio.gameObject.SetActive(false);
                cabinet.Dispose();
                Destroy(studio.gameObject);
            }
        }
    }
}
