using System;
using System.Collections.Generic;
using UnityEngine;
using MiningSimulator.Ores;
namespace GameData.Player.Script
{
    public enum SurvivorUpgradeId { PhysicalDamage,AttackSpeed,ReloadSpeed,AttackRange,ProjectileSpeed,Armor,MagicResistance,MoveSpeed,Magazine,LifeSteal,Regeneration,MaxHealth,SplitShot,FleetForce,ArmorStrike,LifeSpring,PowerSurge,Burn,ProjectileSize,Shield,Airborne,Aura,Ricochet,Invulnerability,Quickening,FlatPower,TwinMagic,ReactiveArmor,Weaken,EmergencyHeal,Retaliate,BossVitality,DoubleBasics,OrbBarrage,TripleBasics,Frostbite,CardFortune,TrueBarrage,TitanBlessing,MissingHealthArmor,ChargedCube,CardMagnet,FlyingSword,LegendaryBomb,OrbDamage,OrbCount,OrbBounces,OrbSpeed,OrbSize,OrbRank,AuraRank,AuraDamage,AuraSize,BlessStrength,BlessAttackSpeed,BlessSpeed,BlessProjectileSpeed,BlessPrecision,BlessCrit,BlessQuantity,BlessLuck,BlessCurse,BlessLifeSteal,BlessChaos,ChaosArmor,ChaosResistance,RapierRank,RapierDamage,RapierCount,RapierSize,RapierCritChance,RapierCritDamage,RapierAttackSpeed,RocketRank,RocketDamage,RocketCount,RocketSpeed,RocketSize,RocketCritChance,RocketCritDamage,ChaosSize,ChaosRegen,ChaosEvasion,ChaosJumps,ChaosPickupRange,ChaosXpGain,ChaosGoldGain,OrbitalRobot,EndlessStamina,Appetite,Count }
    [CreateAssetMenu(menuName="Survivor/Upgrade Cards")]
    public sealed class SurvivorUpgradeData : ScriptableObject
    {
        [Serializable] public sealed class Definition
        {
            public SurvivorUpgradeId id;
            public string title;
            [TextArea] public string description;
            [Min(.01f),Tooltip("Gain per card before rarity/sparkling bonuses. Flat damage for Attack Damage; percentage points for % stats.")] public float amount=1;
            public string unit="%";
            public Sprite icon;
            public bool Ability=>id>=SurvivorUpgradeId.SplitShot&&id!=SurvivorUpgradeId.ProjectileSize;
            public bool Retired=>id is SurvivorUpgradeId.Magazine or SurvivorUpgradeId.ReloadSpeed or SurvivorUpgradeId.Aura or SurvivorUpgradeId.DoubleBasics or SurvivorUpgradeId.TripleBasics or SurvivorUpgradeId.CardFortune or SurvivorUpgradeId.CardMagnet or SurvivorUpgradeId.FlyingSword;
        }
        [Serializable] public struct Offer { public SurvivorUpgradeId id; public int rarity; public float amount; public bool shiny; public SurvivorUpgradeId secondStat; public float secondAmount; public SurvivorUpgradeId thirdStat; public float thirdAmount; public SurvivorUpgradeId item; }
        public SurvivorAbilityData abilityData;
        public string Title(SurvivorUpgradeId id)=>id==SurvivorUpgradeId.EndlessStamina
            ? MiningLocalization.TextKey("ABILITY_STAMINA_TITLE", "Endless Stamina") : id==SurvivorUpgradeId.Appetite
            ? MiningLocalization.TextKey("ABILITY_APPETITE_TITLE", "Appetite") : id==SurvivorUpgradeId.OrbitalRobot
            ? MiningLocalization.TextKey("ORBITAL_ROBOT_TITLE", "Orbital Robot Summon") : id==SurvivorUpgradeId.LegendaryBomb&&abilityData&&abilityData.legendary.giantBomb.title=="Giant Bomb"?MiningLocalization.TextKey("SURVIVOR_GIANT_BOMB", "Giant Bomb"):abilityData&&abilityData.Find(id)!=null?abilityData.Find(id).title:Find(id)?.title??"";
        public string Description(SurvivorUpgradeId id)=>id==SurvivorUpgradeId.OrbitalRobot
            ? MiningLocalization.TextKey("ORBITAL_ROBOT_DESC", "Weapon hits charge a robot drop. The landing stuns enemies. Every fifth shot sets up a burst.") : abilityData&&abilityData.Find(id)!=null?abilityData.Description(id):Find(id)?.description??"";
        public const int LevelCap=99;
        internal static int MaxLevel(SurvivorUpgradeId id) => id == SurvivorUpgradeId.Appetite ? 1 : LevelCap;
        [HideInInspector]
        [Min(0)] public float commonWeight=80,uncommonWeight=17,rareWeight=3;
        public Color commonColor=new(.65f,.70f,.66f),uncommonColor=new(.45f,.83f,.69f),rareColor=new(.70f,.60f,.93f);
        public Definition[] definitions={
            new(){id=SurvivorUpgradeId.LegendaryBomb,title="Giant Bomb",description="Lob a giant bomb after dealing damage 100 times.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.MissingHealthArmor,title="Last Stand",description="Gain armor and magic resistance for every 10 missing health",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.CardMagnet,title="Card Magnet",description="Automatically pull nearby dropped cards toward you.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.ChargedCube,title="Arcane Cube",description="Charge a growing cube for 10 seconds, then launch it at the nearest enemy",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TitanBlessing,title="Titan's Blessing",description="Gain maximum health, body size and physical damage. Flat health increases with each upgrade.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.PhysicalDamage,title="Attack Damage",description="Increase attack damage",amount=1,unit=" damage"},
            new(){id=SurvivorUpgradeId.AttackSpeed,title="Attack Speed",description="Increase attacks per second",amount=5},
            new(){id=SurvivorUpgradeId.ReloadSpeed,title="Quick Reload",description="Reduce automatic reload time",amount=10},
            new(){id=SurvivorUpgradeId.AttackRange,title="Attack Range",description="Increase automatic targeting range",amount=5},
            new(){id=SurvivorUpgradeId.ProjectileSpeed,title="Projectile Speed",description="Increase homing projectile speed",amount=5},
            new(){id=SurvivorUpgradeId.Armor,title="Armor",description="Increase base physical armor",amount=5,unit="%"},
            new(){id=SurvivorUpgradeId.MagicResistance,title="Magic Resistance",description="Increase base magic resistance",amount=5,unit="%"},
            new(){id=SurvivorUpgradeId.MoveSpeed,title="Movement Speed",description="Increase walking and running speed",amount=3},
            new(){id=SurvivorUpgradeId.Magazine,title="Magazine",description="Gain attacks before reloading",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.LifeSteal,title="Life Steal",description="Heal for a percentage of attack damage dealt",amount=5},
            new(){id=SurvivorUpgradeId.Regeneration,title="Regeneration",description="Increase base health restored per regeneration tick",amount=5,unit="%"},
            new(){id=SurvivorUpgradeId.MaxHealth,title="Vitality",description="Increase maximum health",amount=5},
            new(){id=SurvivorUpgradeId.SplitShot,title="Chain Shot",description="On hit, bounce to one other nearby enemy for 20% base damage + 1, then +1 per additional level. No bounce with only one enemy; cannot chain again.",amount=1},
            new(){id=SurvivorUpgradeId.FleetForce,title="Momentum",description="Every 20 bonus movement speed grants 1 attack damage, plus 10 per additional level.",amount=1},
            new(){id=SurvivorUpgradeId.ArmorStrike,title="Armored Strike",description="Hits deal an extra 5 + 2% of armor and magic resistance. +1 damage per additional level.",amount=1},
            new(){id=SurvivorUpgradeId.LifeSpring,title="Life Spring",description="Every 5 seconds, heal 1 + 5% maximum health. +5 healing per additional level.",amount=1},
            new(){id=SurvivorUpgradeId.PowerSurge,title="Power Surge",description="Gain 1 attack damage, plus 0.5 per additional level; increase bonus attack damage by 20%.",amount=1},
            new(){id=SurvivorUpgradeId.Burn,title="Ignite",description="Burn enemies for 3 seconds, dealing 0.25 per level + 2% of their maximum health as magic damage each second.",amount=1},
            new(){id=SurvivorUpgradeId.ProjectileSize,title="Projectile Size",description="Increase projectile size and impact area",amount=5,unit="%"},
            new(){id=SurvivorUpgradeId.Shield,title="Shield",description="Gain a shield on acquisition, upgrade or respawn: 15% maximum health + 10 per level. Fully recharges 15 seconds after breaking.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Airborne,title="Airborne",description="10 hits within 3 seconds launch an enemy 4 m high. Landing deals 1% of enemy maximum health + 5 per level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Aura,title="Aura",description="Deal 1 magic damage every 0.5 seconds. Each additional level adds 1 damage and 0.25 m radius.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Ricochet,title="Ricochet",description="On hit, bounce to one other nearby enemy for 25% base damage + 2 per level. Bounces only once.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Invulnerability,title="Invulnerability",description="Become invulnerable for 1 second every 50 seconds. Each additional level reduces cooldown by 0.25 seconds.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Quickening,title="Quickening",description="Gain 15% attack speed, plus 1% per additional level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.FlatPower,title="Flat Power",description="Gain 1 attack damage, plus 2 per additional level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TwinMagic,title="Twin Magic",description="Fire a second projectile that deals 1 + 15% base damage as magic damage.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.ReactiveArmor,title="Reactive Armor",description="Each distinct enemy that hits you grants 1 armor and magic resistance. Stacks decay after 2 seconds without taking hits.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Weaken,title="Weaken",description="Hits reduce enemy damage by 1 per level for 3 seconds. Does not stack or refresh while active.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.EmergencyHeal,title="Emergency Heal",description="At 30% health or less, recover 50% maximum health over 3 seconds. 70-second cooldown; -0.3 seconds per additional level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Retaliate,title="Retaliate",description="Every 5 enemy hits, strike the nearest enemy within 6 m for 15% armor + 15% magic resistance + 1 damage per level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.BossVitality,title="Boss Vitality",description="Every 5 boss kills, permanently gain 1 + 1 maximum health per level. Progress is saved.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.OrbBarrage,title="Orb Barrage",description="Every 5 damage hits summon 5 homing orbs within 7 m.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TripleBasics,title="Triple Choice",description="Receive 3 stat-card choices and increase stat-card drop chance.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Frostbite,title="Frostbite",description="Hits chill enemies, slowing movement and increasing damage taken.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.CardFortune,title="Card Fortune",description="Increase stat-card and ability-card drop chances.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TrueBarrage,title="True Barrage",description="Fire extra projectiles dealing true damage.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.DoubleBasics,title="Double Choice",description="Immediately receive two stat-card choices, each with a chance to be sparkling.",amount=1,unit=""}
        };
        public Definition Find(SurvivorUpgradeId id)
        {
            if (definitions != null)
                foreach (var definition in definitions)
                    if (definition != null && definition.id == id) return definition;
            return null;
        }
        public Color RarityColor(int rarity)=>rarity==4?legendaryColor:rarity==3?epicColor:rarity==2?rareColor:rarity==1?uncommonColor:commonColor;
        public static string RarityName(int rarity)=>rarity==4?"LEGENDARY":rarity==3?"EPIC":rarity==2?"RARE":rarity==1?"UNCOMMON":"COMMON";
        [Serializable] public sealed class WeightedCard
        {
            public SurvivorUpgradeId id;
            [Min(0)] public float weight=1;
            [Min(.01f)] public float amountMultiplier=1;
        }
        [Serializable] public sealed class CardPool
        {
            public SequentialRaritySettings rarityChances=new();
            public List<WeightedCard> legendary=new(),epic=new(),rare=new(),uncommon=new(),common=new();
            public List<WeightedCard> Entries(int rarity)=>rarity switch{4=>legendary,3=>epic,2=>rare,1=>uncommon,_=>common};
        }
        [HideInInspector]
        public CardPool basicCards=new();
        [Header("Blue cards — abilities")]
        public CardPool abilityCards=new();
        [HideInInspector] public bool poolsConfigured;
        public Color epicColor=new(.70f,.60f,.93f),legendaryColor=new(1,.72f,.22f);
        private struct Candidate { public WeightedCard card; public int rarity; }
        private readonly List<Candidate> available = new((int)SurvivorUpgradeId.Count * 5);
        private readonly bool[] seen = new bool[(int)SurvivorUpgradeId.Count];
        private static readonly Func<Candidate, MiningItemRarity> Tier = c => (MiningItemRarity)c.rarity;
        private static readonly Func<Candidate, float> Weight = c => c.card.weight;

        private void CollectEligible(PlayerStats player, IReadOnlyList<SurvivorUpgradeId> banned)
        {
            available.Clear();
            if (abilityCards == null) return;
            for (int rarity = 4; rarity >= 0; rarity--)
            {
                var entries = abilityCards.Entries(rarity);
                if (entries == null) continue;
                Array.Clear(seen, 0, seen.Length);
                foreach (var card in entries)
                {
                    if (card == null || (uint)card.id >= seen.Length || seen[(int)card.id]) continue;
                    seen[(int)card.id] = true;
                    if (banned != null && IsBanned(card.id, banned)) continue;
                    if (SequentialRarity.Weight(card.weight) <= 0) continue;
                    var def = Find(card.id);
                    if (def == null || def.Retired || !def.Ability || (player && player.UpgradeLevel(card.id) >= MaxLevel(card.id)) ||
                        !(card.amountMultiplier > 0f) || !float.IsFinite(card.amountMultiplier)) continue;
                    available.Add(new Candidate { card = card, rarity = rarity });
                }
            }
        }
        public bool HasEligible(PlayerStats player,bool abilities)
        {
            if (!abilities || abilityCards == null) return false;
            for (int rarity = 4; rarity >= 0; rarity--)
            {
                var entries = abilityCards.Entries(rarity);
                if (entries == null) continue;
                foreach (var card in entries)
                {
                    if (card == null || SequentialRarity.Weight(card.weight) <= 0 || !(card.amountMultiplier > 0f) ||
                        float.IsInfinity(card.amountMultiplier) || (player && player.UpgradeLevel(card.id) >= MaxLevel(card.id))) continue;
                    var def = Find(card.id);
                    if (def != null && !def.Retired && def.Ability) return true;
                }
            }
            return false;
        }
        public List<Offer> Roll(PlayerStats player, int count = 3, float rarityMultiplier = 1f, IReadOnlyList<Offer> previous = null)
        {
            var output = new List<Offer>(Mathf.Max(0, count));
            RollInto(player, output, count, rarityMultiplier, previous);
            return output;
        }

        internal void RollInto(PlayerStats player, List<Offer> output, int count, float rarityMultiplier,
            IReadOnlyList<Offer> previous = null, bool boostUncommon = true, IReadOnlyList<SurvivorUpgradeId> banned = null)
        {
            output.Clear();
            CollectEligible(player, banned);
            if (abilityCards == null) return;
            if (previous != null)
            {
                Array.Clear(seen, 0, seen.Length);
                int fresh = 0;
                foreach (var candidate in available)
                {
                    int id = (int)candidate.card.id;
                    if (seen[id] || IsPrevious(candidate.card.id, previous)) continue;
                    seen[id] = true;
                    fresh++;
                }
                if (fresh >= count)
                    for (int i = available.Count - 1; i >= 0; i--)
                        if (IsPrevious(available[i].card.id, previous)) available.RemoveAt(i);
            }

            if (!(rarityMultiplier > 1f) || !float.IsFinite(rarityMultiplier)) rarityMultiplier = 1f;
            rarityMultiplier += player ? Mathf.Max(0f, player.LuckBonus) : 0f;
            while (output.Count < count && SequentialRarity.TryRoll(available, abilityCards.rarityChances, Tier, Weight,
                out int index, rarityMultiplier: rarityMultiplier, boostUncommon: boostUncommon))
            {
                var pick = available[index];
                output.Add(new Offer { id = pick.card.id, rarity = pick.rarity, amount = 1f });
                for (int i = available.Count - 1; i >= 0; i--)
                    if (available[i].card.id == pick.card.id) available.RemoveAt(i);
            }
        }

        private static bool IsBanned(SurvivorUpgradeId id, IReadOnlyList<SurvivorUpgradeId> banned)
        {
            for (int i = 0; i < banned.Count; i++) if (banned[i] == id) return true;
            return false;
        }

        private static bool IsPrevious(SurvivorUpgradeId id, IReadOnlyList<Offer> previous)
        {
            for (int i = 0; i < previous.Count; i++)
                if (previous[i].id == id) return true;
            return false;
        }

    }
}
