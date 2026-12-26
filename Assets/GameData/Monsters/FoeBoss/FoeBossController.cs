using System;
using System.Collections.Generic;
using GameData.Player.Script;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [RequireComponent(typeof(CharacterController), typeof(CharacterHealth))]
    [DisallowMultipleComponent]
    public sealed class FoeBossController : MonoBehaviour, IPoolableEnemy
    {
        public enum Action { Pursue, Combo, Summon, Toxic, Dead }

        [SerializeField] private FoeBossData data;
        [SerializeField] private Animator animator;
        private MonsterSpawnZone zone;
        private CharacterHealth player;
        private CharacterController playerBody;
        private CharacterController motor;
        private MonsterTerrainController terrain;
        private SlopeVisualLean slopeLean;
        private CharacterHealth health;
        private Action action;
        private float clock, nextCombo, nextSummon, nextToxic, nextPath, gravity;
        private bool firstHit, secondHit, pathPending;
        private readonly List<Vector3> path = new(24);
        private int pathIndex;
        private int animationState, comboMotionVersion;
        private const int CurrentComboMotion = 2;
        private Vector3 lockedForward;
        private float orbRemaining;
        private Vector3 orbPosition, orbForward;
        private GameObject orb;
        private readonly RaycastHit[] orbHits = new RaycastHit[20];
        private int projectileMask, meleeObstacleMask;
        private readonly RaycastHit[] meleeHits = new RaycastHit[12];
        private FoePunchCue punchCue;
        private float cueSwingAt;

        public CharacterHealth Health => health;
        internal float NextMinionCheck;
        public int MinutesAtSummon { get; private set; }
        public Action CurrentAction => action;
        public event System.Action<FoeBossController> Defeated;
        internal FoeBossData Data => data;
        // The project already uses the same terrain motor for regular authored enemies.
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int RunState = Animator.StringToHash("Base Layer.Run");
        private static readonly int ComboState = Animator.StringToHash("Base Layer.Combo");
        private static readonly int CastState = Animator.StringToHash("Base Layer.Cast");
        private static readonly int DeadState = Animator.StringToHash("Base Layer.Die");

        private void Awake()
        {
            motor = GetComponent<CharacterController>();
            projectileMask = ~LayerMask.GetMask("Enemy", "Ragdoll");
            meleeObstacleMask = LayerMask.GetMask("Default", "Ground", "Stone", "Iron", "Wood", "MapObstacle", "Wall");
            if (Application.isPlaying) punchCue = FoePunchCue.Create(transform);
            health = GetComponent<CharacterHealth>();
            terrain = new MonsterTerrainController(motor);
            if (!animator) animator = GetComponentInChildren<Animator>(true);
            if (animator) animator.applyRootMotion = false;
            health.Died += Die;
        }

        internal void Initialize(MonsterSpawnZone owner, CharacterHealth target, int minutes)
        {
            zone = owner;
            player = target;
            playerBody = target ? target.GetComponent<CharacterController>() : null;
            MinutesAtSummon = Mathf.Max(0, minutes);
            health.ConfigureSpawnHealth(data.HealthFor(MinutesAtSummon));
            health.ConfigureRegeneration(0, 5f);
            health.ConfigureDefenses(0f, 0f);
            Play(IdleState);
        }

        public void OnSpawnFromPool()
        {
            health.ResetForEnemyPool();
            terrain.Reset();
            action = Action.Pursue;
            clock = nextCombo = nextPath = gravity = 0;
            NextMinionCheck = 0f;
            nextSummon = 3.5f;
            nextToxic = 2f;
            punchCue?.Reset();
            firstHit = secondHit = pathPending = false;
            pathIndex = animationState = comboMotionVersion = 0;
            lockedForward = transform.forward;
            path.Clear();
            ClearOrb();
        }

        public void OnReturnToPool()
        {
            if (zone) zone.ForgetFoe(this);
            zone = null;
            player = null;
            playerBody = null;
            Defeated = null;
            punchCue?.Reset();
            ClearOrb();
        }

        private float CurrentPlaybackSpeed => action == Action.Combo ? data.AttackSpeed : 1f;

        private void Play(int state, bool immediate = false)
        {
            if (!animator || animationState == state || !animator.HasState(0, state)) return;
            animationState = state;
            animator.speed = CurrentPlaybackSpeed;
            if (immediate) animator.Play(state, 0, 0f);
            else animator.CrossFadeInFixedTime(state, .075f, 0, 0f);
        }

        private void Begin(Action next, int state)
        {
            action = next;
            if (next == Action.Combo) comboMotionVersion = CurrentComboMotion;
            clock = 0;
            animationState = 0; // Re-entering the same cast from another ability restarts its pose.
            firstHit = secondHit = false;
            lockedForward = transform.forward;
            if (next == Action.Combo) PrepareMeleeCue();
            else punchCue?.HideSector();
            Play(state);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || !zone || !data || RunCheckpoint.IsRestoring || zone.IsRestoringWorld) return;
            TickOrb(dt);
            punchCue?.AdvanceHitMark(dt);
            if (action == Action.Dead || !player) return;
            bool pausePose = WorldActorVisibility.ShouldPause(this) || health.CombatStunned ||
                (health.EnemyStatus && health.EnemyStatus.Airborne) ||
                (action != Action.Pursue && !player.IsTargetable);
            float speed = pausePose ? 0f : CurrentPlaybackSpeed;
            if (animator && animator.speed != speed) animator.speed = speed;
            if (pausePose)
            {
                punchCue?.HideSector();
                return;
            }

            nextCombo -= dt;
            nextToxic -= dt;
            nextSummon -= dt;
            nextPath -= dt;
            if (!player.IsTargetable) { if (action == Action.Pursue) Play(IdleState); return; }
            Vector3 target = player.transform.position;
            clock += dt;
            if (action == Action.Pursue)
            {
                PursueOrCast(target, dt);
                return;
            }

            if (action == Action.Combo) AdvanceCombo();
            else
            {
                float at = action == Action.Summon ? data.SummonAt : data.raisedAtSeconds;
                if (!firstHit && clock >= at)
                {
                    firstHit = true;
                    if (action == Action.Summon) zone.SummonFoeMinions(this);
                    else LaunchOrb();
                }
                if (clock >= Mathf.Max(at, data.castSeconds))
                {
                    if (action == Action.Summon) nextSummon = data.summonCooldown;
                    else nextToxic = data.poisonCooldown;
                    Finish();
                }
            }
            Move(Vector3.zero, target, dt);
            PresentMeleeCue();
        }

        private void AdvanceCombo()
        {
            if (!firstHit && clock + .00001f >= data.RightHitAt)
            {
                firstHit = true;
                cueSwingAt = clock;
                TryPunch(data.RightFor(MinutesAtSummon));
            }
            if (!secondHit && clock + .00001f >= data.LeftHitAt)
            {
                secondHit = true;
                cueSwingAt = clock;
                TryPunch(player.MaxHealth * data.leftMaxHealthFraction);
            }
            if (clock >= data.ComboFinishAt)
            {
                nextCombo = data.comboRecovery;
                Finish();
            }
        }


        private void Finish()
        {
            action = Action.Pursue;
            Play(IdleState);
        }

        private void PursueOrCast(Vector3 target, float dt)
        {
            Vector3 delta = target - transform.position;
            float height = Mathf.Abs(delta.y);
            delta.y = 0f;
            float distance = delta.magnitude;
            if (terrain.IsTraversing)
            {
                Pursue(target, dt);
                return;
            }

            if (nextSummon <= 0f && distance <= data.poisonRange && zone.CanAttemptFoeSummon(this))
            {
                Face(delta, dt);
                Begin(Action.Summon, CastState);
            }
            else if (nextCombo <= 0f && IsInMeleeSector(transform.forward, target))
            {
                if (!HasMeleeSight(target)) { Pursue(target, dt); return; }
                Face(delta, dt);
                Begin(Action.Combo, ComboState);
            }
            else if (nextToxic <= 0f && orbRemaining <= 0f && distance > data.poisonMinimumRange &&
                distance <= data.poisonRange && height < motor.height &&
                Vector3.Angle(transform.forward, delta) <= 20f)
            {
                Face(delta, dt);
                Begin(Action.Toxic, CastState);
            }
            else if (distance > data.meleeRange * .85f || terrain.DifferentTier(target))
            {
                Pursue(target, dt);
                return;
            }
            else
            {
                Face(delta, dt);
                Play(IdleState);
            }
            Move(Vector3.zero, target, dt);
        }

        private void Pursue(Vector3 target, float dt)
        {
            if (!terrain.TryPursue(target, data.meleeRange, false, out Vector3 direction))
            {
                var grid = WorldNavigationGrid.Instance;
                if (!MonsterTerrainController.UsesBlockTerrain && grid && grid.HasBaked && !pathPending && nextPath <= 0f)
                {
                    pathPending = true;
                    nextPath = .75f;
                    grid.RequestPath(this, transform.position, target, OnPath, motor.radius, motor.height);
                }

                Vector3 destination = target;
                if (path.Count > 0)
                {
                    while (pathIndex < path.Count - 1 &&
                        Vector3.ProjectOnPlane(path[pathIndex] - transform.position, Vector3.up).sqrMagnitude < .64f)
                        pathIndex++;
                    destination = path[pathIndex];
                }
                direction = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).normalized;
            }
            Face(direction, dt);
            float speed = FortuneRun.EnemySpeed * data.moveSpeed * (health.EnemyStatus ? health.EnemyStatus.MovementMultiplier : 1f);
            Move(direction * speed, target, dt);
            Play(RunState);
        }

        private void Move(Vector3 velocity, Vector3 target, float dt)
        {
            if (!motor || !motor.enabled) return;
            if (terrain.TryMove(velocity, dt, target)) return;
            gravity = motor.isGrounded ? -2f : Mathf.Max(-30f, gravity + Physics.gravity.y * dt);
            motor.Move((velocity + Vector3.up * gravity) * dt);
        }

        private void OnPath(bool success, List<Vector3> result)
        {
            pathPending = false;
            path.Clear();
            pathIndex = 0;
            if (success && result != null) path.AddRange(result);
        }

        private void Face(Vector3 direction, float dt)
        {
            direction.y = 0;
            if (direction.sqrMagnitude > .001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 210f * dt);
        }

        private void PrepareMeleeCue()
        {
            cueSwingAt = float.NegativeInfinity;
            if (punchCue == null) return;
            Vector3 normal = terrain.HasVisualSupport ? terrain.VisualGroundNormal : Vector3.up;
            punchCue.SetSector(lockedForward, normal, data.meleeRange);
        }

        private void PresentMeleeCue()
        {
            if (punchCue == null) return;
            float pulse = 1f - Mathf.Clamp01((clock - cueSwingAt) / FoePunchCue.SwingSeconds);
            if (action != Action.Combo || (secondHit && pulse <= 0f))
            {
                punchCue.HideSector();
                return;
            }
            float progress = secondHit ? 1f : firstHit
                ? Mathf.InverseLerp(data.RightHitAt, data.LeftHitAt, clock)
                : Mathf.InverseLerp(0f, data.RightHitAt, clock);
            punchCue.ShowSector(transform.position, lockedForward, progress, pulse);
        }

        private bool IsInMeleeSector(Vector3 forward, Vector3 target) =>
            FoeMeleeSector.Contains(transform.position, forward, target, data.meleeRange, data.meleeTargetElevation) &&
            !terrain.DifferentTier(target);

        private bool HasMeleeSight(Vector3 target)
        {
            Vector3 origin = transform.position + Vector3.up * (motor.height * .50f);
            Vector3 chest = playerBody && playerBody.enabled ? playerBody.bounds.center : target + Vector3.up * 1.0f;
            Vector3 ray = chest - origin;
            float distance = ray.magnitude;
            if (distance <= .001f) return true;
            ray /= distance;
            int count = Physics.RaycastNonAlloc(origin, ray, meleeHits, distance, meleeObstacleMask, QueryTriggerInteraction.Ignore);
            // Rare overcrowding with level props is safe: retain correct occlusion without allocating each hit.
            if (count == meleeHits.Length) return false;
            for (int i = 0; i < count; ++i)
            {
                var collider = meleeHits[i].collider;
                if (!collider || collider.transform.IsChildOf(transform) || collider.transform.IsChildOf(player.transform)) continue;
                if (collider.GetComponentInParent<CharacterHealth>()) continue;
                return false;
            }
            return true;
        }

        private void TryPunch(float damage)
        {
            Vector3 target = player.transform.position;
            if (!IsInMeleeSector(lockedForward, target) || !HasMeleeSight(target)) return;
            if (player.DealDamage(damage, CombatDamageType.Physical, gameObject) > 0f)
                punchCue?.ConfirmDamage(player);
        }


        private void LaunchOrb()
        {
            orbForward = lockedForward;
            orbPosition = transform.position + Vector3.up * motor.height * .55f + orbForward * .15f;
            orbRemaining = data.poisonRange;
            if (!orb && data.toxicOrb)
                orb = Instantiate(data.toxicOrb, transform);
            if (orb)
            {
                orb.transform.position = orbPosition;
                orb.SetActive(true);
            }
        }

        private void TickOrb(float dt)
        {
            if (orbRemaining <= 0) return;
            float distance = Mathf.Min(orbRemaining, data.poisonSpeed * dt);
            if (distance <= 0f) return;
            int count = Physics.SphereCastNonAlloc(orbPosition, data.poisonRadius, orbForward,
                orbHits, distance, projectileMask, QueryTriggerInteraction.Ignore);
            var hits = orbHits;
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(orbPosition, data.poisonRadius, orbForward, distance,
                    projectileMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float obstacle = float.PositiveInfinity;
            float impact = player && player.IsTargetable ? PlayerCapsuleEntry(data.poisonRadius) : float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (!collider || collider.transform.IsChildOf(transform)) continue;
                var h = collider.GetComponentInParent<CharacterHealth>();
                if (h && h.IsMonster) continue;
                if (h && h == player && player.IsTargetable) impact = Mathf.Min(impact, hits[i].distance);
                else obstacle = Mathf.Min(obstacle, hits[i].distance);
            }
            if (impact <= distance && impact <= obstacle)
            {
                if (!player.TryGetComponent<FoePoisonStatus>(out var poison))
                    poison = player.gameObject.AddComponent<FoePoisonStatus>();
                poison.Apply(data, gameObject);
                ClearOrb();
                return;
            }
            if (obstacle <= distance)
            {
                ClearOrb();
                return;
            }

            orbPosition += orbForward * distance;
            orbRemaining -= distance;
            if (orb) orb.transform.position = orbPosition;
            if (orbRemaining <= 0) ClearOrb();
        }

        private float PlayerCapsuleEntry(float radius)
        {
            // CharacterController is not returned reliably by Unity's swept-physics queries.
            // Test the same expanded hurt capsule explicitly, still ordered against the nearest wall.
            if (!playerBody || !playerBody.enabled) return float.PositiveInfinity;
            Transform bodyTransform = playerBody.transform;
            Vector3 scale = bodyTransform.lossyScale;
            float bodyRadius = playerBody.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfSegment = Mathf.Max(0f, playerBody.height * Mathf.Abs(scale.y) * .5f - bodyRadius);
            Vector3 center = bodyTransform.TransformPoint(playerBody.center);
            Vector3 up = bodyTransform.up;
            Vector3 start = orbPosition - center;
            float vertical = Vector3.Dot(start, up);
            float climb = Vector3.Dot(orbForward, up);
            float expanded = bodyRadius + radius;
            float r2 = expanded * expanded;
            if ((start - up * Mathf.Clamp(vertical, -halfSegment, halfSegment)).sqrMagnitude <= r2) return 0f;
            float entry = Mathf.Min(OrbSphereEntry(start - up * halfSegment, orbForward, r2),
                OrbSphereEntry(start + up * halfSegment, orbForward, r2));
            Vector3 radialStart = start - up * vertical;
            Vector3 radialDirection = orbForward - up * climb;
            float a = radialDirection.sqrMagnitude;
            if (a <= .00001f) return entry;
            float b = Vector3.Dot(radialStart, radialDirection);
            float disc = b * b - a * (radialStart.sqrMagnitude - r2);
            if (disc < 0f) return entry;
            float at = (-b - Mathf.Sqrt(disc)) / a;
            if (at >= 0f && Mathf.Abs(vertical + climb * at) <= halfSegment) entry = Mathf.Min(at, entry);
            return entry;
        }

        private static float OrbSphereEntry(Vector3 start, Vector3 forward, float r2)
        {
            float b = Vector3.Dot(start, forward);
            float disc = b * b - start.sqrMagnitude + r2;
            if (disc < 0f) return float.PositiveInfinity;
            float at = -b - Mathf.Sqrt(disc);
            return at >= 0f ? at : float.PositiveInfinity;
        }


        private void ClearOrb()
        {
            orbRemaining = 0f;
            if (orb) orb.SetActive(false);
        }

        internal void RestoreBossVisual()
        {
            animationState = 0;
            // Older builds saved a left-first combo against the same animator state name.
            // Restart the action boundary rather than replaying or reassigning its logged damage.
            if (action == Action.Combo && comboMotionVersion != CurrentComboMotion)
            {
                action = Action.Pursue;
                clock = 0;
                nextCombo = Mathf.Max(nextCombo, data.comboRecovery);
                firstHit = secondHit = false;
                Play(IdleState, immediate: true);
                if (animator) animator.Update(0f);
            }
            if (action == Action.Combo) PrepareMeleeCue();
            if (orbRemaining > 0 && data && data.toxicOrb)
            {
                if (!orb) orb = Instantiate(data.toxicOrb, transform);
                orb.transform.position = orbPosition;
                orb.SetActive(true);
            }
        }

        internal void WarpForRestoredPose(Vector3 point)
        {
            if (!motor || !motor.enabled) return;
            motor.enabled = false;
            transform.position = point;
            motor.enabled = true;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit) => terrain?.RecordGroundContact(hit);

        private void LateUpdate()
        {
            if (!animator || action == Action.Dead || !terrain.HasVisualSupport ||
                (health.EnemyStatus && health.EnemyStatus.Airborne))
            {
                slopeLean?.Reset();
                return;
            }
            if (slopeLean == null && terrain.VisualGroundNormal.y >= .9999f) return;
            slopeLean ??= new SlopeVisualLean(transform);
            slopeLean.Update(terrain.VisualGroundNormal);
        }

        private void Die()
        {
            if (action == Action.Dead) return;
            slopeLean?.Reset();
            punchCue?.Reset();
            Begin(Action.Dead, DeadState);
            if (motor) motor.enabled = false;
            ClearOrb();
            Defeated?.Invoke(this);
            EnemyGameObjectPool.ReturnOrDestroy(gameObject, data.deathSeconds + 1.5f);
        }

        private void OnDisable()
        {
            punchCue?.Reset();
            slopeLean?.Reset();
            terrain?.Reset();
            if (WorldNavigationGrid.Instance) WorldNavigationGrid.Instance.Cancel(this);
            pathPending = false;
            ClearOrb();
        }

        private void OnDestroy()
        {
            punchCue?.Dispose();
            if (health) health.Died -= Die;
        }
    }
}
