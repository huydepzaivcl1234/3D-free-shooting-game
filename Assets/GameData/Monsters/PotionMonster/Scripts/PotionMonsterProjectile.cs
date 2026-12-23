using UnityEngine;
namespace MiningSimulator.Ores
{
    public sealed class PotionMonsterProjectile : MonoBehaviour,IPooledProjectile
    {
        private MushroomMonster owner;
        private CharacterHealth victim;
        private PotionMonsterData data;
        private Vector3 start;
        private float age;
        private float yellowDamage;
        private int kind;
        private bool resolved;
        private MonsterThrowLanding landing;
        private MonsterAttackWarning warning;
        private uint ownerLease, victimLease;
        public void Launch(MushroomMonster attacker,CharacterHealth target,int potion){owner=attacker;victim=target;ownerLease=owner&&owner.Health?owner.Health.PoolLease:0;victimLease=victim?victim.PoolLease:0;data=attacker.SpeciesData as PotionMonsterData;start=transform.position;age=0;kind=potion;yellowDamage=data?data.YellowDamage(attacker.Level):0;resolved=false;PotionMonsterAbility.FitPotion(gameObject,data?data.potionSize:.24f);
            landing=default;
            if(kind!=0&&victim&&!victim.IsMonster&&!attacker.IsSupportAlly)
                resolved=!MonsterThrowLanding.TryLock(victim,out landing)||!landing.Show(gameObject,ref warning);
        }
        private void Update(){if(!RuneStation.PlayerUsesRuneTime&&Step(Time.deltaTime))SceneProjectilePool.Release(gameObject);}
        public bool Step(float seconds){
            if(resolved||!data||!victim||victim.PoolLease!=victimLease||!victim.IsTargetable)return true;
            if(owner&&owner.Health&&owner.Health.PoolLease!=ownerLease)owner=null;
            age+=Mathf.Max(0,seconds);float t=Mathf.Clamp01(age/Mathf.Max(.1f,data.flightSeconds));
            Vector3 end;
            if(landing.IsSet)end=landing.End;
            else{
                var collider=victim.GetComponent<Collider>();
                end=collider&&collider.enabled?collider.bounds.center:victim.transform.position+Vector3.up*.5f;
            }
            Vector3 next=Vector3.Lerp(start,end,t)+Vector3.up*(4*data.arcHeight*t*(1-t));
            if(landing.IsSet&&MonsterThrowLanding.Blocked(transform.position,next))return true;
            transform.position=next;transform.Rotate(Vector3.right,360*seconds,Space.Self);
            if(landing.IsSet)warning.SetProgress(t);
            if(t<1)return false;resolved=true;
            if(landing.IsSet&&!landing.Contains(victim))return true;
            if(kind==0)victim.Heal(data.healingFlat+victim.MaxHealth*data.healingMaxHealthPercent*.01f);
            else if (owner && (owner.IsSupportAlly || victim.IsMonster)) owner.ApplyProjectileHit(victim);
            else if(!victim.IsMonster){var effect=victim.GetComponent<PotionPlayerEffect>();if(!effect)effect=victim.gameObject.AddComponent<PotionPlayerEffect>();if(kind==1)effect.ApplyRed(data,owner?owner.gameObject:null);else effect.ApplyYellow(data,owner?owner.Level:1,owner?owner.gameObject:null,yellowDamage);}
            return true;
        }
        public void ResetForPool(){owner=null;victim=null;data=null;age=0;resolved=false;landing=default;if(warning)warning.Hide();}
        private void OnDisable()=>ResetForPool();
    }
}
