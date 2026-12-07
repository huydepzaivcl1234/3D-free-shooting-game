using GameData.Player.Script;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(10001), DisallowMultipleComponent]
    public sealed class OrbitalRobotSummon : MonoBehaviour
    {
        [SerializeField] private RobotSummonConfig config;

        private enum Phase { Idle, Falling, Fighting, Dying, Cooldown }
        private const float DyingDuration = .65f;
        private static readonly Vector3 ParkPosition = new(0f, -500f, 0f);
        private struct Target
        {
            public EnemyHandle handle;
            public CharacterHealth boss;
            public uint bossLease;
            public Vector3 point;
            public float distance;
        }

        private static readonly ProfilerMarker Simulate = new("Survivor.OrbitalRobot");
        private static readonly ProfilerMarker DeployMarker = new("Survivor.OrbitalRobot.Deploy");
        private static readonly ProfilerMarker ImpactMarker = new("Survivor.OrbitalRobot.Impact");
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle_gunMiddle_AR");
        private static readonly int Run = Animator.StringToHash("Base Layer.Run_gunMiddle_AR");
        private static readonly int Single = Animator.StringToHash("Base Layer.Shoot_SingleShot_AR");
        private static readonly int Burst = Animator.StringToHash("Base Layer.Shoot_BurstShot_AR");
        private static readonly int Death = Animator.StringToHash("Base Layer.Die");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color ImpactTint = new(1.7f, .85f, .54f, 1f);
        private readonly EnemyHandle[] nearby = new EnemyHandle[NativeHordeRuntime.DefaultCapacity];
        private readonly CharacterHealth[] bosses = new CharacterHealth[NativeHordeRuntime.DefaultCapacity];
        private readonly Target[] ordered = new Target[5];
        private readonly int[] clusterCounts = new int[49];
        private readonly Vector3[] clusterSums = new Vector3[49];
        private MaterialPropertyBlock flashBlock;

        private PlayerStats stats;
        private CharacterHealth player;
        private TopDownSurvivor cameraShake;
        private NativeHordeRuntime runtime;
        private HordeDataWorld boundWorld;
        private GameObject model;
        private Transform motionRoot;
        private SlopeVisualLean slopeLean;
        private float singleClipLength = .6f, burstClipLength = .6f;
        private float shotDelay;
        private Target pendingShot;
        private bool pendingBurst;
        private Animator animator;
        private SkinnedMeshRenderer[] renderers;
        private HordeIndirectBatch warning, shockwave, groundShadow;
        private int warmFrame = -1;
        private NativeArray<HordeGpuInstance> effect;
        private Camera view;
        private Phase phase;
        private Vector3 landing;
        private Target lockedTarget;
        private float timer, attackTimer, invulnerability, flash, shockTimer;
        private float hp, maximum, armor, resistance, ghostStart, ghostTime;
        private int hits, attacks, animationState;
        private int rank;

        internal static OrbitalRobotSummon Active { get; private set; }
        internal bool IsFighting => phase == Phase.Fighting;
        internal Vector3 Position => motionRoot.position;
        internal float HurtRadius => config.robotHurtRadius;
        internal float AggroRadius => config.aggroRadius;
        internal bool DrawsAggro(Vector3 enemyPosition) => IsFighting && hp > 0f &&
            HordeDataWorld.RobotInAggroRange(enemyPosition, Position, AggroRadius);
        internal int HitCount => hits;
        internal int RequiredHits => config ? Mathf.Max(1, config.hitsRequiredToSummon) : 0;
        internal int Rank => stats ? stats.UpgradeLevel(SurvivorUpgradeId.OrbitalRobot) : 0;


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActive() => Active = null;

        internal static void RecordWeaponHit(GameObject source)
        {
            var robot = Active;
            if (!robot || !robot.isActiveAndEnabled || !robot.model || source != robot.gameObject || robot.Rank < 1 ||
                robot.phase is Phase.Dying or Phase.Cooldown ||
                ((robot.phase is Phase.Falling or Phase.Fighting) && robot.config.pauseHitStackingWhileActive) ||
                !robot.player || robot.player.Health <= 0 || RunCheckpoint.IsRestoring) return;
            robot.hits = Mathf.Min(robot.hits + 1, robot.RequiredHits);
        }

        private void Awake()
        {
            if (!config || !config.robotPrefab) return;
            flashBlock = new MaterialPropertyBlock();
            stats = GetComponent<PlayerStats>();
            player = GetComponent<CharacterHealth>();
            cameraShake = GetComponent<TopDownSurvivor>();
            var pool = new GameObject("Orbital Robot Pool");
            motionRoot = pool.transform;
            pool.SetActive(false);
            pool.transform.SetParent(transform, false);
            model = Instantiate(config.robotPrefab, pool.transform);
            model.name = "Orbital Robot";
            foreach (var item in model.GetComponentsInChildren<Collider>(true))
            {
                item.enabled = false;
                Destroy(item);
            }
            foreach (var item in model.GetComponentsInChildren<Rigidbody>(true))
            {
                item.detectCollisions = false;
                item.isKinematic = true;
                Destroy(item);
            }
            foreach (var item in model.GetComponentsInChildren<NavMeshAgent>(true))
            {
                item.enabled = false;
                Destroy(item);
            }
            animator = model.GetComponentInChildren<Animator>(true);
            if (animator)
            {
                animator.applyRootMotion = false;
                animator.keepAnimatorStateOnDisable = true;
                if (animator.runtimeAnimatorController)
                    foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    {
                        if (clip.name == "Shoot_SingleShot_AR") singleClipLength = clip.length;
                        else if (clip.name == "Shoot_BurstShot_AR") burstClipLength = clip.length;
                    }
            }
            renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                if (config.robotMaterial) renderer.sharedMaterial = config.robotMaterial;
                renderer.quality = SkinQuality.Bone2;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.updateWhenOffscreen = false;
            }

            // Activate the model just once, under its world-space pool root.
            model.SetActive(true);
            pool.transform.SetParent(null, false);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, gameObject.scene);
            motionRoot.position = ParkPosition;
            pool.SetActive(true);
            slopeLean = new SlopeVisualLean(motionRoot);

            effect = new NativeArray<HordeGpuInstance>(1, Allocator.Persistent);
            warning = MakeRing("Robot landing warning", "HordeContactWarning");
            shockwave = MakeRing("Robot orbital shockwave", "HordeRocketEffects");
            groundShadow = MakeRing("Robot ground shadow", "RobotContactShadow");
        }

        private void Start()
        {
            if (!model) return;
            SetPresentation(true);
            foreach (var renderer in renderers) renderer.updateWhenOffscreen = true;
            if (animator)
            {
                animator.Rebind();
                SetAnimation(Idle, restart: true);
                animator.Update(0f);
            }
            warmFrame = Time.frameCount;
        }

        private void SetPresentation(bool visible)
        {
            if (animator && animator.enabled != visible) animator.enabled = visible;
            foreach (var renderer in renderers) renderer.enabled = visible;
        }

        private void Park()
        {
            if (!model) return;
            SetPresentation(false);
            slopeLean?.Reset();
            motionRoot.position = ParkPosition;
        }

        private static HordeIndirectBatch MakeRing(string name, string resource)
        {
            var shader = Resources.Load<Shader>(resource);
            if (!shader || !shader.isSupported) return null;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.UploadMeshData(true);
            return new HordeIndirectBatch(mesh, 1, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        private void OnEnable()
        {
            if (model && stats && player) Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            ResetEncounter();
        }

        private void OnDestroy()
        {
            if (model) Destroy(model.transform.parent.gameObject);
            warning?.Dispose();
            shockwave?.Dispose();
            groundShadow?.Dispose();
            if (effect.IsCreated) effect.Dispose();
        }

        internal void ResetEncounter()
        {
            phase = Phase.Idle;
            hits = attacks = 0;
            lockedTarget = default;
            timer = shockTimer = 0f;
            shotDelay = 0f;
            Park();
        }

        private void Update()
        {
            if (!model || !stats || !player) return;
            using var measure = Simulate.Auto();
            var live = NativeHordeRuntime.ActiveRun;
            var world = live ? live.Enemies : null;
            if (world != boundWorld)
            {
                if (boundWorld != null) ResetEncounter();
                boundWorld = world;
            }
            runtime = live;
            if (world == null || player.Health <= 0f || RunCheckpoint.IsRestoring)
            {
                if (phase != Phase.Idle || hits != 0) ResetEncounter();
                return;
            }
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (dt <= 0f) return;
            shockTimer = Mathf.Max(0f, shockTimer - dt);
            timer -= dt;
            switch (phase)
            {
                case Phase.Idle:
                    if (hits >= RequiredHits && Rank > 0) BeginDrop(world);
                    break;
                case Phase.Falling:
                    float progress = 1f - Mathf.Clamp01(timer / config.dropDuration);
                    motionRoot.position = landing + Vector3.up * (config.dropHeight * (1f - progress * progress));
                    if (timer <= 0f) Impact(world);
                    break;
                case Phase.Fighting:
                    TickCombat(world, dt);
                    slopeLean?.Update(runtime.GroundNormal(Position));
                    break;
                case Phase.Dying:
                    if (timer <= 0f)
                    {
                        Park();
                        phase = Phase.Cooldown;
                        timer += Mathf.Max(0f, config.cooldown - DyingDuration);
                    }
                    break;
                case Phase.Cooldown:
                    if (timer <= 0f) phase = Phase.Idle;
                    break;
            }
        }

        private void BeginDrop(HordeDataWorld world)
        {
            Vector3 origin = transform.position;
            Vector3 best = origin;
            float radius = config.searchRadius;
            float bestDistance = radius * radius;
            bool priority = false;
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (!IsBoss(boss) || !boss.TryGetBossContact(out _, out _, out _)) continue;
                Vector3 point = boss.transform.position;
                float distance = (point - origin).sqrMagnitude;
                if (distance > bestDistance) continue;
                bestDistance = distance;
                best = point;
                priority = true;
            }

            if (!priority)
            {
                int targetCount = world.QuerySphere(origin, radius, nearby, planar: true);
                float cellSize = 2f * radius / 7;
                System.Array.Clear(clusterCounts, 0, clusterCounts.Length);
                System.Array.Clear(clusterSums, 0, clusterSums.Length);
                int winningCell = -1;
                for (int targetIndex = 0; targetIndex < targetCount; targetIndex++)
                {
                    var handle = nearby[targetIndex];
                    int i = world.Resolve(handle);
                    if (i < 0) continue;
                    Vector3 point = world.positions[i];
                    Vector3 delta = point - origin;
                    if (world.IsElite(i) && delta.sqrMagnitude <= bestDistance)
                    {
                        priority = true;
                        bestDistance = delta.sqrMagnitude;
                        best = point;
                    }
                    int x = Mathf.Clamp((int)((delta.x + radius) / cellSize), 0, 6);
                    int z = Mathf.Clamp((int)((delta.z + radius) / cellSize), 0, 6);
                    int cell = z * 7 + x;
                    clusterSums[cell] += point;
                    clusterCounts[cell]++;
                    if (winningCell < 0 || clusterCounts[cell] > clusterCounts[winningCell]) winningCell = cell;
                }
                if (!priority && winningCell >= 0) best = clusterSums[winningCell] / clusterCounts[winningCell];
            }

            landing = runtime.ClampRobotPosition(best);
            landing.y = runtime.RocketGround(landing);
            if (!float.IsFinite(landing.y))
            {
                landing = runtime.ClampRobotPosition(origin);
                landing.y = runtime.RocketGround(landing);
                if (!float.IsFinite(landing.y)) return;
            }

            using var measure = DeployMarker.Auto();
            rank = Mathf.Max(1, Rank);
            maximum = hp = config.maxHP + (rank - 1) * config.healthPerLevel;
            armor = config.armor + (rank - 1) * config.defensePerLevel;
            resistance = config.magicResist + (rank - 1) * config.defensePerLevel;
            hits = attacks = 0;
            attackTimer = invulnerability = flash = ghostTime = 0f;
            ghostStart = 1f;
            phase = Phase.Falling;
            timer = config.dropDuration;
            motionRoot.SetPositionAndRotation(landing + Vector3.up * config.dropHeight, Quaternion.identity);
            SetFlash(false);
            SetPresentation(true);
            SetAnimation(Idle, restart: true);
        }

        private void Impact(HordeDataWorld world)
        {
            using var measure = ImpactMarker.Auto();
            phase = Phase.Fighting;
            lockedTarget = default;
            shockTimer = .42f;
            float radius = config.landingRadius;
            int targets = world.QuerySphere(landing, radius, nearby, planar: true);
            for (int targetIndex = 0; targetIndex < targets; targetIndex++)
            {
                var handle = nearby[targetIndex];
                int i = world.Resolve(handle);
                if (i < 0 || Mathf.Abs(world.positions[i].y - landing.y) > CharacterHealth.ContactBodyHeight) continue;
                world.Stun(handle, config.stunDuration);
                world.Damage(handle, config.landingDamage, CombatDamageType.Physical, gameObject,
                    math.normalizesafe(world.positions[i] - (float3)landing) * config.knockback, abilityProc: true);
            }
            int bossCount = 0;
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (bossCount == bosses.Length) break;
                if (IsBoss(boss) && boss.TryGetBossContact(out var bound, out _, out _) &&
                    bound.SqrDistance(landing) <= radius * radius) bosses[bossCount++] = boss;
            }
            for (int bossIndex = 0; bossIndex < bossCount; bossIndex++)
            {
                var boss = bosses[bossIndex];
                bosses[bossIndex] = null;
                if (!boss || !boss.IsTargetable) continue;
                boss.StunCombat(config.stunDuration);
                boss.DealDamageWithTrueBonus(config.landingDamage, CombatDamageType.Physical, gameObject, 0f, abilityProc: true);
            }
            if (cameraShake) cameraShake.ShakeSideways(.095f, .16f);
        }

        private void TickCombat(HordeDataWorld world, float dt)
        {
            invulnerability -= dt;
            if (flash > 0f)
            {
                flash -= dt;
                if (flash <= 0f) SetFlash(false);
            }
            if (invulnerability <= 0f && world.TryContact(Position, HurtRadius, out float amount, out var type, out _))
                ReceiveEnemyHit(amount, type);
            if (hp <= 0f)
            {
                shotDelay = 0f;
                phase = Phase.Dying;
                hits = 0;
                lockedTarget = default;
                timer = DyingDuration;
                SetAnimation(Death, restart: true);
                return;
            }

            attackTimer -= Time.deltaTime;
            if (shotDelay > 0f)
            {
                shotDelay -= Time.deltaTime;
                if (shotDelay <= 0f) FireShot(world, pendingShot, pendingBurst);
                else
                {
                    Face(pendingShot.point - Position, dt);
                    return;
                }
            }
            Vector3 position = Position;
            if (!RefreshLockedTarget(world, position)) AcquireTarget(world, position);
            var target = lockedTarget;
            if (!target.boss && target.handle.generation == 0)
            {
                Vector3 follow = transform.position - position;
                follow.y = 0f;
                const float standOff = 2.4f;
                if (follow.sqrMagnitude <= standOff * standOff) SetAnimation(Idle);
                else Walk(position, follow, dt, standOff);
                return;
            }

            Vector3 motion = target.point - position;
            motion.y = 0f;
            if (target.distance <= config.attackRange * config.attackRange)
            {
                if (motion.sqrMagnitude >= .18f * .18f) Face(motion, dt);
                if (attackTimer <= 0f) BeginShot(target);
                else if (animationState != Single && animationState != Burst) SetAnimation(Idle);
                return;
            }

            Walk(position, motion, dt);
        }

        private void Walk(Vector3 position, Vector3 motion, float dt, float standOff = 0f)
        {
            float distance = motion.magnitude;
            if (distance < .001f) { SetAnimation(Idle); return; }
            Vector3 step = motion / distance * Mathf.Min(distance - standOff, config.moveSpeed * dt);
            bool moved = MoveOnGround(position + step, position.y) ||
                MoveOnGround(position + new Vector3(step.x, 0f, 0f), position.y) ||
                MoveOnGround(position + new Vector3(0f, 0f, step.z), position.y);
            if (moved)
            {
                // At high frame rates the displacement is too short to use as a facing threshold.
                Vector3 travel = Position - position;
                travel.y = 0f;
                Face(travel.normalized, dt);
            }
            SetAnimation(moved ? Run : Idle);
        }

        internal float ReceiveEnemyHit(float amount, CombatDamageType type)
        {
            if (!IsFighting || hp <= 0f || invulnerability > 0f || amount <= 0f) return 0f;
            float dealt = Mathf.Min(hp, Mathf.Max(1f, CombatDamage.Resolve(amount, type, armor, resistance, 100f)));
            invulnerability = config.contactInvulnerability;
            ghostStart = hp / maximum;
            ghostTime = Time.time;
            hp -= dealt;
            flash = .10f;
            SetFlash(true);
            return dealt;
        }

        private bool RefreshLockedTarget(HordeDataWorld world, Vector3 position)
        {
            if (lockedTarget.boss)
            {
                var boss = lockedTarget.boss;
                if (boss.PoolLease != lockedTarget.bossLease || !IsBoss(boss) ||
                    !boss.TryGetBossContact(out var bounds, out _, out _)) return false;
                lockedTarget.point = bounds.ClosestPoint(position + Vector3.up * .5f);
            }
            else
            {
                int index = world.Resolve(lockedTarget.handle);
                if (index < 0) return false;
                lockedTarget.point = world.positions[index];
            }
            int skull = world.ActiveSkullIndex;
            lockedTarget.distance = !lockedTarget.boss && skull >= 0 && world.handles[skull].Equals(lockedTarget.handle)
                ? world.SkullBodyDistanceSquared(skull, position, planar: true)
                : (lockedTarget.point - position).sqrMagnitude;
            return true;
        }

        private void AcquireTarget(HordeDataWorld world, Vector3 position)
        {
            var handle = world.GetNearestEnemy(position, config.searchRadius);
            int index = world.Resolve(handle);
            lockedTarget = index >= 0
                ? new Target { handle = handle, point = world.positions[index],
                    distance = math.distancesq(world.positions[index], position) }
                : new Target { distance = config.searchRadius * config.searchRadius };
            int skull = world.ActiveSkullIndex;
            if (skull >= 0)
            {
                float distance = world.SkullBodyDistanceSquared(skull, position, planar: true);
                if (distance < lockedTarget.distance)
                    lockedTarget = new Target { handle = world.handles[skull], point = world.positions[skull], distance = distance };
            }
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (!IsBoss(boss) || !boss.TryGetBossContact(out var bounds, out _, out _)) continue;
                var point = bounds.ClosestPoint(position + Vector3.up * .5f);
                float distance = (point - position).sqrMagnitude;
                if (distance >= lockedTarget.distance) continue;
                lockedTarget = new Target { boss = boss, bossLease = boss.PoolLease, point = point, distance = distance };
            }
        }

        private void Face(Vector3 direction, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < .0025f) return;
            var root = motionRoot;
            root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(direction), 540f * dt);
        }

        private bool MoveOnGround(Vector3 destination, float previousY)
        {
            destination = runtime.ClampRobotPosition(destination);
            if (math.distancesq(((float3)destination).xz, ((float3)Position).xz) < .000001f) return false;
            float y = runtime.RocketGround(destination);
            if (!float.IsFinite(y) || Mathf.Abs(y - previousY) > config.maxStepUpHeight) return false;
            destination.y = y;
            motionRoot.position = destination;
            return true;
        }

        private void BeginShot(Target primary)
        {
            attackTimer = 1f / Mathf.Max(.01f, config.attackSpeed * (1f + (rank - 1) * config.attackSpeedPerLevel));
            pendingBurst = attacks >= Mathf.Max(1, config.attacksPerBurst);
            pendingShot = primary;
            shotDelay = attackTimer * Mathf.Clamp(config.shotReleasePhase, .01f, .95f);
            float clipLength = pendingBurst ? burstClipLength : singleClipLength;
            SetAnimation(pendingBurst ? Burst : Single, restart: true, speed: clipLength / attackTimer);
        }

        private void FireShot(HordeDataWorld world, Target primary, bool firingBurst)
        {
            float physical = config.AttackDamageAt(rank);
            if (!firingBurst)
            {
                attacks++;
                Hit(world, primary, physical);
                return;
            }

            attacks = 0;
            int count = 0;
            int cap = Mathf.Clamp(config.burstTargets, 1, ordered.Length) - 1;
            if (cap == 0)
            {
                Hit(world, primary, physical);
                return;
            }
            Vector3 center = Position;
            float reach = config.burstRange;
            int targetCount = world.QuerySphere(center, reach, nearby);
            for (int targetIndex = 0; targetIndex < targetCount; targetIndex++)
            {
                var handle = nearby[targetIndex];
                int dense = world.Resolve(handle);
                if (dense < 0 || handle.Equals(primary.handle)) continue;
                Vector3 point = world.positions[dense];
                Insert(new Target { handle = handle, point = point, distance = (point - center).sqrMagnitude });
            }
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (boss == primary.boss || !IsBoss(boss) || !boss.TryGetBossContact(out var bounds, out _, out _)) continue;
                Vector3 point = bounds.ClosestPoint(center);
                float distance = (point - center).sqrMagnitude;
                if (distance <= reach * reach) Insert(new Target { boss = boss, bossLease = boss.PoolLease, point = point, distance = distance });
            }
            Hit(world, primary, physical);
            for (int n = 0; n < count; n++)
            {
                Hit(world, ordered[n], physical);
                ordered[n] = default;
            }

            void Insert(Target candidate)
            {
                int index = Mathf.Min(count, cap - 1);
                if (count == cap && ordered[index].distance <= candidate.distance) return;
                while (index > 0 && ordered[index - 1].distance > candidate.distance)
                {
                    ordered[index] = ordered[index - 1];
                    index--;
                }
                ordered[index] = candidate;
                count = Mathf.Min(cap, count + 1);
            }
        }

        private void Hit(HordeDataWorld world, Target target, float amount)
        {
            Vector3 point = Position;
            if (target.boss)
            {
                if (target.boss.PoolLease == target.bossLease && target.boss.IsTargetable && target.boss.DealDamageWithTrueBonus(amount, CombatDamageType.Physical,
                    gameObject, 0f, abilityProc: true) > 0f)
                    PlayerSupportUpgrades.Knockback(target.boss, point, config.knockback);
            }
            else
            {
                Vector3 impulse = target.point - point;
                impulse.y = 0f;
                world.Damage(target.handle, amount, CombatDamageType.Physical, gameObject,
                    impulse.normalized * config.knockback, abilityProc: true);
            }
        }

        private static bool IsBoss(CharacterHealth boss) => boss && boss.IsTargetable && boss.CombatEnabled;
        private void SetAnimation(int state, bool restart = false, float speed = 1f)
        {
            if (!animator || !restart && animationState == state || !animator.HasState(0, state)) return;
            animationState = state;
            animator.speed = speed;
            animator.CrossFadeInFixedTime(state, state == Single || state == Burst || phase == Phase.Falling ? 0f : .075f, 0, 0f);
        }

        private void SetFlash(bool on)
        {
            flashBlock.Clear();
            if (on) flashBlock.SetColor(BaseColor, ImpactTint);
            foreach (var renderer in renderers) renderer.SetPropertyBlock(flashBlock);
        }

        internal bool TryBar(out Vector3 anchor, out float ratio, out float2 ghost)
        {
            anchor = IsFighting ? Position + Vector3.up * config.healthBarHeight : default;
            ratio = IsFighting ? hp / maximum : 0f;
            ghost = new float2(ghostStart, ghostTime);
            return IsFighting;
        }

        private void LateUpdate()
        {
            if (warmFrame >= 0 && Time.frameCount > warmFrame)
            {
                warmFrame = -1;
                foreach (var renderer in renderers) renderer.updateWhenOffscreen = false;
                if (phase == Phase.Idle) Park();
            }

            bool falling = phase == Phase.Falling;
            bool grounded = phase is Phase.Fighting or Phase.Dying;
            if (!falling && !grounded && shockTimer <= 0f) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!view) return;

            if (grounded && groundShadow != null)
            {
                var point = Position + Vector3.up * .032f;
                float size = Mathf.Max(.7f, config.robotHurtRadius * 1.45f);
                DrawGroundEffect(groundShadow, point, size, 0f);
            }

            if (!falling && shockTimer <= 0f) return;
            float progress = falling ? 1f - Mathf.Clamp01(timer / config.dropDuration) : 1f - shockTimer / .42f;
            float radius = config.landingRadius * (falling ? 1f : Mathf.Lerp(.15f, 1f, progress));
            DrawGroundEffect(falling ? warning : shockwave, landing + Vector3.up * .09f, radius, progress);
        }

        private void DrawGroundEffect(HordeIndirectBatch batch, Vector3 point, float radius, float progress)
        {
            if (batch == null) return;
            effect[0] = new HordeGpuInstance
            {
                matrix = float4x4.TRS(point, quaternion.identity, new float3(radius, 1f, radius)),
                pose = new float4(progress, 1f, 0f, 0f)
            };
            batch.Draw(effect, 1, view, new Bounds(point, Vector3.one * (radius + 1f) * 2f));
        }
    }
}
