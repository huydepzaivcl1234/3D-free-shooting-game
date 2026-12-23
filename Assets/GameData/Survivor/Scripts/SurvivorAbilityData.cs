using System;
using System.Globalization;
using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName="Survivor/Ability Balance")]
    public sealed class SurvivorAbilityData : ScriptableObject
    {
        [Serializable] public struct Scaling
        {
            [InspectorName("Starting Value (Level 1)")] public float baseValue;
            [InspectorName("Added Per Upgrade")] public float perLevel;
            public Scaling(float basis,float growth){baseValue=basis;perLevel=growth;}
            public float At(int level)=>baseValue+perLevel*Mathf.Max(0,Mathf.Clamp(level,1,SurvivorUpgradeData.LevelCap)-1);
            public override string ToString() => perLevel == 0 ? N(baseValue) :
                string.Format(MiningLocalization.TextKey("ABILITY_GROWTH", "{0} ({1}{2} per upgrade)"),
                    N(baseValue), perLevel < 0 ? "-" : "+", N(Mathf.Abs(perLevel)));
        }
        [Serializable] public class Ability {public string title;}
        [Serializable] public sealed class LoopVisual
        {
            public GameObject prefab;
            [Tooltip("Follow the visible body, including airborne animation offsets (Ignite).")] public bool followBodyBounds;
            [Tooltip("Keep orientation and meter scale independent of actor rotation and size (Aura).")] public bool worldSpace;
            public Vector3 offset;
            public Vector3 scale=Vector3.one;
            [Min(.01f),Tooltip("Authored radius of the prefab. Aura scales horizontally to match its actual damage radius.")] public float referenceRadius=1;
        }
        [Serializable] public sealed class ArmoredStrike : Ability {public Scaling flatDamage=new(5,1);[Min(0)] public float armorPercent=2,magicResistancePercent=2;}
        [Serializable] public sealed class Healing : Ability {[Min(.01f)]public float interval=5;public Scaling flatHealing=new(1,5);[Min(0)]public float maxHealthPercent=5;}
        [Serializable] public sealed class Power : Ability {public Scaling flatDamage=new(1,.5f);[Min(0)]public float bonusAttackDamagePercent=20;}
        [Serializable] public sealed class Ignite : Ability {public AudioClip[] sounds=Array.Empty<AudioClip>();[Range(0,1)]public float volume=.65f;public Scaling flatDamage=new(.25f,1f);[Min(0)] public float enemyMaxHealthPercent=.5f;[Min(.1f)]public float tickInterval=.25f;[Min(.01f)]public float duration=3;}
        [Serializable] public sealed class Shield : Ability {public LoopVisual visual=new();[Min(0)]public float maxHealthPercent=15;public Scaling flatShield=new(10,10);[Min(0)]public float brokenRecovery=15;}
        [Serializable] public sealed class Airborne : Ability {[Min(1)]public int requiredHits=10;[Min(.01f)]public float hitWindow=3,height=4,flightDuration=1.2f;[Min(0)]public float enemyMaxHealthPercent=1;[Min(0),Tooltip("Per enemy, after landing. Hits during cooldown do not build a combo.")]public float cooldown=3;public Scaling landingDamage=new(5,5);}
        [Serializable] public sealed class Invulnerability : Ability {public Scaling cooldown=new(50,-.25f);[Min(.01f)]public float minimumCooldown=1,duration=1;}
        [Serializable] public sealed class AdaptiveArmor : Ability {[Min(0)]public float armorPerEnemy=1,magicResistancePerEnemy=1;[Min(.01f)]public float quietTime=2,decayInterval=1;}
        [Serializable] public sealed class Weaken : Ability {public Scaling damageReduction=new(1,1);[Min(.01f)]public float duration=3;}
        [Serializable] public sealed class Recovery : Ability {[Range(0,100)]public float healthThresholdPercent=30;[Min(0)]public float healMaxHealthPercent=50;[Min(.01f)]public float duration=3,minimumCooldown=1;public Scaling cooldown=new(70,-.3f);}
        [Serializable] public sealed class Retaliate : Ability {[Min(1)]public int incomingHits=5;[Min(.01f)]public float range=6;[Min(0)]public float armorPercent=15,magicResistancePercent=15;public Scaling flatDamage=new(1,1);}
        [Serializable] public sealed class Orbs : Ability {[Min(1)]public int hitsRequired=5,orbCount=5;[Min(.1f)]public float range=7;public Scaling damage=new(1,1);}
        [Serializable] public sealed class TrueShots : Ability {public Scaling projectileCount=new(1,1);[Min(0)]public float attackDamagePercent=5;}
        [Serializable] public sealed class Titan : Ability {[Min(0)]public float maxHealthPercent=35,sizePercent=15,physicalDamagePercent=15;public Scaling flatHealth=new(1,1);}
        [Serializable] public sealed class MissingHealthDefense : Ability {[Min(.01f)]public float missingHealthPerStack=10;public Scaling defensesPerStack=new(1,1);}
        [Serializable] public sealed class Cube : Ability {
            public AudioClip launchSound;
            public AudioClip[] impactSounds=Array.Empty<AudioClip>();
            [Range(0,1)]public float launchVolume=.8f,impactVolume=.85f;
            [Min(.1f)]public float chargeSeconds=10;
            public Scaling damage=new(100,10),radius=new(1,.25f),sizePercent=new(0,1);
            [Min(.01f)]public float fullSize=.65f,startingSize=.1f;
            public Vector3 chargeOffset=new(.8f,1f,0);
            [Min(1)]public float chargeSizeDivisor=8;
            [Min(0)]public float rotationDegreesPerSecond=36;
            public Color color=new(.65f,.4f,1);
            public MiningSimulator.Ores.CombatDamageType damageType=MiningSimulator.Ores.CombatDamageType.Magic;
        }
        [Serializable] public sealed class Epic
        {
            public TrueShots trueBarrage=new(){title="True Barrage"};
            public Titan titanBlessing=new(){title="Titan's Blessing"};
            public MissingHealthDefense missingHealthArmor=new(){title="Last Stand"};
            public Cube chargedCube=new(){title="Arcane Cube"};
        }

        [Serializable] public sealed class Bomb : Ability
        {
            [Min(1)] public int requiredHits = 100;
            public Scaling damage = new(100, 10);
            [Min(0)] public float enemyMaxHealthPercent = 25;
            public CombatDamageType damageType = CombatDamageType.Magic;
            [Min(0)] public float cooldown = 3;
            [Min(.01f)] public float radius = 12, maxThrowDistance = 20;
            [Min(.01f)] public float modelSize = 2.5f, launchHeight = 1, arcHeight = 7;
            [Min(.01f)] public float riseSeconds = .45f, fallSeconds = 1.65f;
            public float tumbleDegreesPerSecond = 180;
            public LayerMask groundLayers = (1 << 3) | (1 << 10) | (1 << 11) | (1 << 12) | (1 << 13);
            public GameObject model, smokePrefab;
            [Min(.01f)] public float smokeScale = 2.5f, effectSeconds = 3;
            public AudioClip launchSound, explosionSound;
            [Range(0, 1)] public float launchVolume = .7f, explosionVolume = .85f;
            [Min(0)] public float shakeDistance = .12f, shakeSeconds = .28f;
        }

        [Serializable] public sealed class Legendary
        {
            public Bomb giantBomb = new() { title = "Giant Bomb" };
        }

        [Serializable] public sealed class RegenerationVisual
        {
            public GameObject prefab;
            [Min(.01f)] public float scale = .45f, seconds = .9f;
            public float footOffset = .03f;
        }

        [Serializable] public sealed class Common
        {
            public ArmoredStrike armoredStrike=new(){title="Armored Strike"};
            public Healing lifeSpring=new(){title="Life Spring"};
            public Power powerSurge=new(){title="Power Surge"};
            public Ignite ignite=new(){title="Ignite"};
            public Orbs orbBarrage=new(){title="Orb Barrage"};
        }
        [Serializable] public sealed class Uncommon
        {
            public Shield shield=new(){title="Shield"};
            public Airborne airborne=new(){title="Airborne"};
            public Invulnerability invulnerability=new(){title="Invulnerability"};
        }
        [Serializable] public sealed class Rare
        {
            public AdaptiveArmor reactiveArmor=new(){title="Reactive Armor"};
            public Weaken weaken=new(){title="Weaken"};
            public Recovery emergencyHeal=new(){title="Emergency Heal"};
            public Retaliate retaliate=new(){title="Retaliate"};
        }
        [Tooltip("Base Value is the level-1 value. Each later card upgrade adds Per Level once. Example: 0.25, 0.50, 0.75. Growth is additive.")]
        public Common common=new();
        public Uncommon uncommon=new();
        public Rare rare=new();
        public Epic epic=new();
        public Legendary legendary=new();
        public RegenerationVisual regenerationVisual=new();
        private static SurvivorAbilityData fallback;
        public static SurvivorAbilityData Fallback {get {if(!fallback){fallback=CreateInstance<SurvivorAbilityData>();fallback.hideFlags=HideFlags.HideAndDontSave;}return fallback;}}
        private static string N(float value) => GameplayNumberFormatter.FormatCompact(value);
        [Serializable] public sealed class StaminaRule : Ability
        {
            [Range(0,100)] public float initialReduction = 5, maximumReduction = 15;
            [Min(.01f)] public float rampSeconds = 5, holdSeconds = 5, recoverySeconds = 7;
            [Range(1,100)] public float healthLossThreshold = 25, healingPercent = 5;
            [Min(0)] public float healingPerLevel = 1;
        }
        [Serializable] public sealed class AppetiteRule : Ability
        {
            [Min(1)] public int killsPerHealth = 15;
            [Min(1)] public float healthPerReward = 1, thresholdHealth = 500;
            [Min(0)] public float healingBonus = 25, defenseBonus = 15;
        }
        public StaminaRule endlessStamina = new() { title = "Endless Stamina" };
        public AppetiteRule appetite = new() { title = "Appetite" };
        [Serializable] public sealed class MoneyOrbit : Ability
        {
            [Min(1f)] public float goldPerRing = 10f;
            [Min(0f)] public float damagePerLevel = 1f, attackDamagePercent = 10f;
            [Min(.1f)] public float radius = 2.2f, turnsPerSecond = .65f, hitRadius = .45f, flightSpeed = 18f;
        }
        [Serializable] public sealed class Poison : Ability
        {
            [Min(0f)] public float enemyMaxHealthPercent = 1f;
            public Scaling flatDamage = new(1f, 1f);
        }
        public Poison toxicGas = new() { title = "Toxic Gas" };

        public MoneyOrbit moneyMoney = new() { title = "Money,Money" };

        public Ability Find(SurvivorUpgradeId id)=>id switch{
            SurvivorUpgradeId.MoneyMoney => moneyMoney,
            SurvivorUpgradeId.ToxicGas => toxicGas,
            SurvivorUpgradeId.EndlessStamina => endlessStamina, SurvivorUpgradeId.Appetite => appetite,
            SurvivorUpgradeId.ArmorStrike=>common.armoredStrike,
            SurvivorUpgradeId.LifeSpring=>common.lifeSpring,SurvivorUpgradeId.PowerSurge=>common.powerSurge,SurvivorUpgradeId.Burn=>common.ignite,
            SurvivorUpgradeId.Shield=>uncommon.shield,SurvivorUpgradeId.Airborne=>uncommon.airborne,
            SurvivorUpgradeId.Invulnerability=>uncommon.invulnerability,
            SurvivorUpgradeId.LegendaryBomb=>legendary.giantBomb,
            SurvivorUpgradeId.ReactiveArmor=>rare.reactiveArmor,SurvivorUpgradeId.Weaken=>rare.weaken,
            SurvivorUpgradeId.EmergencyHeal=>rare.emergencyHeal,SurvivorUpgradeId.Retaliate=>rare.retaliate,
            SurvivorUpgradeId.OrbBarrage=>common.orbBarrage,SurvivorUpgradeId.TrueBarrage=>epic.trueBarrage,SurvivorUpgradeId.TitanBlessing=>epic.titanBlessing,SurvivorUpgradeId.MissingHealthArmor=>epic.missingHealthArmor,SurvivorUpgradeId.ChargedCube=>epic.chargedCube,_=>null};
        private static string DamageLabel(CombatDamageType type) => type switch
        {
            CombatDamageType.True => MiningLocalization.TextKey("ABILITY_DAMAGE_TRUE", "true"),
            CombatDamageType.Physical => MiningLocalization.TextKey("ABILITY_DAMAGE_PHYSICAL", "physical"),
            _ => MiningLocalization.TextKey("ABILITY_DAMAGE_MAGIC", "magic")
        };

        internal string LocalizedTitle(SurvivorUpgradeId id)
        {
            string title = Find(id)?.title;
            return id switch
            {
                SurvivorUpgradeId.ArmorStrike when title == "Armored Strike" => MiningLocalization.TextKey("ABILITY_ARMOR_STRIKE_TITLE", title),
                SurvivorUpgradeId.LifeSpring when title == "Life Spring" => MiningLocalization.TextKey("ABILITY_LIFE_SPRING_TITLE", title),
                SurvivorUpgradeId.PowerSurge when title == "Power Surge" => MiningLocalization.TextKey("ABILITY_POWER_SURGE_TITLE", title),
                SurvivorUpgradeId.Burn when title == "Ignite" => MiningLocalization.TextKey("ABILITY_BURN_TITLE", title),
                SurvivorUpgradeId.Shield when title == "Shield" => MiningLocalization.TextKey("ABILITY_SHIELD_TITLE", title),
                SurvivorUpgradeId.Airborne when title == "Airborne" => MiningLocalization.TextKey("ABILITY_AIRBORNE_TITLE", title),
                SurvivorUpgradeId.Invulnerability when title == "Invulnerability" => MiningLocalization.TextKey("ABILITY_INVULNERABILITY_TITLE", title),
                SurvivorUpgradeId.ReactiveArmor when title == "Reactive Armor" => MiningLocalization.TextKey("ABILITY_REACTIVE_ARMOR_TITLE", title),
                SurvivorUpgradeId.Weaken when title == "Weaken" => MiningLocalization.TextKey("ABILITY_WEAKEN_TITLE", title),
                SurvivorUpgradeId.EmergencyHeal when title == "Emergency Heal" => MiningLocalization.TextKey("ABILITY_EMERGENCY_HEAL_TITLE", title),
                SurvivorUpgradeId.Retaliate when title == "Retaliate" => MiningLocalization.TextKey("ABILITY_RETALIATE_TITLE", title),
                SurvivorUpgradeId.OrbBarrage when title == "Orb Barrage" => MiningLocalization.TextKey("ABILITY_ORB_BARRAGE_TITLE", title),
                SurvivorUpgradeId.TrueBarrage when title == "True Barrage" => MiningLocalization.TextKey("ABILITY_TRUE_BARRAGE_TITLE", title),
                SurvivorUpgradeId.TitanBlessing when title == "Titan's Blessing" => MiningLocalization.TextKey("ABILITY_TITAN_BLESSING_TITLE", title),
                SurvivorUpgradeId.MissingHealthArmor when title == "Last Stand" => MiningLocalization.TextKey("ABILITY_MISSING_HEALTH_ARMOR_TITLE", title),
                SurvivorUpgradeId.ChargedCube when title == "Arcane Cube" => MiningLocalization.TextKey("ABILITY_CHARGED_CUBE_TITLE", title),
                _ => title
            };
        }

        public string Description(SurvivorUpgradeId id)
        {
            switch(id){
            case SurvivorUpgradeId.EndlessStamina:
                return string.Format(MiningLocalization.TextKey("ABILITY_STAMINA_DESC", "When hit, reduce incoming damage by {0}% to {1}% over {2}s, then hold for {3}s. Each {4}% of max HP lost restores {5}% max HP + {6} per rank over {7}s."),
                    N(endlessStamina.initialReduction), N(endlessStamina.maximumReduction), N(endlessStamina.rampSeconds), N(endlessStamina.holdSeconds), N(endlessStamina.healthLossThreshold), N(endlessStamina.healingPercent), N(endlessStamina.healingPerLevel), N(endlessStamina.recoverySeconds));
            case SurvivorUpgradeId.Appetite:
                return string.Format(MiningLocalization.TextKey("ABILITY_APPETITE_DESC", "Each {0} kills grants +{1} max HP. At {2} max HP, permanently gain +{3}% healing and +{4}% armor and magic resistance."),
                    appetite.killsPerHealth, N(appetite.healthPerReward), N(appetite.thresholdHealth), N(appetite.healingBonus), N(appetite.defenseBonus));
            case SurvivorUpgradeId.LegendaryBomb:
                var bomb = legendary.giantBomb;
                var format = MiningLocalization.TextKey("SURVIVOR_GIANT_BOMB_DESC", "After {0} damage hits, lob a giant bomb. On landing it deals {1} + {2}% of each enemy's maximum health within {3} m. Each upgrade adds {4} damage. Cooldown: {5}s after impact.");
                return string.Format(CultureInfo.InvariantCulture, format, bomb.requiredHits, N(bomb.damage.baseValue), N(bomb.enemyMaxHealthPercent), N(bomb.radius), N(bomb.damage.perLevel), N(bomb.cooldown));
            case SurvivorUpgradeId.ArmorStrike:
                var a=common.armoredStrike;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_ARMOR_STRIKE_DESC",
                    "Attack hits deal extra physical damage: ({0}) + {1}% armor + {2}% magic resistance."),
                    a.flatDamage, N(a.armorPercent), N(a.magicResistancePercent));
            case SurvivorUpgradeId.LifeSpring:
                var h=common.lifeSpring;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_LIFE_SPRING_DESC",
                    "Every {0}s, heal ({1}) + {2}% of your maximum health."),
                    N(h.interval), h.flatHealing, N(h.maxHealthPercent));
            case SurvivorUpgradeId.PowerSurge:
                var p=common.powerSurge;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_POWER_SURGE_DESC",
                    "Gain ({0}) attack damage, plus {1}% of your bonus attack damage. Base attack damage is not multiplied."),
                    p.flatDamage, N(p.bonusAttackDamagePercent));
            case SurvivorUpgradeId.MoneyMoney:
                return MiningLocalization.TextKey("ABILITY_MONEY_MONEY_DESC", "Every 10 gold earned summons 10 orbiting coins. They fire one at a time at enemies within 10 m. Each deals 1 physical damage per level plus 10% attack damage.");
            case SurvivorUpgradeId.ToxicGas:
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_TOXIC_GAS_DESC",
                    "Weapon hits deal {0}% of the target’s max HP + {1} true damage. Each additional rank adds {2} flat true damage."),
                    N(toxicGas.enemyMaxHealthPercent), N(toxicGas.flatDamage.baseValue), N(toxicGas.flatDamage.perLevel));
            case SurvivorUpgradeId.Burn:
                var ignite = common.ignite;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_IGNITE_DESC", "Weapon hits burn for {0}s. Every {3}s, deal {1} + {2}% of target max HP as magic damage."), N(ignite.duration), ignite.flatDamage, N(ignite.enemyMaxHealthPercent), N(ignite.tickInterval));
            case SurvivorUpgradeId.Shield:
                var s=uncommon.shield;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_SHIELD_DESC",
                    "Gain a shield on acquisition, upgrade or respawn: {0}% maximum health + ({1}). When broken, fully restores after {2}s; hits do not reset this timer."),
                    N(s.maxHealthPercent), s.flatShield, N(s.brokenRecovery));
            case SurvivorUpgradeId.Airborne:
                var k=uncommon.airborne;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_AIRBORNE_DESC",
                    "{0} hits within {1}s launch an enemy {2} m upward. Landing deals {3}% enemy maximum health + ({4}) physical damage. Each enemy has a {5}s cooldown after landing; hits during cooldown do not build a new combo."),
                    k.requiredHits, N(k.hitWindow), N(k.height), N(k.enemyMaxHealthPercent), k.landingDamage, N(k.cooldown));
            case SurvivorUpgradeId.Invulnerability:
                var i=uncommon.invulnerability;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_INVULNERABILITY_DESC",
                    "Every ({0})s, become invulnerable for {1}s. Minimum cooldown: {2}s."),
                    i.cooldown, N(i.duration), N(i.minimumCooldown));
            case SurvivorUpgradeId.ReactiveArmor:
                var d=rare.reactiveArmor;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_REACTIVE_ARMOR_DESC",
                    "Each distinct enemy that hits you grants {0} armor and {1} magic resistance. After {2}s without hits, lose one stack every {3}s."),
                    N(d.armorPerEnemy), N(d.magicResistancePerEnemy), N(d.quietTime), N(d.decayInterval));
            case SurvivorUpgradeId.Weaken:
                var w=rare.weaken;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_WEAKEN_DESC",
                    "Damage reduces enemy damage dealt by ({0}) for {1}s. Does not stack; hits while active do not reset its duration."),
                    w.damageReduction, N(w.duration));
            case SurvivorUpgradeId.EmergencyHeal:
                var e=rare.emergencyHeal;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_EMERGENCY_HEAL_DESC",
                    "At {0}% HP or less, heal {1}% maximum health over {2}s. Cooldown: ({3})s, minimum {4}s."),
                    N(e.healthThresholdPercent), N(e.healMaxHealthPercent), N(e.duration), e.cooldown, N(e.minimumCooldown));
            case SurvivorUpgradeId.Retaliate:
                var f=rare.retaliate;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_RETALIATE_DESC",
                    "Every {0} enemy hits, strike the nearest enemy within {1} m for {2}% armor + {3}% magic resistance + ({4}) physical damage."),
                    f.incomingHits, N(f.range), N(f.armorPercent), N(f.magicResistancePercent), f.flatDamage);
            case SurvivorUpgradeId.OrbBarrage:
                var o=common.orbBarrage;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_ORB_BARRAGE_DESC",
                    "Every {0} damage hits summon {1} homing orbs at random enemies within {2} m, each dealing {3} physical damage. With one enemy, all orbs target it. Orb hits cannot trigger another barrage."),
                    o.hitsRequired, o.orbCount, N(o.range), o.damage);
            case SurvivorUpgradeId.TrueBarrage:
                var tr=epic.trueBarrage;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_TRUE_BARRAGE_DESC",
                    "Each attack fires {0} extra projectiles, each dealing {1}% of your current attack damage as true damage. Prefer other enemies in attack range; focus the sole enemy when alone."),
                    tr.projectileCount, N(tr.attackDamagePercent));
            case SurvivorUpgradeId.TitanBlessing:
                var titan=epic.titanBlessing;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_TITAN_BLESSING_DESC",
                    "While owned, gain {0}% maximum health, {1}% body size and {2}% physical damage. Also gain {3} flat maximum health. The percentage bonuses do not stack with levels."),
                    N(titan.maxHealthPercent), N(titan.sizePercent), N(titan.physicalDamagePercent), titan.flatHealth);
            case SurvivorUpgradeId.MissingHealthArmor:
                var mh=epic.missingHealthArmor;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_MISSING_HEALTH_ARMOR_DESC",
                    "For every {0} currently missing HP, gain {1} armor and magic resistance per stack. Healing reduces the bonus."),
                    N(mh.missingHealthPerStack), mh.defensesPerStack);
            case SurvivorUpgradeId.ChargedCube:
                var cc=epic.chargedCube;
                return string.Format(CultureInfo.InvariantCulture, MiningLocalization.TextKey("ABILITY_CHARGED_CUBE_DESC",
                    "Every {0}s, charge a growing, rotating cube and launch it at the nearest enemy. Deals {1} + 10% of each enemy's missing health as {2} damage in a {3} m radius. Cube size bonus: {4}%. Holds its charge when no target is in range."),
                    N(cc.chargeSeconds), cc.damage, DamageLabel(cc.damageType), cc.radius, cc.sizePercent);
            default:return "";
            }
        }
    }
}

