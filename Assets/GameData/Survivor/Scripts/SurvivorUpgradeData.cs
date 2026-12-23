using System;
using System.Collections.Generic;
using UnityEngine;
using MiningSimulator.Ores;
namespace GameData.Player.Script
{
    public enum SurvivorUpgradeId
    {
        PhysicalDamage = 0,
        AttackSpeed = 1,
        ReloadSpeed = 2,
        AttackRange = 3,
        ProjectileSpeed = 4,
        Armor = 5,
        MagicResistance = 6,
        MoveSpeed = 7,
        Magazine = 8,
        LifeSteal = 9,
        Regeneration = 10,
        MaxHealth = 11,
        ArmorStrike = 14,
        LifeSpring = 15,
        PowerSurge = 16,
        Burn = 17,
        ProjectileSize = 18,
        Shield = 19,
        Airborne = 20,
        Aura = 21,
        Invulnerability = 23,
        ReactiveArmor = 27,
        Weaken = 28,
        EmergencyHeal = 29,
        Retaliate = 30,
        DoubleBasics = 32,
        OrbBarrage = 33,
        TripleBasics = 34,
        CardFortune = 36,
        TrueBarrage = 37,
        TitanBlessing = 38,
        MissingHealthArmor = 39,
        ChargedCube = 40,
        CardMagnet = 41,
        FlyingSword = 42,
        LegendaryBomb = 43,
        OrbDamage = 44,
        OrbCount = 45,
        OrbBounces = 46,
        OrbSpeed = 47,
        OrbSize = 48,
        OrbRank = 49,
        AuraRank = 50,
        AuraDamage = 51,
        AuraSize = 52,
        BlessStrength = 53,
        BlessAttackSpeed = 54,
        BlessSpeed = 55,
        BlessProjectileSpeed = 56,
        BlessPrecision = 57,
        BlessCrit = 58,
        BlessQuantity = 59,
        BlessLuck = 60,
        BlessCurse = 61,
        BlessLifeSteal = 62,
        BlessChaos = 63,
        ChaosArmor = 64,
        ChaosResistance = 65,
        RapierRank = 66,
        RapierDamage = 67,
        RapierCount = 68,
        RapierSize = 69,
        RapierCritChance = 70,
        RapierCritDamage = 71,
        RapierAttackSpeed = 72,
        RocketRank = 73,
        RocketDamage = 74,
        RocketCount = 75,
        RocketSpeed = 76,
        RocketSize = 77,
        RocketCritChance = 78,
        RocketCritDamage = 79,
        ChaosSize = 80,
        ChaosRegen = 81,
        ChaosEvasion = 82,
        ChaosJumps = 83,
        ChaosPickupRange = 84,
        ChaosXpGain = 85,
        ChaosGoldGain = 86,
        OrbitalRobot = 87,
        EndlessStamina = 88,
        Appetite = 89,
        MoneyMoney = 90,
        ToxicGas = 91,
        Count = 92
    }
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
            public bool Ability=>id>=SurvivorUpgradeId.ArmorStrike&&id!=SurvivorUpgradeId.ProjectileSize;
            public bool Retired => IsRetired(id);
        }
        internal static bool IsRetired(SurvivorUpgradeId id) => id is SurvivorUpgradeId.Magazine or SurvivorUpgradeId.ReloadSpeed or SurvivorUpgradeId.Aura or SurvivorUpgradeId.DoubleBasics or SurvivorUpgradeId.TripleBasics or SurvivorUpgradeId.CardFortune or SurvivorUpgradeId.CardMagnet or SurvivorUpgradeId.FlyingSword;
        [Serializable] public struct Offer { public SurvivorUpgradeId id; public int rarity; public float amount; public bool shiny; public SurvivorUpgradeId secondStat; public float secondAmount; public SurvivorUpgradeId thirdStat; public float thirdAmount; public SurvivorUpgradeId item; }
        public SurvivorAbilityData abilityData;
        public string Title(SurvivorUpgradeId id)=>id==SurvivorUpgradeId.ToxicGas
            ? MiningLocalization.TextKey("ABILITY_TOXIC_GAS_TITLE", "Toxic Gas") : id==SurvivorUpgradeId.MoneyMoney
            ? MiningLocalization.TextKey("ABILITY_MONEY_MONEY_TITLE", "Money,Money") : id==SurvivorUpgradeId.EndlessStamina
            ? MiningLocalization.TextKey("ABILITY_STAMINA_TITLE", "Endless Stamina") : id==SurvivorUpgradeId.Appetite
            ? MiningLocalization.TextKey("ABILITY_APPETITE_TITLE", "Appetite") : id==SurvivorUpgradeId.OrbitalRobot
            ? MiningLocalization.TextKey("ORBITAL_ROBOT_TITLE", "Orbital Robot Summon") : id==SurvivorUpgradeId.LegendaryBomb&&abilityData&&abilityData.legendary.giantBomb.title=="Giant Bomb"?MiningLocalization.TextKey("SURVIVOR_GIANT_BOMB", "Giant Bomb"):abilityData&&abilityData.Find(id)!=null?abilityData.LocalizedTitle(id):Find(id)?.title??"";
        public string Description(SurvivorUpgradeId id)=>id==SurvivorUpgradeId.OrbitalRobot
            ? MiningLocalization.TextKey("ORBITAL_ROBOT_DESC", "Weapon hits charge a robot drop. The landing stuns enemies. Every fifth shot sets up a burst.") : abilityData&&abilityData.Find(id)!=null?abilityData.Description(id):Find(id)?.description??"";
        public const int LevelCap=99;
        internal static int MaxLevel(SurvivorUpgradeId id) => id == SurvivorUpgradeId.Appetite ? 1 : LevelCap;
        [HideInInspector]
        [Min(0)] public float commonWeight=80,uncommonWeight=17,rareWeight=3;
        public Color commonColor=new(.65f,.70f,.66f),uncommonColor=new(.45f,.83f,.69f),rareColor=new(.70f,.60f,.93f);
        public Definition[] definitions={
            new(){id=SurvivorUpgradeId.ToxicGas,title="Toxic Gas",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.OrbitalRobot,title="Orbital Robot Summon",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.EndlessStamina,title="Endless Stamina",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Appetite,title="Appetite",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.MoneyMoney,title="Money,Money",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.LegendaryBomb,title="Giant Bomb",description="Lob a giant bomb after dealing damage 100 times.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.MissingHealthArmor,title="Last Stand",description="Gain armor and magic resistance for every 10 missing health",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.ChargedCube,title="Arcane Cube",description="Charge a growing cube for 10 seconds, then launch it at the nearest enemy",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TitanBlessing,title="Titan's Blessing",description="Gain maximum health, body size and physical damage. Flat health increases with each upgrade.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.ArmorStrike,title="Armored Strike",description="Hits deal an extra 5 + 2% of armor and magic resistance. +1 damage per additional level.",amount=1},
            new(){id=SurvivorUpgradeId.LifeSpring,title="Life Spring",description="Every 5 seconds, heal 1 + 5% maximum health. +5 healing per additional level.",amount=1},
            new(){id=SurvivorUpgradeId.PowerSurge,title="Power Surge",description="Gain 1 attack damage, plus 0.5 per additional level; increase bonus attack damage by 20%.",amount=1},
            new(){id=SurvivorUpgradeId.Burn,title="Ignite",description="Weapon hits burn enemies for 3 seconds.",amount=1},
            new(){id=SurvivorUpgradeId.Shield,title="Shield",description="Gain a shield on acquisition, upgrade or respawn: 15% maximum health + 10 per level. Fully recharges 15 seconds after breaking.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Airborne,title="Airborne",description="10 hits within 3 seconds launch an enemy 4 m high. Landing deals 1% of enemy maximum health + 5 per level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Invulnerability,title="Invulnerability",description="Become invulnerable for 1 second every 50 seconds. Each additional level reduces cooldown by 0.25 seconds.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.ReactiveArmor,title="Reactive Armor",description="Each distinct enemy that hits you grants 1 armor and magic resistance. Stacks decay after 2 seconds without taking hits.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Weaken,title="Weaken",description="Hits reduce enemy damage by 1 per level for 3 seconds. Does not stack or refresh while active.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.EmergencyHeal,title="Emergency Heal",description="At 30% health or less, recover 50% maximum health over 3 seconds. 70-second cooldown; -0.3 seconds per additional level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.Retaliate,title="Retaliate",description="Every 5 enemy hits, strike the nearest enemy within 6 m for 15% armor + 15% magic resistance + 1 damage per level.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.OrbBarrage,title="Orb Barrage",description="Every 5 damage hits summon 5 homing orbs within 7 m.",amount=1,unit=""},
            new(){id=SurvivorUpgradeId.TrueBarrage,title="True Barrage",description="Fire extra projectiles dealing true damage.",amount=1,unit=""},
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

        internal bool IsAvailableAbilityCard(WeightedCard card)
        {
            if (card == null || (uint)card.id >= (uint)SurvivorUpgradeId.Count || SequentialRarity.Weight(card.weight) <= 0f ||
                card.amountMultiplier <= 0f || !float.IsFinite(card.amountMultiplier))
                return false;

            var definition = Find(card.id);
            return definition != null && definition.Ability && !definition.Retired;
        }

        private void CollectEligible(PlayerStats player, IReadOnlyList<SurvivorUpgradeId> banned)
        {
            available.Clear();
            if (abilityCards?.rarityChances == null) return;
            for (int rarity = 4; rarity >= 0; rarity--)
            {
                if (abilityCards.rarityChances.Chance((MiningItemRarity)rarity) <= 0f) continue;
                var entries = abilityCards.Entries(rarity);
                if (entries == null) continue;
                Array.Clear(seen, 0, seen.Length);
                foreach (var card in entries)
                {
                    if (card == null || (uint)card.id >= seen.Length || seen[(int)card.id]) continue;
                    seen[(int)card.id] = true;
                    if (banned != null && IsBanned(card.id, banned)) continue;
                    if (!IsAvailableAbilityCard(card) || (player && player.UpgradeLevel(card.id) >= MaxLevel(card.id)))
                        continue;
                    available.Add(new Candidate { card = card, rarity = rarity });
                }
            }
        }
        public bool HasEligible(PlayerStats player, bool abilities)
        {
            if (!abilities || abilityCards?.rarityChances == null) return false;
            for (int rarity = 4; rarity >= 0; rarity--)
            {
                if (abilityCards.rarityChances.Chance((MiningItemRarity)rarity) <= 0f) continue;
                var entries = abilityCards.Entries(rarity);
                if (entries == null) continue;
                foreach (var card in entries)
                {
                    if (IsAvailableAbilityCard(card) && (!player || player.UpgradeLevel(card.id) < MaxLevel(card.id)))
                        return true;
                }
            }
            return false;
        }
        public List<Offer> Roll(PlayerStats player, int count = 3, float rarityMultiplier = 1f)
        {
            var output = new List<Offer>(Mathf.Max(0, count));
            RollInto(player, output, count, rarityMultiplier);
            return output;
        }

        internal void RollInto(PlayerStats player, List<Offer> output, int count, float rarityMultiplier,
            IReadOnlyList<SurvivorUpgradeId> banned = null)
        {
            output.Clear();
            CollectEligible(player, banned);
            DrawAvailableOffers(player, output, count, rarityMultiplier);
        }

        internal void FillMissingOffers(PlayerStats player, List<Offer> output, int count, float rarityMultiplier,
            IReadOnlyList<SurvivorUpgradeId> banned)
        {
            if (output.Count >= count) return;
            CollectEligible(player, banned);
            for (int i = available.Count - 1; i >= 0; i--)
                if (ContainsOffer(available[i].card.id, output)) available.RemoveAt(i);
            DrawAvailableOffers(player, output, count, rarityMultiplier);
        }

        private void DrawAvailableOffers(PlayerStats player, List<Offer> output, int count, float rarityMultiplier)
        {
            if (!(rarityMultiplier > 1f) || !float.IsFinite(rarityMultiplier)) rarityMultiplier = 1f;
            rarityMultiplier += player ? Mathf.Max(0f, player.LuckBonus) : 0f;
            while (output.Count < count && SequentialRarity.TryRoll(available, abilityCards?.rarityChances, Tier, Weight,
                out int index, rarityMultiplier: rarityMultiplier, boostUncommon: true, fallbackToLowestAvailable: true))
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

        private static bool ContainsOffer(SurvivorUpgradeId id, List<Offer> offers)
        {
            for (int i = 0; i < offers.Count; i++)
                if (offers[i].id == id) return true;
            return false;
        }

    }
}
