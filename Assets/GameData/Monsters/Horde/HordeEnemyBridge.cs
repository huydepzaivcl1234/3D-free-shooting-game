using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyUnit), typeof(CharacterHealth))]
    public sealed class HordeEnemyBridge : MonoBehaviour, IPoolableEnemy
    {
        [SerializeField] private MonsterRewardData species;
        [SerializeField] private BakedAnimationData attackAnimation;
        [SerializeField, Min(.05f)] private float attackDuration = 1f;

        public MonsterRewardData SpeciesData => species;
        public CharacterHealth Health { get; private set; }
        public bool IsTargetable => Health && Health.IsTargetable;
        public bool IsSupportAlly { get; private set; }
        public CharacterHealth Summoner => IsSupportAlly ? player : null;
        internal MonsterCombatSettings CombatData => species && species.HasCombatData ? species.combat : null;
        internal MonsterSpawnZone Owner { get; private set; }
        internal CharacterHealth Target { get; private set; }
        internal bool HoldMovement => attacking;
        internal int Slot { get; set; } = -1;

        private EnemyUnit unit;
        internal EnemyUnit Unit => unit;
        private CharacterHealth player;
        private float damage, nextAttack, hitAt, endsAt, retargetAt;
        private bool attacking, hitApplied, defeated;

        private void Awake()
        {
            unit = GetComponent<EnemyUnit>();
            Health = GetComponent<CharacterHealth>();
            Health.Died += OnDefeated;
        }

        private void OnDestroy() { if (Health) Health.Died -= OnDefeated; }

        public void OnSpawnFromPool()
        {
            Health.ResetForEnemyPool();
            Health.enabled = true;
            defeated = attacking = hitApplied = IsSupportAlly = false;
            nextAttack = hitAt = endsAt = retargetAt = 0f;
            unit.enabled = true;
            unit.PlayDefaultAnimation();
        }

        public void OnReturnToPool()
        {
            Owner = null;
            Target = player = null;
            Slot = -1;
            IsSupportAlly = false;
        }

        internal void Bind(MonsterSpawnZone zone, CharacterHealth playerHealth)
        {
            Owner = zone;
            player = playerHealth;
            Target = player;
            damage = CombatData?.damage ?? 0f;
            if (species) Health.ConfigureDefenses(species.ArmorAtLevel(1), species.MagicResistanceAtLevel(1), species.resistanceScale);
        }

        internal void Tick(float now, float deltaTime)
        {
            if (!Owner || !Health.IsTargetable || RuneStation.PlayerUsesRuneTime) return;
            Health.TickHordeHealth(deltaTime);
            if (defeated) return;
            var combat = CombatData;
            if (combat == null) return;

            if (!attacking && (now >= retargetAt || !Target || !Target.IsTargetable))
            {
                retargetAt = now + Mathf.Max(.1f, combat.targetScanSeconds);
                Target = Owner.FindHordeTarget(this, player);
            }

            if (attacking)
            {
                if (!hitApplied && now >= hitAt)
                {
                    hitApplied = true;
                    if (WithinReach(combat))
                        Target.DealDamage(damage, species.attackDamageType, gameObject);
                }
                if (now >= endsAt)
                {
                    attacking = false;
                    unit.PlayDefaultAnimation();
                }
                return;
            }

            if (now < nextAttack || !WithinReach(combat)) return;
            attacking = true;
            hitApplied = false;
            float speed = combat.SafeAttackSpeed;
            float duration = attackDuration / speed;
            hitAt = now + duration * combat.hitMoment;
            endsAt = now + duration;
            nextAttack = endsAt + combat.attackCooldown / speed;
            PlaySpeciesAttackAnimation(speed);
        }

        public void PlaySpeciesAttackAnimation(float speed = 1f) => unit.PlayAttackAnimation(speed, attackAnimation);

        private bool WithinReach(MonsterCombatSettings combat)
        {
            if (!Target || !Target.IsTargetable) return false;
            Vector3 offset = Target.transform.position - transform.position;
            if (Mathf.Abs(offset.y) > combat.hitHeight) return false;
            offset.y = 0;
            return offset.sqrMagnitude <= combat.attackRange * combat.attackRange;
        }

        private void OnDefeated()
        {
            if (defeated) return;
            defeated = true;
            if (Owner) Owner.HandleHordeDefeat(this, Health.LastDamageSource);
            // Leave CharacterHealth's remaining death listeners intact until the end of this frame.
            unit.enabled = false;
            unit.Capsule.enabled = false;
            unit.Body.isKinematic = true;
            EnemyGameObjectPool.ReturnOrDestroy(gameObject);
        }

        internal void ReviveAsAlly(int level, MonsterSpawnSettings.AllySettings settings)
        {
            float inherit = Mathf.Clamp01(settings.inheritedCombatPercent * .01f);
            float bonus = level * Mathf.Max(0f, settings.flatPointsPerLevel);
            IsSupportAlly = true;
            Health.ConfigureSpawnHealth(Health.MaxHealth * inherit + bonus);
            Health.ConfigureDefenses(Health.Armor * inherit + bonus, Health.MagicResistance * inherit + bonus, Health.ResistanceScale);
            Health.RegisterSupportAlly();
            damage = damage * inherit + bonus;
            Target = null;
            attacking = false;
            nextAttack = retargetAt = 0f;
            unit.PlayDefaultAnimation();
        }

        internal void Capture(MonsterSpawnZone.SavedMonster record)
        {
            record.kind = IsSupportAlly ? 4 : 3;
            record.damage = damage;
            record.cooldown = Mathf.Max(0f, nextAttack - Time.time);
            record.CaptureHealth(Health);
        }

        internal void Restore(MonsterSpawnZone.SavedMonster record)
        {
            record.RestoreHealth(Health);
            damage = record.damage;
            nextAttack = Time.time + Mathf.Max(0f, record.cooldown);
            IsSupportAlly = record.kind == 4;
            if (IsSupportAlly)
            {
                Target = null;
                Health.RegisterSupportAlly();
            }
        }
    }
}
