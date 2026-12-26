using UnityEngine;
using GameData.Player.Script;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(-1000), DisallowMultipleComponent]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "MiningSimulator.Ores", "Assembly-CSharp", "MiningPlayerStats")]
    public sealed partial class PlayerStats : MonoBehaviour
    {
        [SerializeField, HideInInspector] private PlayerStatsData data;
        [SerializeField] private GameData.Player.Script.SurvivorCombatData coreData;
        public PlayerStatsData Data => data;
        public GameData.Player.Script.SurvivorCombatData CoreData => coreData;
        public PlayerSupportUpgrades Support { get; private set; }
        public float OvertimeMultiplier => Support ? Support.OvertimeMultiplier : 1f;
        public SurvivorAbilityData AbilityData=>coreData&&coreData.abilities?coreData.abilities:SurvivorAbilityData.Fallback;
        private int[] upgradeLevels=new int[(int)SurvivorUpgradeId.Count];
        private float[] upgradeTotals=new float[(int)SurvivorUpgradeId.Count];
        private float legacyPhysicalPercent,legacyArmorFlat,legacyMagicFlat,legacyRegenFlat;
        private int orbDrafts, orbBanishMask, orbRerollsUsed, orbBanishesUsed, chaosRarity, legacyChaosDrafts;
        private readonly float[] chaosTotals = new float[ChaosBlessing.Pool.Length];
        internal float ChaosTotal(int poolIndex) => chaosTotals[poolIndex];
        internal event System.Action<ChaosBlessing.Roll, int> ChaosStatRolled;
        public int EnergyOrbLevel => 1 + UpgradeLevel(SurvivorUpgradeId.OrbRank);
        internal int PendingOrbDrafts => orbDrafts;
        internal bool OrbBanned(SurvivorUpgradeId id) => (orbBanishMask & (1 << ((int)id - (int)SurvivorUpgradeId.OrbDamage))) != 0;
        internal int OrbRerolls => Mathf.Max(0, coreData.energyOrb.rerollsPerRun - orbRerollsUsed);
        internal int OrbBanishes => Mathf.Max(0, coreData.energyOrb.banishesPerRun - orbBanishesUsed);

        internal bool SpendOrbReroll()
        {
            if (saveBlocked || orbDrafts <= 0 || OrbRerolls <= 0) return false;
            orbRerollsUsed++;
            dirty = true;
            SaveProgress();
            return true;
        }

        public const int WeaponSlotLimit = 4, BlessingSlotLimit = 4;
        private readonly SurvivorUpgradeId[] blessingSlots = new SurvivorUpgradeId[BlessingSlotLimit];
        public int BlessingCount { get; private set; }
        public int AuraLevel => UpgradeLevel(SurvivorUpgradeId.AuraRank);
        public int RapierLevel => UpgradeLevel(SurvivorUpgradeId.RapierRank);
        public int RocketLevel => UpgradeLevel(SurvivorUpgradeId.RocketRank);
        public int WeaponCount => (coreData && coreData.energyOrb ? 1 : 0) + (AuraLevel > 0 ? 1 : 0) + (RapierLevel > 0 ? 1 : 0) + (RocketLevel > 0 ? 1 : 0);
        public float LuckBonus => ((coreData ? coreData.luck : 0f) + UpgradeBonus(SurvivorUpgradeId.BlessLuck)) * .01f;
        public float CurseBonus => UpgradeBonus(SurvivorUpgradeId.BlessCurse) * .01f;
        public float BlessDamageMultiplier => 1f + UpgradeBonus(SurvivorUpgradeId.BlessStrength) * .01f;
        public float CriticalChance => ((coreData ? coreData.criticalChancePercent : 0f) + UpgradeBonus(SurvivorUpgradeId.BlessPrecision)) * .01f;
        public float CriticalMultiplier => 2f * (1f + UpgradeBonus(SurvivorUpgradeId.BlessCrit) * .01f);
        public float WeaponSizeMultiplier => 1f + UpgradeBonus(SurvivorUpgradeId.ChaosSize) * .01f;
        public float EvasionChance => Mathf.Clamp01(((coreData ? coreData.evasionPercent : 0f) +
            UpgradeBonus(SurvivorUpgradeId.ChaosEvasion)) * .01f);
        public float PickupRangeMultiplier => 1f + UpgradeBonus(SurvivorUpgradeId.ChaosPickupRange) * .01f;
        public float GoldGainMultiplier => 1f + UpgradeBonus(SurvivorUpgradeId.ChaosGoldGain) * .01f;
        public int ExtraJumps => Mathf.FloorToInt(UpgradeBonus(SurvivorUpgradeId.ChaosJumps));
        public int BonusProjectileCount => Mathf.FloorToInt(UpgradeBonus(SurvivorUpgradeId.BlessQuantity));
        public float LifeStealChance => Mathf.Clamp01(UpgradeBonus(SurvivorUpgradeId.BlessLifeSteal) * .01f);
        public float LifeStealHealFraction { get; private set; } = .1f;

        public SurvivorUpgradeId EquippedBlessing(int index) =>
            (uint)index < (uint)BlessingCount ? blessingSlots[index] : SurvivorUpgradeId.Count;

        internal BlessingData FindBlessing(SurvivorUpgradeId id)
        {
            if (!coreData || coreData.blessings == null) return null;
            foreach (var blessing in coreData.blessings)
                if (blessing && blessing.stat == id) return blessing;
            return null;
        }

        internal int LoadoutLevel(SurvivorUpgradeId id) =>
            id == SurvivorUpgradeId.OrbRank ? EnergyOrbLevel : UpgradeLevel(id);

        public int WeaponLevelCap => WeaponData.LevelCap + (Support ? Support.Level(SupportUpgradeId.WeaponOfMaster) : 0);

        internal bool CanDraftLoadout(SurvivorUpgradeId id)
        {
            if (OrbBanned(id)) return false;
            if (id == SurvivorUpgradeId.OrbRank) return coreData.energyOrb && EnergyOrbLevel < WeaponLevelCap;
            if (id == SurvivorUpgradeId.AuraRank) return coreData.aura && AuraLevel < WeaponLevelCap &&
                (AuraLevel > 0 || WeaponCount < WeaponSlotLimit);
            if (id == SurvivorUpgradeId.RapierRank) return coreData.magicRapier && RapierLevel < WeaponLevelCap &&
                (RapierLevel > 0 || WeaponCount < WeaponSlotLimit);
            if (id == SurvivorUpgradeId.RocketRank) return coreData.rocket && RocketLevel < WeaponLevelCap &&
                (RocketLevel > 0 || WeaponCount < WeaponSlotLimit);
            int level = UpgradeLevel(id);
            return BlessingData.IsBlessing(id) && level < BlessingData.LevelCap &&
                (level > 0 || BlessingCount < BlessingSlotLimit);
        }

        internal bool ResolveOrbDraft(SurvivorUpgradeData.Offer offer, bool take, bool banish)
        {
            if (saveBlocked || orbDrafts <= 0) return false;
            if (banish)
            {
                if (OrbBanishes <= 0 || !CanDraftLoadout(offer.item)) return false;
                orbBanishMask |= 1 << ((int)offer.item - (int)SurvivorUpgradeId.OrbDamage);
                orbBanishesUsed++;
            }
            else if (take && offer.item != SurvivorUpgradeId.Count)
            {
                if (!CanDraftLoadout(offer.item)) return false;
                if (BlessingData.IsBlessing(offer.item) && UpgradeLevel(offer.item) == 0)
                    blessingSlots[BlessingCount++] = offer.item;
                upgradeLevels[(int)offer.item]++;
                if (offer.item == SurvivorUpgradeId.BlessChaos)
                    chaosRarity = Mathf.Max(chaosRarity, Mathf.Clamp(offer.rarity, 0, 4));
                else
                {
                    Add(offer.id, offer.amount);
                    Add(offer.secondStat, offer.secondAmount);
                    Add(offer.thirdStat, offer.thirdAmount);
                }
            }
            orbDrafts--;
            if (legacyChaosDrafts > 0) legacyChaosDrafts--;
            else if (take && !banish && UpgradeLevel(SurvivorUpgradeId.BlessChaos) > 0)
                GrantChaosStat(offer.rarity);
            dirty = true;
            SaveProgress();
            GameSaveHost.RequestCheckpoint();
            return true;

            void Add(SurvivorUpgradeId stat, float value)
            {
                if (value > 0f) upgradeTotals[(int)stat] += value;
            }
        }

        private void RestoreLoadout(SurvivorUpgradeId[] savedSlots)
        {
            if (!coreData) return;
            if (coreData.aura && AuraLevel == 0)
            {
                int old = UpgradeLevel(SurvivorUpgradeId.Aura);
                if (old > 0)
                {
                    int rank = Mathf.Min(old, WeaponData.LevelCap);
                    upgradeLevels[(int)SurvivorUpgradeId.AuraRank] = rank;
                    upgradeTotals[(int)SurvivorUpgradeId.AuraDamage] = (rank - 1) * coreData.aura.damagePerUpgrade;
                    upgradeTotals[(int)SurvivorUpgradeId.AuraSize] = (rank - 1) * coreData.aura.sizePerUpgrade;
                }
            }
            BlessingCount = 0;
            if (savedSlots != null)
                foreach (var id in savedSlots)
                {
                    if (BlessingCount == BlessingSlotLimit) break;
                    if (!BlessingData.IsBlessing(id) || UpgradeLevel(id) == 0 ||
                        System.Array.IndexOf(blessingSlots, id, 0, BlessingCount) >= 0) continue;
                    blessingSlots[BlessingCount++] = id;
                }
        }
        private void EnsureUpgradeCapacity(){if(upgradeLevels.Length!=(int)SurvivorUpgradeId.Count)System.Array.Resize(ref upgradeLevels,(int)SurvivorUpgradeId.Count);if(upgradeTotals.Length!=(int)SurvivorUpgradeId.Count)System.Array.Resize(ref upgradeTotals,(int)SurvivorUpgradeId.Count);}
        public int UpgradeLevel(SurvivorUpgradeId id)=>(uint)id<(uint)upgradeLevels.Length?upgradeLevels[(int)id]:0;
        public float UpgradeBonus(SurvivorUpgradeId id)=>(uint)id<(uint)upgradeTotals.Length?upgradeTotals[(int)id]:0;
        public bool ApplySurvivorUpgrade(SurvivorUpgradeId id,float amount)
        {
            EnsureUpgradeCapacity();
            if(saveBlocked||SurvivorUpgradeData.IsRetired(id)||(uint)id>=(uint)SurvivorUpgradeId.Count||UpgradeLevel(id)>=SurvivorUpgradeData.MaxLevel(id)||amount<=0||float.IsNaN(amount)||float.IsInfinity(amount))return false;
            float total=UpgradeBonus(id)+amount;if(float.IsInfinity(total))return false;
            upgradeLevels[(int)id]++;upgradeTotals[(int)id]=total;dirty=true;ApplyBodySize();SaveProgress();return true;
        }
        internal int DebugUpgradeLevelCap(SurvivorUpgradeId id) => id switch
        {
            SurvivorUpgradeId.OrbRank => WeaponLevelCap - 1,
            SurvivorUpgradeId.AuraRank or SurvivorUpgradeId.RapierRank or SurvivorUpgradeId.RocketRank
                => WeaponLevelCap,
            _ => SurvivorUpgradeData.MaxLevel(id)
        };

        internal bool DebugSetUpgradeLevel(SurvivorUpgradeId id, int targetLevel, float amountPerLevel)
        {
            EnsureUpgradeCapacity();
            int current = UpgradeLevel(id);
            if (!Application.isPlaying || saveBlocked || (uint)id >= (uint)SurvivorUpgradeId.Count ||
                SurvivorUpgradeData.IsRetired(id) || targetLevel < current || targetLevel > DebugUpgradeLevelCap(id) || amountPerLevel <= 0f ||
                float.IsNaN(amountPerLevel) || float.IsInfinity(amountPerLevel)) return false;
            if (targetLevel == current) return true;

            float total = UpgradeBonus(id) + amountPerLevel * (targetLevel - current);
            if (float.IsNaN(total) || float.IsInfinity(total)) return false;
            if (current == 0 && BlessingData.IsBlessing(id))
            {
                if (BlessingCount >= BlessingSlotLimit) return false;
                blessingSlots[BlessingCount++] = id;
            }
            upgradeLevels[(int)id] = targetLevel;
            upgradeTotals[(int)id] = total;
            dirty = true;
            ApplyBodySize();
            SaveProgress();
            return true;
        }
        private Vector3 authoredBodyScale;
        private float appliedBodySize=1;
        private bool HasTitan=>UpgradeLevel(SurvivorUpgradeId.TitanBlessing)>0;
        public float TitanFlatHealth=>HasTitan?AbilityData.epic.titanBlessing.flatHealth.At(UpgradeLevel(SurvivorUpgradeId.TitanBlessing)):0;
        public float BodySizeMultiplier=>1+(HasTitan?AbilityData.epic.titanBlessing.sizePercent*.01f:0);
        internal void ApplyBodySize()
        {
            float size = BodySizeMultiplier;
            if (Mathf.Approximately(size, appliedBodySize)) return;
            // Scaling the player root would move the active ragdoll's physics bodies.
            if (TryGetComponent<PlayerRagdoll>(out var ragdoll) && ragdoll.IsRagdoll) return;
            transform.localScale = authoredBodyScale * size;
            appliedBodySize = size;
        }
        public float MovementMultiplier=>1f+(UpgradeBonus(SurvivorUpgradeId.MoveSpeed)+UpgradeBonus(SurvivorUpgradeId.BlessSpeed))*.01f;
        internal float DownhillSpeedMultiplier { get; set; } = 1f;
        private float GroundWalkSpeed => ((coreData ? coreData.walkSpeed : 3f) * MovementMultiplier +
            (itemEffects ? Mathf.Max(0, itemEffects.PlayerMoveSpeedBonus) : 0)) * OvertimeMultiplier;
        public float WalkSpeed => FortuneRun.PlayerSpeed * GroundWalkSpeed * DownhillSpeedMultiplier * SkullSpeedMultiplier;
        public float RunSpeed => FortuneRun.PlayerSpeed * SkullSpeedMultiplier * DownhillSpeedMultiplier * (GroundWalkSpeed + 3f * OvertimeMultiplier) *
            (Support ? Support.SprintMultiplier : 1f);
        public int BossesDefeated {get;private set;}
        public void RecordBossKill()
        {
            BossesDefeated++;
            dirty = true;
            SaveProgress();
        }
        private float UpgradeDamage(float physical,float extraPhysicalDamage=0)
        {
            float basePhysical=coreData?coreData.damage:physical;
            physical=physical*(1+legacyPhysicalPercent*.01f)+UpgradeBonus(SurvivorUpgradeId.PhysicalDamage)+extraPhysicalDamage;
            int power = UpgradeLevel(SurvivorUpgradeId.PowerSurge);
            float extra = power > 0
                ? AbilityData.common.powerSurge.flatDamage.At(power) +
                    AbilityData.common.powerSurge.bonusAttackDamagePercent * .01f * Mathf.Max(0f, physical - basePhysical)
                : 0f;
            return (physical + extra) * (1 + (HasTitan ? AbilityData.epic.titanBlessing.physicalDamagePercent * .01f : 0)) *
                (1f + (Support ? Support.MissingHealthPercent : 0f) * .01f) * OvertimeMultiplier;
        }
        private RuneUpgradeProgress runeUpgrades;
        public RuneUpgradeProgress RuneUpgrades => runeUpgrades ??= new RuneUpgradeProgress(
            Resources.Load<RuneUpgradeData>("RuneUpgradeData"),
            Application.isPlaying ? GameSave.GetString(RuneUpgradeProgress.SaveKey, "") : null);
        public float Armor => ((DefenseAtLevel(coreData != null ? coreData.armor : data != null ? data.armor : 0f,
            coreData != null ? coreData.armorPerLevel : data != null ? data.armorPerLevel : 0f) + RuneUpgrades.Bonus(RuneStat.Armor)+legacyArmorFlat+UpgradeBonus(SurvivorUpgradeId.ChaosArmor)) *
            (1+UpgradeBonus(SurvivorUpgradeId.Armor)*.01f) + (Support ? Support.Level(SupportUpgradeId.Armor) : 0f)) * OvertimeMultiplier * AppetiteDefenseMultiplier;
        public float MagicResistance => ((DefenseAtLevel(coreData != null ? coreData.magicResistance : data != null ? data.magicResistance : 0f,
            coreData != null ? coreData.magicResistancePerLevel : data != null ? data.magicResistancePerLevel : 0f) + RuneUpgrades.Bonus(RuneStat.MagicResistance)+legacyMagicFlat+UpgradeBonus(SurvivorUpgradeId.ChaosResistance)) *
            (1+UpgradeBonus(SurvivorUpgradeId.MagicResistance)*.01f) + (Support ? Support.Level(SupportUpgradeId.MagicArmor) : 0f)) * OvertimeMultiplier * AppetiteDefenseMultiplier;
        private float DefenseAtLevel(float baseline, float growth) => (float)System.Math.Min(float.MaxValue,
            (double)CombatDamage.NonNegative(baseline) + (double)CombatDamage.NonNegative(growth) * (Level - 1));
        private MiningItemSystem itemEffects;
        private GameData.Player.Script.GunSpecialUpgrades gunSpecials;
        private float DamagePotionMultiplier => itemEffects != null ? itemEffects.PlayerDamageMultiplier : 1f;
        private float AttackSpeedPotionMultiplier => itemEffects != null ? itemEffects.PlayerAttackSpeedMultiplier : 1f;
        public float MaxHealth=>CalculateMaxHealth();
        public float CalculateMaxHealth(float addedPercent=0) => FortuneRun.PlayerHP * ( (((((coreData != null ? Mathf.Max(1f, coreData.maxHealth) :
            data != null ? Mathf.Max(1, data.maxHealth + Mathf.Max(0, data.healthPerLevel) * (Level - 1)) : 100) * (1f + CardHealthPercent * .01f) + CardHealth) * (1f + RuneUpgrades.Bonus(RuneStat.Health) * .01f) * (itemEffects != null ? itemEffects.PlayerHealthMultiplier : 1f) + (coreData==null&&gunSpecials?gunSpecials.HunterBonusHealth:0))*(1f+(addedPercent+UpgradeBonus(SurvivorUpgradeId.MaxHealth))*.01f))*(1+(HasTitan?AbilityData.epic.titanBlessing.maxHealthPercent*.01f:0))+TitanFlatHealth) * OvertimeMultiplier + appetiteMaxHealth);
        public float ResistanceScale => Mathf.Max(.01f, coreData != null ? coreData.resistanceScale : data != null ? data.resistanceScale : 100f);
        public float RegenAmount => (Mathf.Max(0, coreData != null ? coreData.regenAmount : data != null ? data.regenAmount : 0f)+legacyRegenFlat+UpgradeBonus(SurvivorUpgradeId.ChaosRegen))*(1+UpgradeBonus(SurvivorUpgradeId.Regeneration)*.01f) * OvertimeMultiplier;
        public float RegenInterval => Mathf.Max(.1f, coreData != null ? coreData.regenInterval : data != null ? data.regenInterval : 5f);
        public float ConsumableDamageReduction => itemEffects != null ? itemEffects.PlayerDamageReduction : 0f;
        public float ConsumableMonsterTrueDamageFraction => itemEffects != null ? itemEffects.MonsterTrueDamageFraction : 0f;
        public float Damage => coreData != null ? CalculateSurvivorDamage(coreData.damage) : ((data != null ? Mathf.Max(0, data.damage + Mathf.Max(0, data.damagePerLevel) * (Level - 1)) : 1) * (1f + CardDamagePercent * .01f) + CardDamage) * DamagePotionMultiplier * (1f + RuneUpgrades.Bonus(RuneStat.Damage) * .01f);
        public float AttackSpeed => CalculateAttackSpeed();
        public float CalculateAttacksPerSecond(float addedPercent=0){
            if(!coreData)return CalculateAttackSpeed(addedPercent);
            float bonus=addedPercent+UpgradeBonus(SurvivorUpgradeId.BlessAttackSpeed)+CardAttackSpeedPercent+CardAttackSpeed*100f+(AttackSpeedPotionMultiplier-1)*100f+RuneUpgrades.Bonus(RuneStat.AttackSpeed)+UpgradeBonus(SurvivorUpgradeId.AttackSpeed);
            float supportSpeed = Support ? Support.MissingHealthPercent : 0f;
            return coreData.AttacksPerSecond(bonus) * SkullSpeedMultiplier * (1f + supportSpeed * .01f) * OvertimeMultiplier *
                (TryGetComponent<PotionPlayerEffect>(out var potionStatus) ? potionStatus.AttackSpeedMultiplier : 1f);
        }
        public float CalculateAttackSpeed(float addedPercent=0) => coreData?CalculateAttacksPerSecond(addedPercent)/Mathf.Max(.01f,coreData.attackSpeed): Mathf.Max(.1f, ((coreData != null ? coreData.attackSpeedMultiplier : data != null ? data.attackSpeed : 1f) * (1f + CardAttackSpeedPercent * .01f) + CardAttackSpeed) * AttackSpeedPotionMultiplier * (1f + RuneUpgrades.Bonus(RuneStat.AttackSpeed) * .01f)*(1f+(addedPercent+UpgradeBonus(SurvivorUpgradeId.AttackSpeed))*.01f));
        // Retain old flat bonuses for v2 saves; new cards add percentage points.
        public float CardDamagePercent { get; private set; }
        public float CardHealthPercent { get; private set; }
        public float CardAttackSpeedPercent { get; private set; }
        public float CardRegenReductionPercent { get; private set; }
        public float CardHealingPercent { get; private set; }
        public float CardRegenIntervalMultiplier => Mathf.Max(0f, 1f - CardRegenReductionPercent * .01f);
        public float CardDamage { get; private set; }
        public float CardHealth { get; private set; }
        public float CardAttackSpeed { get; private set; }
        public float GunCardDamagePercent { get; private set; }
        public int GunCardMagazineBonus { get; private set; }
        public float GunCardBulletSpeedPercent { get; private set; }
        public float GunDamageMultiplier => 1f + GunCardDamagePercent * .01f;
        public float GunLevelDamageBonus => 0f;
        public float CalculateGunDamage(float baseDamage) => (Mathf.Max(0f, baseDamage) + GunLevelDamageBonus) * GunDamageMultiplier;
        public float CalculateSurvivorDamage(float baseDamage,float extraPhysicalDamage=0) =>
            UpgradeDamage(((Mathf.Max(0,baseDamage)+GunLevelDamageBonus)*(1f+CardDamagePercent*.01f)+CardDamage)
            *GunDamageMultiplier*DamagePotionMultiplier*(1f+RuneUpgrades.Bonus(RuneStat.Damage)*.01f),extraPhysicalDamage);
        public float GunBulletSpeedMultiplier => (1f + (GunCardBulletSpeedPercent+UpgradeBonus(SurvivorUpgradeId.ProjectileSpeed)+UpgradeBonus(SurvivorUpgradeId.BlessProjectileSpeed)) * .01f) * OvertimeMultiplier;
        public bool AddCardBonus(MiningCardChoice choice, float amount)
        {
            if (amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return false;
            float current = choice switch
            {
                MiningCardChoice.GunDamage => GunCardDamagePercent,
                MiningCardChoice.BulletSpeed => GunCardBulletSpeedPercent,
                _ => 0f
            };
            if (float.IsInfinity(current + amount)) return false;
            switch (choice)
            {
                case MiningCardChoice.GunDamage: GunCardDamagePercent += amount; break;
                case MiningCardChoice.BulletSpeed: GunCardBulletSpeedPercent += amount; break;
                case MiningCardChoice.Magazine:
                    if (amount != Mathf.Floor(amount) || amount > int.MaxValue - (double)GunCardMagazineBonus) return false;
                    GunCardMagazineBonus += (int)amount; break;
                default: return false;
            }
            dirty = true;
            SaveProgress();
            return true;
        }
        private readonly ExperienceProgression progression = new ExperienceProgression();
        public int Level => progression.Level;
        public float Experience => progression.Experience;
        public float ExperienceRequired => progression.Required;
        public float ExperienceProgress => Mathf.Clamp01(Experience / Mathf.Max(1, ExperienceRequired));
        public event System.Action<float, float, int> ExperienceChanged;
        private const string ProgressSaveKey = "MiningSimulator.PlayerProgress.v1";
        private bool dirty, saveBlocked;
        private float nextSave;
        public double RunDamage { get; private set; }
        private double savedRunDamage;

        internal void RecordHostileDamage(float lostHealth)
        {
            if (lostHealth > 0f && float.IsFinite(lostHealth)) RunDamage += lostHealth;
        }
        [System.Serializable]
        private sealed class SavedProgress
        {
            public float[] chaosTotals;
            public FortuneLedger fortune;
            public int version = 9;
            public float legacyPhysicalPercent,legacyArmorFlat,legacyMagicFlat,legacyRegenFlat;
            public int appetiteKills; public float appetiteMaxHealth; public bool appetiteUnlocked;
            public int bossesDefeated;
            public double runDamage;
            public int orbDrafts, orbBanishMask, orbRerollsUsed, orbBanishesUsed, chaosRarity, legacyChaosDrafts;
            public SurvivorUpgradeId[] blessingSlots;
            public int[] upgradeLevels;
            public float[] upgradeTotals;
            public float gunCardDamagePercent, gunCardBulletSpeedPercent;
            public int gunCardMagazineBonus;
            public float cardRegenReductionPercent, cardHealingPercent;
            public float cardDamage, cardHealth, cardAttackSpeed;
            public float cardDamagePercent, cardHealthPercent, cardAttackSpeedPercent;
            public int level;
            public float experience;
            public float requiredExperience;
        }
        private void Awake()
        {
            if (Application.isPlaying && TryGetComponent<SurvivorAutoCombat>(out _))
                Support = TryGetComponent<PlayerSupportUpgrades>(out var support)
                    ? support : gameObject.AddComponent<PlayerSupportUpgrades>();
            authoredBodyScale=transform.localScale;
            var leech = FindBlessing(SurvivorUpgradeId.BlessLifeSteal);
            if (leech) LifeStealHealFraction = leech.healPercentOfDamage * .01f;
            gunSpecials=GetComponent<GameData.Player.Script.GunSpecialUpgrades>();
            itemEffects = FindAnyObjectByType<MiningItemSystem>(FindObjectsInactive.Include);
            if (coreData != null) SetProgress(coreData.startingLevel, coreData.startingExperience, coreData.experienceRequired);
            else if (data != null) SetProgress(data.startingLevel, data.startingExperience, data.experienceRequired);
            LoadProgress();ApplyBodySize();
            if (Application.isPlaying && CompareTag("Player") && GetComponent<SurvivorAutoCombat>())
                gameObject.AddComponent<FortuneRun>();
            dirty = false;
        }
        public void AddExperience(float amount)
        {
            if (amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            amount *= MiningGameplayTuning.Current != null ? MiningGameplayTuning.Current.PlayerXpMultiplier : 1f;
            // Central player XP boundary: the potion applies once to every XP source.
            amount *= itemEffects != null ? itemEffects.PlayerExperienceMultiplier : 1f;
            if (amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            float growth = coreData != null ? Mathf.Max(1, coreData.experienceRequirementGrowth) : data != null ? Mathf.Max(1, data.experienceRequirementGrowth) : 1.25f;
            int oldLevel = Level;
            progression.Add(amount * (1f + UpgradeBonus(SurvivorUpgradeId.ChaosXpGain) * .01f), growth);
            int levelsGained = Level - oldLevel;
            if (coreData && coreData.energyOrb && levelsGained > 0)
                orbDrafts = (int)System.Math.Min(int.MaxValue, (long)orbDrafts + levelsGained);
            else if (UpgradeLevel(SurvivorUpgradeId.BlessChaos) > 0)
                for (int i = 0; i < levelsGained; i++) GrantChaosStat(chaosRarity);
            dirty = true;
            ExperienceChanged?.Invoke(Experience, ExperienceRequired, Level);
            if (levelsGained > 0) GameSaveHost.RequestCheckpoint();
        }
        internal bool GrantShrineBoon(SurvivorUpgradeId stat, int amount, bool golden)
        {
            if (saveBlocked || (uint)stat >= (uint)SurvivorUpgradeId.Count || amount <= 0) return false;
            EnsureUpgradeCapacity();
            upgradeTotals[(int)stat] += amount;
            dirty = true;
            for (int i = 0; i < ChaosBlessing.Pool.Length; i++)
            {
                if (ChaosBlessing.Pool[i].Stat != stat) continue;
                ChaosStatRolled?.Invoke(new ChaosBlessing.Roll(i, (float)amount), golden ? 4 : 0);
                break;
            }
            return true;
        }

        private void GrantChaosStat(int revealRarity)
        {
            var roll = ChaosBlessing.ApplyRoll(chaosRarity);
            upgradeTotals[(int)roll.Stat] += roll.Amount;
            chaosTotals[roll.Index] += roll.Amount;
            ChaosStatRolled?.Invoke(roll, revealRarity);
        }

        public void SetProgress(int level, float experience, float requiredExperience)
        {
            progression.Set(level, experience, requiredExperience);
            dirty = true;
            ExperienceChanged?.Invoke(Experience, ExperienceRequired, Level);
        }
        private void LoadProgress()
        {
            EnsureUpgradeCapacity();
            if (!Application.isPlaying || !GameSave.HasKey(ProgressSaveKey)) return;
            try
            {
                var saved = JsonUtility.FromJson<SavedProgress>(GameSave.GetString(ProgressSaveKey));
                if (saved == null || (saved.version < 1 || saved.version > 9) || saved.level < 1 ||
                    float.IsNaN(saved.experience) || float.IsInfinity(saved.experience) || saved.experience < 0 ||
                    float.IsNaN(saved.requiredExperience) || float.IsInfinity(saved.requiredExperience) || saved.requiredExperience < 1)
                {
                    saveBlocked = true;
                    Debug.LogWarning("Player progression save is invalid or from an unsupported version. It is preserved until Reset Data.", this);
                    return;
                }
                savedRunDamage = RunDamage = double.IsFinite(saved.runDamage) ? System.Math.Max(0d, saved.runDamage) : 0d;
                appetiteKills = Mathf.Max(0, saved.appetiteKills);
                appetiteMaxHealth = SafeBonus(saved.appetiteMaxHealth);
                fortune = saved.fortune ?? new FortuneLedger();
                appetiteUnlocked = saved.appetiteUnlocked;
                orbDrafts = Mathf.Max(0, saved.orbDrafts);
                orbBanishMask = saved.orbBanishMask;
                chaosRarity = Mathf.Clamp(saved.chaosRarity, 0, 4);
                orbRerollsUsed = Mathf.Max(0, saved.orbRerollsUsed);
                orbBanishesUsed = Mathf.Max(0, saved.orbBanishesUsed);
                for(int i=0;i<upgradeLevels.Length;i++)
                {
                    upgradeLevels[i]=saved.upgradeLevels!=null&&i<saved.upgradeLevels.Length?Mathf.Clamp(saved.upgradeLevels[i],0,DebugUpgradeLevelCap((SurvivorUpgradeId)i)):0;
                    upgradeTotals[i]=saved.upgradeTotals!=null&&i<saved.upgradeTotals.Length?SafeBonus(saved.upgradeTotals[i]):0;
                }
                // Clear the retired card slots without shifting any saved upgrade IDs.
                foreach (int removed in new[] { 12, 13, 22, 24, 25, 26, 31, 35 })
                {
                    upgradeLevels[removed] = 0;
                    upgradeTotals[removed] = 0f;
                }
                // Older saves granted Chaos bonuses at XP gain, before pending drafts were spent.
                legacyChaosDrafts = saved.version < 9 && UpgradeLevel(SurvivorUpgradeId.BlessChaos) > 0
                    ? orbDrafts : Mathf.Clamp(saved.legacyChaosDrafts, 0, orbDrafts);
                System.Array.Clear(chaosTotals, 0, chaosTotals.Length);
                if (saved.chaosTotals != null)
                    for (int i = 0; i < Mathf.Min(chaosTotals.Length, saved.chaosTotals.Length); i++)
                        chaosTotals[i] = SafeBonus(saved.chaosTotals[i]);
                RestoreLoadout(saved.blessingSlots);
                for (int i = 0; i < upgradeLevels.Length; i++)
                {
                    if (!SurvivorUpgradeData.IsRetired((SurvivorUpgradeId)i)) continue;
                    upgradeLevels[i] = 0;
                    upgradeTotals[i] = 0f;
                }
                legacyPhysicalPercent=SafeBonus(saved.legacyPhysicalPercent);legacyArmorFlat=SafeBonus(saved.legacyArmorFlat);legacyMagicFlat=SafeBonus(saved.legacyMagicFlat);legacyRegenFlat=SafeBonus(saved.legacyRegenFlat);
                // Migrate the units used by the original stat cards in older saves.
                if(saved.version<8){legacyPhysicalPercent=upgradeTotals[(int)SurvivorUpgradeId.PhysicalDamage];legacyArmorFlat=upgradeTotals[(int)SurvivorUpgradeId.Armor];legacyMagicFlat=upgradeTotals[(int)SurvivorUpgradeId.MagicResistance];legacyRegenFlat=upgradeTotals[(int)SurvivorUpgradeId.Regeneration];foreach(var id in new[]{SurvivorUpgradeId.PhysicalDamage,SurvivorUpgradeId.Armor,SurvivorUpgradeId.MagicResistance,SurvivorUpgradeId.Regeneration})upgradeTotals[(int)id]=0;}
                BossesDefeated=Mathf.Max(0,saved.bossesDefeated);
                SetProgress(saved.level, saved.experience, saved.requiredExperience);
                // Retired card effects no longer affect player health, melee, regen or attack speed.
                CardDamage = CardHealth = CardAttackSpeed = 0f;
                CardDamagePercent = CardHealthPercent = CardAttackSpeedPercent = 0f;
                CardRegenReductionPercent = CardHealingPercent = 0f;
                GunCardDamagePercent = SafeBonus(saved.gunCardDamagePercent);
                GunCardBulletSpeedPercent = SafeBonus(saved.gunCardBulletSpeedPercent);
                GunCardMagazineBonus = Mathf.Max(0, saved.gunCardMagazineBonus);
            }
            catch (System.ArgumentException)
            {
                saveBlocked = true;
                Debug.LogWarning("Cannot read player progression. Existing save is preserved until Reset Data.", this);
            }
        }
        internal void SaveProgress(bool checkpoint = false)
        {
            if (!Application.isPlaying || (!dirty && (!checkpoint || savedRunDamage == RunDamage)) || saveBlocked || (data == null && coreData == null) ||
                (!checkpoint && MonsterSpawnZone.UsesCheckpointSaves)) return;
            GameSave.SetString(ProgressSaveKey, JsonUtility.ToJson(new SavedProgress
            { fortune=fortune, runDamage=RunDamage, appetiteKills=appetiteKills, appetiteMaxHealth=appetiteMaxHealth, appetiteUnlocked=appetiteUnlocked, legacyPhysicalPercent=legacyPhysicalPercent,legacyArmorFlat=legacyArmorFlat,legacyMagicFlat=legacyMagicFlat,legacyRegenFlat=legacyRegenFlat,bossesDefeated=BossesDefeated,upgradeLevels=upgradeLevels,upgradeTotals=upgradeTotals,level = Level, experience = Experience, requiredExperience = ExperienceRequired,
                orbDrafts = orbDrafts, orbBanishMask = orbBanishMask, orbRerollsUsed = orbRerollsUsed, orbBanishesUsed = orbBanishesUsed, chaosRarity = chaosRarity,
                blessingSlots = blessingSlots, legacyChaosDrafts = legacyChaosDrafts, chaosTotals = chaosTotals,
                cardDamage = CardDamage, cardHealth = CardHealth, cardAttackSpeed = CardAttackSpeed,
                cardDamagePercent = CardDamagePercent, cardHealthPercent = CardHealthPercent,
                cardAttackSpeedPercent = CardAttackSpeedPercent,
                cardRegenReductionPercent = CardRegenReductionPercent, cardHealingPercent = CardHealingPercent,
                gunCardDamagePercent = GunCardDamagePercent, gunCardMagazineBonus = GunCardMagazineBonus,
                gunCardBulletSpeedPercent = GunCardBulletSpeedPercent }));
            savedRunDamage = RunDamage;
            GameSave.SetInt("MiningSimulator.SaveExists.v1", 1);
            GameSave.Save();
            dirty = false;
        }
        public static void ResetSavedProgress()
        {
            GameSave.DeleteKey(ProgressSaveKey);
            GameSave.DeleteKey(RuneUpgradeProgress.SaveKey);
            foreach (var player in FindObjectsByType<PlayerStats>(FindObjectsInactive.Include))
            {
                var defaults = player.Data;
                player.RuneUpgrades.Reset();
                player.savedRunDamage = player.RunDamage = 0d;
                player.fortune = new FortuneLedger(); player.ResetSkullWeakness(); player.appetiteKills = 0; player.appetiteMaxHealth = 0f; player.appetiteUnlocked = false;
                System.Array.Clear(player.upgradeLevels,0,player.upgradeLevels.Length);System.Array.Clear(player.upgradeTotals,0,player.upgradeTotals.Length);
                System.Array.Clear(player.chaosTotals, 0, player.chaosTotals.Length);
                player.BlessingCount = 0;
                System.Array.Clear(player.blessingSlots, 0, BlessingSlotLimit);
                player.orbDrafts = player.orbBanishMask = player.orbRerollsUsed = player.orbBanishesUsed = player.chaosRarity = player.legacyChaosDrafts = 0;
                player.legacyPhysicalPercent=player.legacyArmorFlat=player.legacyMagicFlat=player.legacyRegenFlat=0;
                player.CardDamage = player.CardHealth = player.CardAttackSpeed = 0f;
                player.CardDamagePercent = player.CardHealthPercent = player.CardAttackSpeedPercent = 0f;
                player.CardRegenReductionPercent = player.CardHealingPercent = 0f;
                player.GunCardDamagePercent = player.GunCardBulletSpeedPercent = 0f;
                player.GunCardMagazineBonus = 0;player.BossesDefeated=0;
                player.SetProgress(player.coreData != null ? player.coreData.startingLevel : defaults != null ? defaults.startingLevel : 1,
                    player.coreData != null ? player.coreData.startingExperience : defaults != null ? defaults.startingExperience : 0,
                    player.coreData != null ? player.coreData.experienceRequired : defaults != null ? defaults.experienceRequired : 100);
                player.dirty = false; // Do not recreate a deleted save on scene unload.
                player.saveBlocked = false;
            }
            GameSave.Save();
        }
        private void OnApplicationPause(bool paused) { if (paused) SaveProgress(); }
        private static float SafeBonus(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : Mathf.Max(0f, value);
        private void OnApplicationQuit() => SaveProgress();
        private void OnDisable()
        {
            SaveProgress();
        }
        private void Update()
        {
            ApplyBodySize();
            if (dirty && Time.unscaledTime >= nextSave && !MonsterSpawnZone.UsesCheckpointSaves)
            {
                nextSave = Time.unscaledTime + 1;
                SaveProgress();
            }
        }
        public static PlayerStatsData For(Component owner)
        {
            var stats = owner.GetComponent<PlayerStats>();
            return stats != null ? stats.Data : null;
        }
    }
}
