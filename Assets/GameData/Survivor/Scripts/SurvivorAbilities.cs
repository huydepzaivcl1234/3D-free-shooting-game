using System.Collections.Generic;
using UnityEngine;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    [DisallowMultipleComponent]
    public sealed partial class SurvivorAbilities : MonoBehaviour
    {
        private PlayerStats stats;
        private CharacterHealth health;
        private SurvivorAutoCombat combat;
        private int shieldLevel, incomingHits, orbHits, orbBurstsPending;
        private bool processing;
        private float shield, shieldDelay, lifeTimer, auraTimer, invulnTimer, invulnerable;
        private float recoveryCooldown, recoveryRemaining, recoveryPerSecond, defenseDecay, lastIncoming;
        private readonly Dictionary<CharacterHealth,float> attackers=new();
        private readonly List<CharacterHealth> scratch=new(256);
        private readonly List<CharacterHealth> orbTargets = new(128);
        private readonly List<EnemyHandle> nativeOrbTargets = new(NativeHordeRuntime.DefaultCapacity);
        private GameObject auraEffect,shieldEffect;
        public SurvivorAbilityData Settings=>stats?stats.AbilityData:SurvivorAbilityData.Fallback;
        public float Shield=>shield;
        private bool ShieldVisible => shield > 0f || (stats?.Support?.TemporaryShield ?? 0f) > 0f || Invulnerable;
        internal void ScaleSupportShield(float multiplier) => shield *= multiplier;
        public float ShieldRecoveryRemaining=>shieldDelay;
        public float MaxShield=>Level(SurvivorUpgradeId.Shield)>0?(health.MaxHealth*Settings.uncommon.shield.maxHealthPercent*.01f+Settings.uncommon.shield.flatShield.At(Level(SurvivorUpgradeId.Shield)))*(stats?.Support?.ShieldStrengthMultiplier??1f):0;
        public float DefenseBonus=>ArmorBonus;
        public float MissingHealthDefenseBonus=>Level(SurvivorUpgradeId.MissingHealthArmor)>0&&health&&health.Health>0?Mathf.Floor(Mathf.Max(0,health.MaxHealth-health.Health)/Mathf.Max(.01f,Settings.epic.missingHealthArmor.missingHealthPerStack))*Settings.epic.missingHealthArmor.defensesPerStack.At(Level(SurvivorUpgradeId.MissingHealthArmor)):0;
        public float ArmorBonus=>MissingHealthDefenseBonus+(Level(SurvivorUpgradeId.ReactiveArmor)>0?attackers.Count*Settings.rare.reactiveArmor.armorPerEnemy:0);
        public float MagicResistanceBonus=>MissingHealthDefenseBonus+(Level(SurvivorUpgradeId.ReactiveArmor)>0?attackers.Count*Settings.rare.reactiveArmor.magicResistancePerEnemy:0);
        public bool Invulnerable=>invulnerable>0;
        public float AuraRadius
        {
            get
            {
                float radius = stats && stats.CoreData && stats.CoreData.aura
                    ? (stats.CoreData.aura.radius + stats.UpgradeBonus(SurvivorUpgradeId.AuraSize)) * stats.WeaponSizeMultiplier
                    : Mathf.Max(0, Settings.uncommon.aura.radius.At(Level(SurvivorUpgradeId.Aura)));
                if (!combat) return radius;
                return stats && stats.CoreData && stats.CoreData.aura
                    ? radius * combat.AttackRangeMultiplier : combat.WeaponReach(radius);
            }
        }
        private int Level(SurvivorUpgradeId id)=>stats?stats.UpgradeLevel(id):0;
        private int RollAbilityRepeat()
        {
            int level = PlayerSupportUpgrades.For(stats)?.Level(SupportUpgradeId.RepeatAbility) ?? 0;
            return level > 0 && Random.value < .5f ? level : 0;
        }

        private static float RepeatedAbilityDamage(float damage, int level) => damage * .1f + 10f * (level - 1);

        private void Awake()
        {
            stats = GetComponent<PlayerStats>();
            health = GetComponent<CharacterHealth>();
            combat = GetComponent<SurvivorAutoCombat>();
            if (stats && stats.CoreData && stats.CoreData.aura) InitializeAuraRing();
        }
        private void OnEnable(){CharacterHealth.AnyDamaged+=OnDamage;HordeDataWorld.HostileDamaged+=OnNativeDamage;CharacterHealth.AnyDied+=OnDeath;MonsterKillCredit.Defeated+=OnAppetiteKill;}
        private void Start(){ResetLife();if(health&&health.HealthBar&&!GetComponent<PlayerShieldBar>())gameObject.AddComponent<PlayerShieldBar>();}
        public void ResetLife(){ResetStamina();ResetCube();ResetBomb();shieldLevel=Level(SurvivorUpgradeId.Shield);shield=MaxShield;shieldDelay=lifeTimer=auraTimer=invulnTimer=invulnerable=recoveryCooldown=recoveryRemaining=0;incomingHits=orbHits=orbBurstsPending=0;attackers.Clear();}
        private void OnDisable(){ResetCube();ResetBomb();CharacterHealth.AnyDamaged-=OnDamage;HordeDataWorld.HostileDamaged-=OnNativeDamage;CharacterHealth.AnyDied-=OnDeath;MonsterKillCredit.Defeated-=OnAppetiteKill;attackers.Clear();if(auraEffect)auraEffect.SetActive(false);if(shieldEffect)shieldEffect.SetActive(false);}
        private void Update()
        {
            if(!health||health.Health<=0){ResetStamina();ResetCube();ResetBomb();if(auraEffect)auraEffect.SetActive(false);if(shieldEffect)shieldEffect.SetActive(false);return;}
            TickBombEffects(Time.deltaTime);
            if(!combat||!combat.CanAttack)return;
            Tick(Time.deltaTime);
        }
        private void Tick(float dt)
        {
            int lv=Level(SurvivorUpgradeId.Shield);
            if(lv!=shieldLevel){shieldLevel=lv;shield=MaxShield;shieldDelay=0;}
            if(shieldDelay>0){shieldDelay=Mathf.Max(0,shieldDelay-dt);if(shieldDelay==0)shield=MaxShield;}
            shield=Mathf.Min(shield,MaxShield);
            invulnerable=Mathf.Max(0,invulnerable-dt);
            lv=Level(SurvivorUpgradeId.Invulnerability);
            if(lv>0){invulnTimer+=dt;if(invulnTimer>=Mathf.Max(.01f,Mathf.Max(Settings.uncommon.invulnerability.minimumCooldown,Settings.uncommon.invulnerability.cooldown.At(lv)))){invulnTimer=0;invulnerable=Settings.uncommon.invulnerability.duration;}}
            lv=Level(SurvivorUpgradeId.LifeSpring);
            if(lv>0){lifeTimer+=dt;var h=Settings.common.lifeSpring;float interval=Mathf.Max(.01f,h.interval);if(lifeTimer>=interval){lifeTimer-=interval;health.Regenerate(h.flatHealing.At(lv)+h.maxHealthPercent*.01f*health.MaxHealth);}}
            recoveryCooldown=Mathf.Max(0,recoveryCooldown-dt);
            lv=Level(SurvivorUpgradeId.EmergencyHeal);
            if(lv>0&&recoveryCooldown==0&&health.Health<=health.MaxHealth*Settings.rare.emergencyHeal.healthThresholdPercent*.01f){var e=Settings.rare.emergencyHeal;recoveryRemaining=Mathf.Max(.01f,e.duration);recoveryPerSecond=health.MaxHealth*e.healMaxHealthPercent*.01f/recoveryRemaining;recoveryCooldown=Mathf.Max(.01f,Mathf.Max(e.minimumCooldown,e.cooldown.At(lv)));}
            if(recoveryRemaining>0){float step=Mathf.Min(dt,recoveryRemaining);recoveryRemaining-=step;health.Heal(recoveryPerSecond*step);}
            if(attackers.Count>0&&Time.time-lastIncoming>=Settings.rare.reactiveArmor.quietTime){defenseDecay+=dt;if(defenseDecay>=Mathf.Max(.01f,Settings.rare.reactiveArmor.decayInterval)){defenseDecay-=Mathf.Max(.01f,Settings.rare.reactiveArmor.decayInterval);CharacterHealth remove=null;bool found=false;foreach(var pair in attackers)if(!pair.Key||Time.time-pair.Value>=Settings.rare.reactiveArmor.quietTime){remove=pair.Key;found=true;break;}if(found)attackers.Remove(remove);}}
            FireOrbBarrage();
            TickAura(dt);
            SurvivorLoopVfx.Set(ref shieldEffect,Settings.uncommon.shield.visual,transform,ShieldVisible);
            TickStamina(dt);
            stats?.CheckAppetiteThreshold();
            TickCube(dt);
            TickBomb(dt);
        }
        private void TickAura(float dt)
        {
            var weapon = stats && stats.CoreData ? stats.CoreData.aura : null;
            int level = weapon ? stats.AuraLevel : Level(SurvivorUpgradeId.Aura);
            var visual = weapon ? weapon.visual : Settings.uncommon.aura.visual;
            float radius = AuraRadius;
            if (level > 0)
            {
                float interval = Mathf.Max(.01f, weapon ? weapon.tickSeconds /
                    (1f + stats.UpgradeBonus(SurvivorUpgradeId.BlessAttackSpeed) * .01f) : Settings.uncommon.aura.tickInterval);
                auraTimer += dt;
                if (auraTimer >= interval)
                {
                    auraTimer -= interval;
                    float damage = weapon ? weapon.damage + stats.UpgradeBonus(SurvivorUpgradeId.AuraDamage)
                        : Settings.uncommon.aura.damage.At(level);
                    var damageType = weapon ? weapon.damageType : CombatDamageType.Magic;
                    var point = transform.position;
                    if (weapon) ForestPots.Active?.Strike(point, point, radius);
                    Targets(scratch, point, radius, true);
                    foreach (var target in scratch)
                        if (target && target.IsTargetable) target.DealPeriodicDamage(damage, damageType, gameObject, weaponHit: weapon);
                    var native = NativeHordeRuntime.ActiveRun;
                    if (native) native.DamageArea(point, radius, damage, damageType, gameObject,
                        planar: true, rollCrit: true, weaponHit: weapon);
                }
            }
            bool showPrefab = level > 0 && (!weapon || auraRing == null) && visual != null;
            SurvivorLoopVfx.Set(ref auraEffect, visual, transform, showPrefab,
                visual != null ? radius / Mathf.Max(.01f, visual.referenceRadius) : 1f);
        }

        public float ReceiveHit(float amount,GameObject source)
        {
            if(amount<=0||!health||health.Health<=0||Invulnerable)return 0;
            amount *= IncomingStaminaMultiplier();
            var attacker=source?source.GetComponentInParent<CharacterHealth>():null;
            if(attacker&&attacker.IsMonster){lastIncoming=Time.time;defenseDecay=0;if(Level(SurvivorUpgradeId.ReactiveArmor)>0)attackers[attacker]=Time.time;incomingHits++;}
            var retaliation = Settings.rare.retaliate;
            if (incomingHits >= Mathf.Max(1, retaliation.incomingHits))
            {
                incomingHits = 0;
                int level = Level(SurvivorUpgradeId.Retaliate);
                var target = level > 0 ? Nearest(transform.position, retaliation.range, null) : null;
                if (target)
                {
                    float damage = retaliation.armorPercent * .01f * health.Armor +
                        retaliation.magicResistancePercent * .01f * health.MagicResistance + retaliation.flatDamage.At(level);
                    int repeat = RollAbilityRepeat();
                    target.DealDamage(damage, CombatDamageType.Physical, gameObject);
                    if (repeat > 0 && target.IsTargetable)
                        target.DealDamageWithTrueBonus(RepeatedAbilityDamage(damage, repeat), CombatDamageType.Physical,
                            gameObject, 0, abilityProc: true);
                }
            }
            float absorbed=Mathf.Min(shield,amount);shield-=absorbed;
            if (absorbed > 0 && shield <= 0)
            {
                shieldDelay = Settings.uncommon.shield.brokenRecovery;
                if (shieldDelay <= 0) shield = MaxShield;
                stats?.Support?.BurstShield();
            }
            return amount-absorbed;
        }
        private void OnDamage(CharacterHealth victim,float dealt,GameObject source,bool basic,CombatDamageType type)
        {
            if (victim == health && dealt > 0f) RecordStaminaLoss(dealt);
            if(!isActiveAndEnabled||!victim||!victim.IsMonster||source!=gameObject||dealt<=0)return;
            RecordBombHit(victim.transform.position);
            if(processing)return;
            processing=true;
            try{
                int weaken=Level(SurvivorUpgradeId.Weaken),air=Level(SurvivorUpgradeId.Airborne);
                if(victim.IsTargetable&&(weaken>0||air>0)){
                    var status=victim.GetComponent<SurvivorEnemyStatus>();if(!status)status=victim.gameObject.AddComponent<SurvivorEnemyStatus>();
                    if(weaken>0)status.Weaken(Settings.rare.weaken.damageReduction.At(weaken),Settings.rare.weaken.duration);
                    if(air>0 && !victim.IsBurnDamage && !victim.IsAbilityProcDamage)status.RecordHit(this,air);
                }
                if(basic){
                    int armor=Level(SurvivorUpgradeId.ArmorStrike);
                    if(armor>0&&victim.IsTargetable)victim.DealDamage(Settings.common.armoredStrike.flatDamage.At(armor)+Settings.common.armoredStrike.armorPercent*.01f*health.Armor+Settings.common.armoredStrike.magicResistancePercent*.01f*health.MagicResistance,CombatDamageType.Physical,gameObject);

                }
                if (!victim.IsAbilityProcDamage) RecordOrbHit();
            }finally{processing=false;}
        }
        private void OnNativeDamage(Vector3 point, float amount, GameObject source, bool abilityProc)
        {
            if (source != gameObject || amount <= 0f) return;
            RecordBombHit(point);
            if (!abilityProc) RecordOrbHit();
        }

        private void RecordOrbHit()
        {
            if (Level(SurvivorUpgradeId.OrbBarrage) <= 0 || ++orbHits < Mathf.Max(1, Settings.common.orbBarrage.hitsRequired))
                return;
            orbHits = 0;
            orbBurstsPending++;
        }

        private void FireOrbBarrage()
        {
            if (orbBurstsPending <= 0) return;
            orbBurstsPending--;
            var rule = Settings.common.orbBarrage;
            float range = combat.WeaponReach(rule.range);
            var native = NativeHordeRuntime.ActiveRun;
            if (native) native.QuerySphere(transform.position, range, nativeOrbTargets);
            Targets(orbTargets, transform.position, range);
            int targets = orbTargets.Count + nativeOrbTargets.Count;
            if (targets > 0)
            {
                int count = Mathf.Clamp(rule.orbCount, 1, 99);
                int repeat = RollAbilityRepeat();
                float damage = rule.damage.At(Level(SurvivorUpgradeId.OrbBarrage));
                for (int i = 0; i < count; i++) LaunchOrb(i, damage);
                if (repeat > 0)
                    for (int i = 0; i < count; i++) LaunchOrb(i, RepeatedAbilityDamage(damage, repeat));

                void LaunchOrb(int index, float amount)
                {
                    int selected = Random.Range(0, targets);
                    if (selected < orbTargets.Count)
                    {
                        var target = orbTargets[selected];
                        combat.Launch(target, amount, true, CombatDamageType.Physical, false,
                            combat.BonusProjectileOrigin(index, count, target), true);
                        return;
                    }

                    var handle = nativeOrbTargets[selected - orbTargets.Count];
                    if (!native.TryHitCenter(handle, out var point)) return;
                    Vector3 origin = combat.BonusProjectileOrigin(index, count, null);
                    float speed = combat.ProjectileSpeed;
                    native.Fire(origin, point - origin, speed, combat.ProjectileRadius, amount,
                        Mathf.Max(.2f, range / Mathf.Max(.1f, speed) + .25f), gameObject,
                        impact: new ProjectileManager.Impact { abilityProc = true, homingTarget = handle }, energyOrb: true);
                }
            }
            orbTargets.Clear();
            nativeOrbTargets.Clear();
        }

        public void ProjectileHit(CharacterHealth target,float originalDamage,float dealt,bool secondary,bool canBounce,Vector3 hitPoint,ProjectileElement element=ProjectileElement.None)
        {
            if(target&&target.IsTargetable){
                int burn=Level(SurvivorUpgradeId.Burn),frost=Level(SurvivorUpgradeId.Frostbite);
                if(element==ProjectileElement.Fire&&burn>0){var b=Settings.common.ignite;target.ApplyBurn(b.flatDamage.At(burn)+b.enemyMaxHealthPercent*.01f*target.MaxHealth,Mathf.Max(.1f,b.tickInterval),Mathf.Max(.01f,b.duration),gameObject);}
                if(element==ProjectileElement.Ice&&frost>0){var status=target.GetComponent<SurvivorEnemyStatus>();if(!status)status=target.gameObject.AddComponent<SurvivorEnemyStatus>();var rule=Settings.epic.frostbite;if(status.Chill(rule.slowPercent,rule.damageTakenPercent.At(frost),rule.duration,rule.tint))combat.PlayFrostbite(target.transform.position);}
            }
            if (!secondary)
            {
                float leech = dealt * (stats ? stats.UpgradeBonus(SurvivorUpgradeId.LifeSteal) : 0) * .01f;
                health.Heal(leech);
                stats?.Support?.RecordLifesteal(leech);
            }
            if((!secondary||element!=ProjectileElement.None)&&canBounce){
                int split=Level(SurvivorUpgradeId.SplitShot);
                if(split>0){var other=Nearest(hitPoint,combat.AttackRange,target);if(other)combat.Launch(other,Settings.common.chainShot.baseDamagePercent*.01f*combat.BaseDamage+Settings.common.chainShot.flatDamage.At(split),true,CombatDamageType.Physical,false,hitPoint,element:element);}
            }
            int lv=Level(SurvivorUpgradeId.Ricochet);
            if(lv>0&&canBounce){var other=Nearest(hitPoint,combat.AttackRange,target);if(other)combat.Launch(other,Settings.uncommon.ricochet.baseDamagePercent*.01f*combat.BaseDamage+Settings.uncommon.ricochet.flatDamage.At(lv),true,CombatDamageType.Physical,false,hitPoint,element:element);}
        }
        private void OnDeath(CharacterHealth victim,GameObject source)
        {
            // A dead attacker keeps its granted stack until the normal decay window.

            if(!isActiveAndEnabled||!victim||!victim.IsMonster||source!=gameObject||!stats)return;
            var monster=victim.GetComponent<MushroomMonster>();
            if((monster&&monster.IsBoss)||victim.GetComponent<GodBossController>())stats.RecordBossKill();
        }
        public static CharacterHealth Nearest(Vector3 point, float range, CharacterHealth exclude) =>
            SurvivorTargetQuery.Nearest(point, range, exclude);

        private static void Targets(List<CharacterHealth> list, Vector3 point, float range, bool planar = false) =>
            SurvivorTargetQuery.Collect(list, point, range, planar);
        private void OnDestroy(){DisposeAuraRing();DestroyCube();DestroyBomb();if(auraEffect)Destroy(auraEffect);if(shieldEffect)Destroy(shieldEffect);}
    }
}
