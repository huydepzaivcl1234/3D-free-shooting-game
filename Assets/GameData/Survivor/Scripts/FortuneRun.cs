using GameData.Player.Script;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(-900)]
    internal sealed class FortuneRun : MonoBehaviour
    {
        internal static FortuneRun Current {get;private set;}
        internal static bool Rolling => Current && Current.active>=0;
        static int N(int i) => Current != null ? Current.Book.counts[i] : 0;
        internal static float EnemyHP => 1+.05f*N(1)+.01f*N(9);
        internal static float EnemySpeed => 1+.15f*N(0);
        internal static float EnemyDamage => 1+.20f*N(3)+.01f*N(12);
        internal static float PlayerSpeed => 1+.05f*N(4);
        internal static float PlayerHP => 1+.10f*N(5);
        internal static int ExtraMana => 10*N(6);
        internal static int Armor => N(10);
        internal static int Resist => N(11);
        internal FortuneLedger Book => stats.fortune;
        internal readonly Vector3[] points = new Vector3[6];
        internal int active=-1;
        internal bool ready;
        readonly GameObject[] machines = new GameObject[6];
        PlayerStats stats;
        CharacterHealth hp;
        AnimationRunMana stamina;
        UiPanelCoordinator panels;
        MapFeaturePopulator map;
        FortuneView view;
        float clock, speed, pulse=5, retry;
        bool sent, otherDone, finished;
        internal bool CanPlay => ready && active<0 && !MenuSceneHandoff.InTransition && !RunCheckpoint.IsRestoring && hp.Health>0 && Time.timeScale>=.1f;

        void Awake()
        {
            stats=GetComponent<PlayerStats>();
            stats.fortune.Rebuild();
            Current=this;
            hp=GetComponent<CharacterHealth>();
            stamina=GetComponent<AnimationRunMana>();
            if(stamina) stamina.Spent+=Spent;
        }

        void Start()
        {
            map=FindAnyObjectByType<MapFeaturePopulator>();
            panels=FindAnyObjectByType<UiPanelCoordinator>();
            view=new FortuneView();
            view.Badges(Book.counts);
        }

        void Spent(float amount)
        {
            if(N(2)==0 || !hp.IsTargetable) return;
            Book.spent+=amount;
            int ticks=Mathf.FloorToInt(Book.spent/10);
            stats.FortuneChanged();
            if(ticks<=0)return;
            Book.spent-=ticks*10;
            float loss=hp.MaxHealth*.01f*N(2)*ticks;
            hp.DealDamageWithTrueBonus(loss,CombatDamageType.True,gameObject,0,periodic:true,exactLoss:loss);
        }

        void Place()
        {
            if(!map || !map.PopulationReady || map.Arena==null) return;
            var used=new System.Collections.Generic.List<Vector3>();
            map.CaptureLootPositions(used);
            var origin=transform.position;
            var arena=map.Arena;
            bool Clear(Vector3 p) => (origin-p).sqrMagnitude>36 &&
                MapFeaturePopulator.HasLootClearance(used,p,6) &&
                !Physics.CheckSphere(p+Vector3.up*1.08f,.98f,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<points.Length;i++)
            {
                if(!arena.TryGetFlatSpot(0,arena.MaxTier,1.3f,5f,Clear,out points[i],out _))return;
                used.Add(points[i]);
            }
            Install();
        }

        internal void Install()
        {
            var model=Resources.Load<GameObject>("Fortune/Oracle");
            if(!model)return;
            for(int i=0;i<machines.Length;i++)
            {
                if(machines[i])Destroy(machines[i]);
                Vector3 dir=Vector3.ProjectOnPlane(points[i],Vector3.up);
                machines[i]=Instantiate(model,points[i],Quaternion.LookRotation(dir.sqrMagnitude>.01f?-dir:Vector3.forward));
                machines[i].SetActive(Book.rolls[i]==0);
            }
            ready=true;
            view?.Badges(Book.counts);
        }

        void Update()
        {
            if(active>=0){Advance();return;}
            if(!ready)
            {
                if(MenuSceneHandoff.InTransition || RunCheckpoint.IsRestoring || Time.timeScale<=0 || Time.unscaledTime<retry)return;
                retry=Time.unscaledTime+1;
                if(CoopRoom.Guest) CoopRoom.Current.SendFortune(0,-1);
                else Place();
                return;
            }
            if(N(7)>0 && !CoopRoom.Guest && hp.IsTargetable && (pulse-=Time.deltaTime)<=0)
            {
                pulse=5;
                var rt=NativeHordeRuntime.ActiveRun;
                if(rt)rt.Enemies?.Purify(N(7),gameObject);
            }
            int nearest=-1;
            if(CanPlay && (!panels || !panels.BlocksGameplay))
                for(int i=0;i<6;i++)
                    if(Book.rolls[i]==0 && (points[i]-transform.position).sqrMagnitude<10f){nearest=i;break;}
            view.Prompt(nearest>=0);
            if(nearest<0 || Keyboard.current?.eKey.wasPressedThisFrame!=true)return;
            if(CoopRoom.Guest) CoopRoom.Current.SendFortune(1,nearest);
            else Roll(nearest);
        }

        internal void Roll(int id)
        {
            if(!CanPlay || id<0 || id>=6 || Book.rolls[id]!=0 || CoopRoom.Guest)return;
            int code=Random.Range(1,5)+10*Random.Range(5,9);
            if(Random.value<.1f)code+=Random.value<.5f ? 100+Random.Range(0,ChaosBlessing.Pool.Length)*10000 : Random.Range(2,6)*100;
            if(CoopRoom.Playing && CoopRoom.Current.FortunePeer && !CoopRoom.Current.SendFortune(2,id,code))return;
            Begin(id,code);
        }

        internal void Apply(int id,int code)
        {
            if(!FortuneLedger.Valid(code)||Book.rolls[id]!=0)return;
            float oldHp=EnemyHP,oldSpeed=EnemySpeed;
            int a=Armor,r=Resist;
            Book.rolls[id]=code;
            Book.Count(code);
            stats.FortuneChanged(code/100%100==1?code/10000:-1);
            if(code/10%10==7 && stamina)stamina.GainFortuneStamina();
            var rt=NativeHordeRuntime.ActiveRun;
            if(rt)rt.Enemies?.ApplyFortune(EnemyHP/oldHp,EnemySpeed/oldSpeed,Armor-a,Resist-r);
            if(machines[id])machines[id].SetActive(false);
            GameSaveHost.RequestCheckpoint();
        }

        internal void Begin(int id,int code)
        {
            if(active>=0 || !ready || (uint)id>=points.Length || !FortuneLedger.Valid(code))return;
            if(Book.rolls[id]!=0)
            {
                if(CoopRoom.Guest && Book.rolls[id]==code)CoopRoom.Current.SendFortune(3,id);
                return;
            }
            active=id;clock=0;otherDone=sent=finished=false;
            speed=Time.timeScale>0 ? Time.timeScale : 1;
            Time.timeScale=0;
            Apply(id,code);
            view.Begin(code,Book.counts);
        }

        internal void GuestDone(int id){if(active==id)otherDone=true;}
        internal void Release(int id){if(active==id)End();}
        void Advance()
        {
            Time.timeScale=0;
            clock+=Time.unscaledDeltaTime;
            if(!finished)finished=view.Animate(clock);
            if(!finished)return;
            // A peer may have missed the start while changing scenes.
            if(clock>=15f)
            {
                if(CoopRoom.Playing && !CoopRoom.Guest)CoopRoom.Current.SendFortune(4,active);
                End();
                return;
            }
            if(!CoopRoom.Playing || !CoopRoom.Current.FortunePeer){End();return;}
            if(CoopRoom.Guest)
            {
                if(!sent)sent=CoopRoom.Current.SendFortune(3,active);
            }
            else if(otherDone && CoopRoom.Current.SendFortune(4,active))End();
        }

        void End()
        {
            if(active<0)return;
            active=-1;
            if(Time.timeScale==0)Time.timeScale=speed;
            view.End(Book.counts);
        }

        void OnDestroy()
        {
            if(stamina)stamina.Spent-=Spent;
            if(Current==this){End();Current=null;}
            view?.Dispose();
        }
    }
}
