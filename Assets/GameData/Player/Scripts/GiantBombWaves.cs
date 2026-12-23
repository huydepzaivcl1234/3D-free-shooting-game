using System.Collections.Generic;
using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed class GiantBombWaves
    {
        private sealed class Wave
        {
            public Vector3 center;
            public float radius,damage;
            public readonly List<CharacterHealth> targets=new();
            public readonly HashSet<CharacterHealth> hordeAtLaunch = new();
            public readonly List<EnemyUnit> nearbyHorde = new(32);
            public readonly HashSet<CharacterHealth> hit=new();
        }
        public static bool ApplyingDamage { get; private set; }
        private readonly BlueGunUpgradeData data;
        private readonly GameObject owner;
        private readonly List<Wave> active=new();
        private readonly Stack<Wave> pool=new();
        public int WavesStarted { get; private set; }
        public GiantBombWaves(BlueGunUpgradeData settings,GameObject source){data=settings;owner=source;}
        public void Play(Vector3 center,float damage)
        {
            var wave = pool.Count > 0 ? pool.Pop() : new Wave();
            wave.center=center;wave.radius=0;wave.damage=Mathf.Max(0,damage);wave.hit.Clear();wave.targets.Clear();
            wave.hordeAtLaunch.Clear();
            foreach (var target in CharacterHealth.ActiveMonsters)
            {
                if (target && SurvivorTargetQuery.UsesGrid(target)) wave.hordeAtLaunch.Add(target);
                else wave.targets.Add(target);
            }
            // The carrier can die/disable its health during this damage event; its center still emits the wave.
            active.Add(wave);WavesStarted++;
        }
        public void Step(float dt)
        {
            if(dt<=0)return;
            for(int n=active.Count-1;n>=0;n--)
            {
                var wave=active[n];float previous=wave.radius;
                wave.radius=Mathf.Min(data.giantBomb.giantBombRadius,wave.radius+Mathf.Max(.1f,data.giantBomb.giantBombWaveSpeed)*dt);
                foreach (var victim in wave.targets) TryDamage(wave, victim, previous);
                if (wave.hordeAtLaunch.Count > 0)
                {
                    float outer = Mathf.Min(data.giantBomb.giantBombRadius, wave.radius + data.giantBomb.giantBombWidth);
                    SurvivorTargetQuery.CollectHorde(wave.nearbyHorde, wave.center, outer, planar: true);
                    foreach (var unit in wave.nearbyHorde)
                    {
                        var victim = unit && unit.Bridge ? unit.Bridge.Health : null;
                        if (victim && wave.hordeAtLaunch.Contains(victim)) TryDamage(wave, victim, previous);
                    }
                    wave.nearbyHorde.Clear();
                }
                if(wave.radius>=data.giantBomb.giantBombRadius)Release(n);
            }
        }
        private void TryDamage(Wave wave, CharacterHealth victim, float previous)
        {
            if (!victim || !victim.isActiveAndEnabled || victim.Health <= 0f || wave.hit.Contains(victim)) return;
            Vector3 delta = victim.transform.position - wave.center;
            if (Mathf.Abs(delta.y) > data.giantBomb.giantBombVerticalRange) return;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance > data.giantBomb.giantBombRadius || distance > wave.radius + data.giantBomb.giantBombWidth ||
                distance < previous - data.giantBomb.giantBombWidth) return;
            wave.hit.Add(victim);
            ApplyingDamage = true;
            try { victim.DealDamage(wave.damage, data.giantBomb.giantBombDamageType, owner); }
            finally { ApplyingDamage = false; }
        }

        private void Release(int n)
        {
            var wave = active[n];
            wave.targets.Clear();
            wave.hordeAtLaunch.Clear();
            wave.nearbyHorde.Clear();
            wave.hit.Clear();
            pool.Push(wave);
            active.RemoveAt(n);
        }
        public void Clear(){while(active.Count>0)Release(active.Count-1);}
        public void Dispose(){Clear();pool.Clear();}
    }
}
