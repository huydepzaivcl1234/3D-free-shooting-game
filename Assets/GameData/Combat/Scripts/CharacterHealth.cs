using Microlight.MicroBar;
using TMPro;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "MiningSimulator.Ores", "Assembly-CSharp", "MiningCharacterHealth")]
    public sealed partial class CharacterHealth : MonoBehaviour
    {
        [Min(1f), SerializeField] private float maxHealth = 100f;
        [Header("Fallback defenses for non-player actors (player uses Core Data)")]
        [Min(0f), SerializeField] private float armor;
        [Min(0f), SerializeField] private float magicResistance;
        [Min(.01f), SerializeField] private float resistanceScale = 100f;
        [Header("Fallback regeneration for non-player actors")]
        [Tooltip("HP restored per tick. Set 0 to disable; dead characters never regenerate.")]
        [Min(0f), SerializeField] private float regenAmount = 5f;
        [Min(0.1f), SerializeField] private float regenInterval = 5f;
        public string WorldSaveId {get;set;}
        internal uint PoolLease { get; private set; }
        internal void InvalidatePoolLease() => PoolLease = unchecked(PoolLease + 1);
        private float regenTimer;
        public event System.Action Damaged;
        public static event System.Action<CharacterHealth,float,GameObject,bool,CombatDamageType> AnyDamaged;
        private GameData.Player.Script.GunSpecialUpgrades survival;
        public bool IsTargetable=>health>0&&!(survival&&survival.ReprieveActive);
        public static event System.Action<CharacterHealth,GameObject> AnyDied;
        private static readonly System.Collections.Generic.HashSet<CharacterHealth> activeMonsters=new();
        private static readonly System.Collections.Generic.HashSet<CharacterHealth> activeSupportAllies=new();
        private static readonly System.Collections.Generic.HashSet<CharacterHealth> activeLegacyMonsters=new();
        internal static System.Collections.Generic.HashSet<CharacterHealth> ActiveLegacyMonsters => activeLegacyMonsters;
        internal EnemyUnit HordeUnit => hordeOwner ? hordeOwner.Unit : null;
        internal bool CombatEnabled { get; private set; }
        public static System.Collections.Generic.IReadOnlyCollection<CharacterHealth> ActiveMonsters=>activeMonsters;
        internal static System.Collections.Generic.HashSet<CharacterHealth> HostileWorldBarActors => activeMonsters;
        internal static System.Collections.Generic.HashSet<CharacterHealth> ActiveSupportAllies=>activeSupportAllies;
        internal void RegisterSupportAlly()
        {
            activeMonsters.Remove(this);
            activeLegacyMonsters.Remove(this);
            activeSupportAllies.Add(this);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDamageObservers() { AnyDamaged=null;AnyDied=null;activeMonsters.Clear();activeSupportAllies.Clear();activeLegacyMonsters.Clear(); }
        public event System.Action Died;
        [SerializeField] private Transform healthBar;
        [SerializeField] private MicroBar microBar;
        private UnityEngine.UI.Image hpFill, ghostFill;
        private float currentHpFill, ghostDamageFill, targetHpFill, chipHold;
        [SerializeField] private TMP_Text healthLabel;
        [Header("Micro Bar labels (optional styled layout)")]
        [SerializeField] private TMP_Text levelLabel;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private string displayName;
        [SerializeField] private bool screenSpaceBar;
        [SerializeField] private string healthValueSuffix = "";
        private int displayedLevel = -1;
        private Camera healthCamera;
        private PeriodicBarDamage pendingBar;
        private float enemyBarGhost;
        private float enemyBarHitTime;
        private float enemyBarUntil;
        private Collider enemyBarCollider;
        private float health;
        private bool damageEnabled = true;
        private GameData.Player.Script.SurvivorAbilities survivorAbilities;
        private GameData.Player.Script.SurvivorAbilities Abilities=>survivorAbilities?survivorAbilities:survivorAbilities=GetComponent<GameData.Player.Script.SurvivorAbilities>();
        public void SetDamageEnabled(bool value) => damageEnabled = value;
        private float healingBonusPercent;
        
        private MiningItemSystem equipmentItems;
        private MiningEquipmentBonuses EquipmentBonuses => equipmentItems != null ? equipmentItems.EquipmentBonuses : null;
        private readonly DamageOverTime burn = new DamageOverTime();
        private System.Action<float> burnDamage;
        private GameObject burnSource;
        public GameObject LastDamageSource { get; private set; }
        // Presentation context of this event, restored across nested on-hit damage.
        public bool IsPeriodicDamage { get; private set; }
        public bool IsBurnDamage { get; private set; }
        public bool IsAbilityProcDamage { get; private set; }
        public bool IsGunShot { get; private set; }
        // Prefabs preview their authored HP; initialized actors expose actual HP in either mode.
        public float Health => Application.isPlaying || initializedMaxHealth > 0f ? health : MaxHealth;
        public Transform HealthBar => healthBar;
        internal GameData.Player.Script.SurvivorEnemyStatus EnemyStatus { get; set; }
        private MushroomMonster combatOwner;
        private GodBossController godOwner;
        private FoeBossController foeOwner;
        private HordeEnemyBridge hordeOwner;
        public bool IsMonster => combatOwner != null || godOwner != null || foeOwner != null || hordeOwner != null;
        public bool IsSupportAlly => combatOwner != null ? combatOwner.IsSupportAlly : hordeOwner != null && hordeOwner.IsSupportAlly;
        private MonsterCombatSettings MonsterCombat => combatOwner != null ? combatOwner.CombatData : hordeOwner != null ? hordeOwner.CombatData : null;
        private PlayerStats playerStats;
        private WorldActorVisibility visibility;
        private static readonly Unity.Profiling.ProfilerMarker HealthMarker=new("Combat.HealthUpdate");
        private PlayerStats PlayerStats => IsMonster ? null : playerStats != null ? playerStats : playerStats = GetComponent<PlayerStats>();
        private PlayerStatsData Stats => PlayerStats != null ? PlayerStats.Data : null;
        private bool HasPlayerStats => PlayerStats != null && (PlayerStats.CoreData != null || Stats != null);
        public float Armor => (IsMonster && !IsSupportAlly ? FortuneRun.Armor : 0) + CombatDamage.NonNegative(HasPlayerStats ? PlayerStats.Armor : armor) +
            (HasPlayerStats && EquipmentBonuses != null ? CombatDamage.NonNegative(EquipmentBonuses.armor) : 0f)+(Abilities?Abilities.ArmorBonus:0);
        public float MagicResistance => (IsMonster && !IsSupportAlly ? FortuneRun.Resist : 0) + CombatDamage.NonNegative(HasPlayerStats ? PlayerStats.MagicResistance : magicResistance) +
            (HasPlayerStats && EquipmentBonuses != null ? CombatDamage.NonNegative(EquipmentBonuses.magicResistance) : 0f)+(Abilities?Abilities.MagicResistanceBonus:0);
        public float ResistanceScale => HasPlayerStats ? PlayerStats.ResistanceScale : resistanceScale;
        public void ConfigureDefenses(float armorRating, float magicRating, float scale = 100f)
        {
            armor = CombatDamage.NonNegative(armorRating);
            magicResistance = CombatDamage.NonNegative(magicRating);
            resistanceScale = Mathf.Max(.01f, CombatDamage.NonNegative(scale));
        }
        private float spawnedMaxHealth;
        public float MaxHealth => IsMonster && !IsSupportAlly ? BaseSpawnHealth * CoopRoom.HostileHealthScale * FortuneRun.EnemyHP : BaseSpawnHealth;
        internal float BaseSpawnHealth
        {
            get
            {
                var stats = PlayerStats;
                return Mathf.Max(1f, stats && (stats.Data || stats.CoreData) ? stats.MaxHealth :
                    spawnedMaxHealth > 0 ? spawnedMaxHealth : MonsterCombat != null ? MonsterCombat.maxHealth : maxHealth);
            }
        }
        public void ConfigureSpawnHealth(float value)
        {
            spawnedMaxHealth = Mathf.Max(1, value);
            initializedMaxHealth = MaxHealth;
            health = MaxHealth;
            if (!IsMonster && !hpFill && microBar != null) microBar.Initialize(MaxHealth);
            Refresh(true);
        }

        // Loading is not a hit: do not fire damage/death feedback or flash the HP bar.
        public void RestoreSavedHealth(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            // A standalone restore also establishes a real HP value for tooling.
            health = Mathf.Clamp(value, 0f, MaxHealth);
            if (initializedMaxHealth <= 0f) initializedMaxHealth = MaxHealth;
            regenTimer = 0f;
            ClearBurn();
            Refresh(true);
        }

public void ConfigureMaximumHealth(float value, bool preserveDamage = true)
        {
            float oldMax = MaxHealth;
            bool alive = health > 0f;
            spawnedMaxHealth = Mathf.Max(1f, value);
            initializedMaxHealth = MaxHealth;
            health = alive ? Mathf.Clamp(preserveDamage ? health + MaxHealth - oldMax : MaxHealth, 0f, MaxHealth) : 0f;
            if (!IsMonster && !hpFill && microBar != null) microBar.Initialize(MaxHealth);
            Refresh(true);
        }
        public void ConfigureRegeneration(float amount, float interval)
        { regenAmount = Mathf.Max(0f, amount); regenInterval = Mathf.Max(.1f, interval); regenTimer = 0f; }

        public float RegenAmount => Mathf.Max(0f, HasPlayerStats ? PlayerStats.RegenAmount : MonsterCombat != null ? MonsterCombat.regenAmount : regenAmount);
        public float RegenInterval => Mathf.Max(0.1f,
            (HasPlayerStats ? PlayerStats.RegenInterval : MonsterCombat != null ? MonsterCombat.regenInterval : regenInterval) *
            
            (HasPlayerStats ? PlayerStats.CardRegenIntervalMultiplier : 1f) *
            (HasPlayerStats && EquipmentBonuses != null ? EquipmentBonuses.RegenIntervalMultiplier : 1f));
        public float HealingMultiplier
        {
            get
            {
                var stats = PlayerStats;
                bool hasStats = stats && (stats.CoreData || stats.Data);
                var equipment = hasStats ? EquipmentBonuses : null;
                float bonus = hasStats ? (equipment != null ? equipment.healingBonusPercent : 0f) : healingBonusPercent;
                return 1f + (Mathf.Max(0f, bonus) +
                    (hasStats ? stats.CardHealingPercent + stats.AppetiteHealingBonus : 0f) +
                    (stats?.Support?.Level(SupportUpgradeId.Healing) ?? 0)) * .01f;
            }
        }
        public float EffectiveRegenAmount => RegenAmount * HealingMultiplier;
        private float initializedMaxHealth;
        internal void ResetForEnemyPool()
        {
            combatStunnedUntil = 0;
            WorldSaveId = null;
            damageEnabled = true;
            LastDamageSource = null;
            healingBonusPercent = spawnedMaxHealth = initializedMaxHealth = regenTimer = 0f;
            IsPeriodicDamage = IsBurnDamage = IsAbilityProcDamage = IsGunShot = false;
            displayedLevel = -1;
            pendingBar = default;
            enemyBarGhost = enemyBarHitTime = enemyBarUntil = 0f;
            ClearBurn();
            health = MaxHealth;
        }

        public void Respawn()
        {
            contactInvulnerableUntil = fallRecoveryGraceUntil = CoopRoom.Playing && PlayerStats ? Time.timeAsDouble + 2d : 0d;
            impact?.Clear();
            LastDamageSource = null;
            health = initializedMaxHealth = MaxHealth;
            regenTimer = 0f;
            ClearBurn();
            if(Abilities)Abilities.ResetLife();
            PlayerStats?.Support?.ResetLife();
            Refresh(true);
        }
        public void ApplyDamage(float amount)
        {
            DealDamage(amount);
        }
        public void ApplyDamage(float amount, CombatDamageType type) => DealDamage(amount, type);

        // The actual health removed drives life steal; overkill never heals the attacker.
        public float DealDamage(float amount) => DealDamage(amount, CombatDamageType.Physical);

        public float DealDamage(float amount, CombatDamageType type) => DealDamage(amount, type, null);

        public float DealDamage(float amount, CombatDamageType type, GameObject source)
            => DealDamageWithTrueBonus(amount, type, source, 0f);
        public float DealPeriodicDamage(float amount, CombatDamageType type, GameObject source, bool weaponHit = false, bool abilityProc = false, bool deferBarDamage = true)
        {
            int tier = CombatCritical.RollAbility(source);
            return DealDamageWithTrueBonus(CombatCritical.Scale(amount, CombatCritical.AbilityMultiplier(source), tier), type, source, 0f, false, true, abilityProc: abilityProc, critTier: tier, weaponHit: weaponHit, deferBarDamage: deferBarDamage);
        }

        // One damage event for a normal strike plus its unmitigated on-hit bonus.
        public float DealDamageWithTrueBonus(float amount, CombatDamageType type, GameObject source, float trueBonus, bool basicAttack=false, bool periodic=false,bool abilityProc=false, int critTier=0, bool contact=false, bool weaponHit=false, bool deferBarDamage=false, float exactLoss=0)
        {
            if(source&&source.TryGetComponent<GameData.Player.Script.SurvivorEnemyStatus>(out var status))amount=Mathf.Max(0,amount-status.DamageReduction);
            if(EnemyStatus)amount*=EnemyStatus.DamageTakenMultiplier;
            var attackerStats = IsMonster && !IsSupportAlly ? CombatDamage.AttackerStats(source) : null;
            float outgoing = CombatDamage.OutgoingMultiplier(attackerStats,
                godOwner || foeOwner || combatOwner && (combatOwner.IsBoss || combatOwner.DirectorVariant != StageEnemyVariant.Normal));
            if ((HasPlayerStats || IsSupportAlly) && source != gameObject) outgoing *= FortuneRun.EnemyDamage;
            amount *= outgoing;
            trueBonus *= outgoing;
            amount = CombatDamage.Resolve(amount, type, Armor, MagicResistance, ResistanceScale);
            float supplementalTrue = CombatDamage.NonNegative(trueBonus);
            amount += supplementalTrue;
            if (PlayerStats != null) amount *= (1f - PlayerStats.ConsumableDamageReduction) * PlayerStats.SkullDamageTakenMultiplier;
            if(exactLoss>0) amount=exactLoss;
            if (Time.timeAsDouble < fallRecoveryGraceUntil || !damageEnabled || amount <= 0f || health <= 0f || survival&&survival.ReprieveActive) return 0f;
            float evasion = !IsMonster && !periodic && PlayerStats ? PlayerStats.EvasionChance : 0f;
            if (evasion > 0f && (evasion >= 1f || Random.value < evasion))
            {
                return 0f;
            }
            if (contact) amount = Mathf.Max(1f, amount);
            if(exactLoss<=0 && Abilities){amount=Abilities.ReceiveHit(amount,source);if(amount<=0)return 0;}
            var support = PlayerStats?.Support;
            if (exactLoss<=0 && support)
            {
                amount = support.AbsorbWithTemporaryShield(amount);
                if (amount <= 0f) return 0f;
            }
            float previous=health;
            LastDamageSource = source;
            health = Mathf.Max(0f, health - amount);
            if(health<=0&&survival&&survival.TryPreventDeath())health=Mathf.Min(1,MaxHealth);
            float dealt=previous-health;
            if (impact is not null && dealt > 0f) impact.Hit(dealt, health, periodic);
            if (attackerStats) attackerStats.RecordHostileDamage(dealt);
            CombatDamage.ApplyBlessingLeech(attackerStats, dealt);
            if (dealt > 0f && health > 0f && support) support.RecordDamageTaken(dealt);
            // A damage listener may apply a separate lethal proc. Only the hit that
            // actually crossed zero owns death notification (avoid nested double Died).
            bool killedByThisHit = health <= 0f;
            if (weaponHit && IsMonster && !IsSupportAlly && dealt > 0f)
            {
                OrbitalRobotSummon.RecordWeaponHit(source);
                if (!killedByThisHit && CombatDamage.TryGetIgnite(attackerStats, MaxHealth, out var ignite, out float burnDamage))
                    ApplyBurn(burnDamage, ignite.tickInterval, ignite.duration, source);
            }
            Refresh(false, previous, periodicAmount: periodic && deferBarDamage ? dealt : 0f);
            bool previousProc=IsAbilityProcDamage;IsAbilityProcDamage=abilityProc;
            bool previousPeriodic = IsPeriodicDamage;
            bool previousGunShot = IsGunShot;
            IsPeriodicDamage = periodic;
            IsGunShot = basicAttack && !periodic && source && (source.GetComponent<GameData.Player.Script.PistolShooting>() != null || source.GetComponent<GameData.Player.Script.SurvivorAutoCombat>() != null);
            try
            {
                Damaged?.Invoke();
                AnyDamaged?.Invoke(this,dealt,source,basicAttack,type);
            }
            finally { IsAbilityProcDamage=previousProc;IsPeriodicDamage = previousPeriodic; IsGunShot = previousGunShot; }
            if (killedByThisHit)
            {
                ClearBurn();
                Died?.Invoke();
                AnyDied?.Invoke(this,source);
            }
            else if (weaponHit && health > 0f && dealt > 0f)
            {
                float poison = CombatDamage.ToxicGasDamage(attackerStats, MaxHealth);
                if (poison > 0f)
                    DealDamageWithTrueBonus(poison, CombatDamageType.True, source, 0f, periodic: true, abilityProc: true, deferBarDamage: true);
            }
            return dealt;
        }

        public void ConfigureHealingBonus(float percent) => healingBonusPercent = Mathf.Max(0f, percent);

        // Repeated hits refresh the duration; only the strongest DPS remains active.
        public void ApplyBurn(float damagePerTick, float tickSeconds, float duration)
            => ApplyBurn(damagePerTick, tickSeconds, duration, null);

        public void ApplyBurn(float damagePerTick, float tickSeconds, float duration, GameObject source)
        {
            if (health <= 0f || damagePerTick <= 0f || tickSeconds <= 0f || duration <= 0f) return;
            bool ignited=!burn.IsActive;
            if (!burn.IsActive || damagePerTick / Mathf.Max(.1f, tickSeconds) >= burn.DamagePerSecond)
                burnSource = source;
            burn.Apply(damagePerTick, tickSeconds, duration);
            if (ignited && source && source.TryGetComponent<GameData.Player.Script.SurvivorAutoCombat>(out var combat))
                combat.PlayIgnite(transform.position);
        }

        private void ClearBurn()
        {
            burn.Clear();
            burnSource = null;
        }

        public void Heal(float amount)
        {
            if (amount <= 0f || health <= 0f) return;
            float maximum = MaxHealth;
            health = Mathf.Min(maximum, health + amount * HealingMultiplier);
            Refresh(false, knownMaximum: maximum);
        }

        internal void Regenerate(float amount)
        {
            float before = health;
            Heal(amount);
            if (!IsMonster && health > before && Abilities)
                Abilities.ShowRegeneration();
        }

        private bool pooledLocalization;

        private void OnEnable()
        {
            CombatEnabled = true;
            if(IsMonster)
            {
                if(IsSupportAlly)activeSupportAllies.Add(this);
                else
                {
                    activeMonsters.Add(this);
                    if (!hordeOwner) activeLegacyMonsters.Add(this);
                }
            }
            regenTimer = 0f;
            if (!IsMonster && !pooledLocalization)
            {
                MiningLocalization.LanguageChanged += RefreshLabel;
                pooledLocalization = EnemyGameObjectPool.IsPooledEnemy(gameObject);
            }
        }

        private void OnDisable() { impact?.Clear(); CombatEnabled = false; activeMonsters.Remove(this);activeSupportAllies.Remove(this);activeLegacyMonsters.Remove(this);if (!pooledLocalization) MiningLocalization.LanguageChanged -= RefreshLabel; }
        private void OnDestroy()
        {
            if (pooledLocalization) MiningLocalization.LanguageChanged -= RefreshLabel;
        }

        private void Update()
        {
            if (!hordeOwner) TickHealth(Time.deltaTime);
            TickHealthFill(Time.deltaTime);
        }
        internal void TickHordeHealth(float deltaTime) => TickHealth(deltaTime);

        private void TickHealth(float deltaTime)
        {
            if(visibility&&visibility.SimulationPaused)return;
            using var healthSample=HealthMarker.Auto();
            if (health > 0f && burn.IsActive) burn.Tick(deltaTime, burnDamage);
            if(survival&&survival.ReprieveActive)return;
            float maximum = MaxHealth;
            if (initializedMaxHealth != maximum)
            {
                // Expiring maximum-HP buffs must not silently kill a low-health player.
                if (health > 0) health = Mathf.Clamp(health + Mathf.Max(0, maximum - initializedMaxHealth), 0, maximum);
                initializedMaxHealth = maximum;
                if (!IsMonster && !hpFill && microBar != null) microBar.Initialize(maximum);
                Refresh(true);
            }
            if (health <= 0f || health >= maximum || RegenAmount <= 0f)
            {
                regenTimer = 0f;
                return;
            }
            regenTimer += deltaTime;
            float interval = RegenInterval;
            if (regenTimer < interval) return;
            int ticks = Mathf.FloorToInt(regenTimer / interval);
            regenTimer -= ticks * interval;
            Regenerate(RegenAmount * ticks);
        }


        private void Awake()
        {
            survival=GetComponent<GameData.Player.Script.GunSpecialUpgrades>();
            combatOwner = GetComponent<MushroomMonster>();
            godOwner = GetComponent<GodBossController>();
            foeOwner = GetComponent<FoeBossController>();
            hordeOwner = GetComponent<HordeEnemyBridge>();
            if (IsMonster && !healthBar) enemyBarCollider = GetComponent<Collider>();
            if (IsMonster && !hordeOwner && Application.isPlaying)
            {
                if (!GetComponent<MonsterHitFeedback>()) gameObject.AddComponent<MonsterHitFeedback>();
                WorldActorVisibility.Attach(gameObject);
                visibility=GetComponent<WorldActorVisibility>();
            }
            burnDamage = ApplyBurnDamage;
            if (GetComponent<PlayerStats>() != null)
            {
                if (Application.isPlaying && CompareTag("Player")) impact = gameObject.AddComponent<PlayerImpactFeedback>();
                equipmentItems = FindAnyObjectByType<MiningItemSystem>(FindObjectsInactive.Include);
            }
            health = MaxHealth;
            initializedMaxHealth = MaxHealth;
            if (!IsMonster && microBar == null && healthBar != null)
                microBar = healthBar.GetComponent<MicroBar>();
            if (!IsMonster && microBar) microBar.TryGetManualImageFills(out hpFill, out ghostFill);
            if (!IsMonster && healthLabel == null && healthBar != null) healthLabel = healthBar.GetComponentInChildren<TMP_Text>(true);
            if (!IsMonster && !hpFill && microBar != null) microBar.Initialize(MaxHealth);
            Refresh(true);
        }

        internal bool TryGetEnemyBar(out Vector3 anchor, out float ratio, out Vector2 transition)
        {
            anchor = default;
            ratio = 0f;
            transition = default;
            if (!IsSupportAlly && Time.time >= enemyBarUntil) return false;
            if (!IsTargetable || !CombatEnabled || combatOwner && (!combatOwner.IsTargetVisible || combatOwner.IsDespawning)) return false;
            float maximum = MaxHealth;
            if (health >= maximum - .001f) return false;
            ratio = pendingBar.Display(health, maximum, Time.timeAsDouble) / maximum;
            anchor = healthBar ? healthBar.position : transform.position + Vector3.up *
                (enemyBarCollider ? enemyBarCollider.bounds.max.y - transform.position.y + .16f : 1.35f);
            transition = new Vector2(enemyBarGhost, enemyBarHitTime);
            return true;
        }

        private void LateUpdate()
        {
            if (IsMonster) return;
            if (PlayerStats != null && PlayerStats.Level != displayedLevel) RefreshLabel();
            if (screenSpaceBar || !healthBar || !healthBar.gameObject.activeInHierarchy) return;
            if (!healthCamera) healthCamera = Camera.main;
            if (!healthCamera) return;
            Vector3 toBar = healthBar.position - healthCamera.transform.position;
            if (toBar.sqrMagnitude > .0001f)
                healthBar.rotation = Quaternion.LookRotation(toBar, healthCamera.transform.up);
        }

        private void Refresh(bool skipAnimation, float previousHealth = -1f, float knownMaximum = 0f, float periodicAmount = 0f)
        {
            if (IsMonster)
            {
                if (healthBar && healthBar.gameObject.activeSelf) healthBar.gameObject.SetActive(false);
                float maximum = MaxHealth;
                if (skipAnimation || health >= maximum) pendingBar = default;
                float previousRatio = pendingBar.Display(previousHealth, maximum, Time.timeAsDouble) / maximum;
                if (periodicAmount > 0 && !IsSupportAlly) pendingBar.Record(periodicAmount, Time.timeAsDouble);
                float now = Time.time;
                if (!skipAnimation && previousHealth > health) enemyBarUntil = now + HordeHealthBarRenderer.VisibleSeconds;
                else if (health >= maximum) enemyBarUntil = 0;
                enemyBarGhost = !skipAnimation && previousHealth > health
                    ? Mathf.Max(previousRatio, HordeHealthBarRenderer.GhostAt(enemyBarGhost, previousRatio, now - enemyBarHitTime))
                    : health / maximum;
                enemyBarHitTime = now;
                return;
            }

            bool showBar = screenSpaceBar || health < (knownMaximum > 0f ? knownMaximum : MaxHealth) - .001f;
            if (showBar && healthBar && !healthBar.gameObject.activeSelf) healthBar.gameObject.SetActive(true);
            if (hpFill)
            {
                float ratio = Mathf.Clamp01(health / (knownMaximum > 0f ? knownMaximum : MaxHealth));
                if (skipAnimation)
                {
                    currentHpFill = ghostDamageFill = ratio;
                    chipHold = 0f;
                    hpFill.fillAmount = ratio;
                    if (ghostFill) ghostFill.fillAmount = ratio;
                }
                else if (ratio < targetHpFill) chipHold = .12f;
                targetHpFill = ratio;
            }
            else if (microBar) microBar.UpdateBar(health, skipAnimation: true);
            RefreshLabel();
            if (!showBar && healthBar && healthBar.gameObject.activeSelf) healthBar.gameObject.SetActive(false);
        }

        private void TickHealthFill(float dt)
        {
            if (!hpFill || (currentHpFill == targetHpFill && ghostDamageFill == targetHpFill)) return;
            currentHpFill = Mathf.MoveTowards(currentHpFill, targetHpFill, 5f * dt);
            chipHold = Mathf.Max(0f, chipHold - dt);
            if (chipHold == 0f) ghostDamageFill = Mathf.MoveTowards(ghostDamageFill, targetHpFill, 1.8f * dt);
            ghostDamageFill = Mathf.Max(ghostDamageFill, currentHpFill);
            hpFill.fillAmount = currentHpFill;
            if (ghostFill) ghostFill.fillAmount = ghostDamageFill;
        }

        private void RefreshLabel()
        {
            if (!healthLabel || IsMonster) return;
            int level = PlayerStats ? PlayerStats.Level : 1;
            displayedLevel = level;
            string hp = GameplayNumberFormatter.FormatHealthPair(health, MaxHealth);
            if (levelLabel)
            {
                levelLabel.SetText("{0:0}", level);
                healthLabel.SetText(hp + healthValueSuffix);
            }
            else healthLabel.SetText($"Lv. {level} | {hp}");
            if (nameLabel)
            {
                string title = string.IsNullOrWhiteSpace(displayName) ? gameObject.name.Replace("(Clone)", "") : displayName;
                nameLabel.text = MiningLocalization.Text(title);
            }
        }

        private void OnValidate() => maxHealth = Mathf.Max(1f, maxHealth);
        private void ApplyBurnDamage(float amount)
        {
            bool previous=IsBurnDamage;IsBurnDamage=true;
            try
            {
                DealPeriodicDamage(amount, CombatDamageType.Magic, burnSource, deferBarDamage: false);
            }
            finally{IsBurnDamage=previous;}
        }
    }
}
