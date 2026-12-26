using System;
using UnityEngine;
using GameData.Player.Script;

namespace MiningSimulator.Ores
{
    [Serializable]
    internal sealed class FortuneLedger
    {
        public int[] rolls = new int[6];
        public float spent;
        [NonSerialized] public int[] counts = new int[13];
        internal void Rebuild()
        {
            if (rolls == null || rolls.Length != 6) rolls = new int[6];
            counts = new int[13];
            foreach(int code in rolls) if(Valid(code)) Count(code);
        }
        internal static bool Valid(int code) => code > 0 && code % 10 is >=1 and <=4 &&
            code/10%10 is >=5 and <=8 && code/100%100 <= 5 && code/10000 < ChaosBlessing.Pool.Length;
        internal void Count(int code)
        {
            counts[code%10-1]++;
            counts[code/10%10-1]++;
            int bonus = code/100%100;
            if(bonus>0) counts[7+bonus]++;
        }
    }

    public sealed partial class PlayerStats
    {
        internal FortuneLedger fortune = new();
        internal void FortuneChanged(int chaosIndex=-1)
        {
            dirty=true;
            if(chaosIndex<0) return;
            var roll=new ChaosBlessing.Roll(chaosIndex,0);
            upgradeTotals[(int)roll.Stat]+=roll.Amount;
            chaosTotals[roll.Index]+=roll.Amount;
            ApplyBodySize();
        }
    }

    internal sealed partial class HordeDataWorld
    {
        internal void ApplyFortune(float hp,float speed,int extraArmor,int extraResistance)
        {
            for(int i=0;i<Count;i++)
            {
                if(affiliations[i]!=0) continue;
                currentHPs[i]*=hp;
                maxHPs[i]*=hp;
                if(handles[i].Equals(activeSkull)) skullHealth*=hp;
                speedMultipliers[i]*=speed;
                armor[i]+=extraArmor;
                resistance[i]+=extraResistance;
                PrepareDefense(i);
            }
        }

        internal void Purify(int stacks,GameObject source)
        {
            int total=0, index=-1;
            CharacterHealth legacy=null;
            foreach(var h in CharacterHealth.ActiveLegacyMonsters)
                if(h && !h.IsSupportAlly && h.IsTargetable && h.CombatEnabled && UnityEngine.Random.Range(0,++total)==0) legacy=h;
            for(int i=0;i<Count;i++)
                if(affiliations[i]==0 && currentHPs[i]>0 && UnityEngine.Random.Range(0,++total)==0) index=i;
            if(index>=0)
            {
                bool boss=handles[index].Equals(activeSkull) || variants[index] is StageEnemyVariant.EliteBoss or StageEnemyVariant.Miniboss or StageEnemyVariant.PortalBoss;
                float loss=maxHPs[index]*(boss?.01f:.15f)*stacks;
                ApplyHit(singleHit,index,handles[index],loss,CombatDamageType.True,source,default,0,true,false,false,null,false,out _,loss);
            }
            else if(legacy)
            {
                bool boss=legacy.GetComponent<GodBossController>() || legacy.GetComponent<FoeBossController>() ||
                    (legacy.TryGetComponent<MushroomMonster>(out var m) && m.IsBoss);
                float loss=legacy.MaxHealth*(boss?.01f:.15f)*stacks;
                legacy.DealDamageWithTrueBonus(loss,CombatDamageType.True,source,0,periodic:true,exactLoss:loss);
            }
        }
    }
}
