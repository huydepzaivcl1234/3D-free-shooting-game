using System.Collections.Generic;
using MiningSimulator.Ores;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAutoCombat
    {
        private const int RapierCapacity = 512;
        private const float RapierStagger = .03f, RapierDuration = .16f, RapierHeight = .8f;
        private struct RapierLine
        {
            public Vector3 direction, offset, origin;
            public EnemyHandle focusedSkull;
            public float time, reach, radius, damage, critChance, critMult, knockback, lateralOffset;
            public CombatDamageType damageType;
        }

        private readonly RapierLine[] rapierQueue = new RapierLine[RapierCapacity];
        private readonly RapierLine[] liveRapiers = new RapierLine[RapierCapacity];
        private readonly List<CharacterHealth> rapierLegacyTargets = new(256);
        private int rapierHead, rapierPending, rapierLive;
        private float nextRapier;
        private Rigidbody rapierBody;
        private Camera weaponView;
        private HordeIndirectBatch rapierBatch;
        private NativeArray<HordeGpuInstance> rapierInstances;

        public int RapierThrustCount => data && data.magicRapier && Stats
            ? Mathf.Max(1, data.magicRapier.baseProjectileCount + data.magicRapier.bonusProjectileCount +
                Mathf.FloorToInt(Stats.UpgradeBonus(SurvivorUpgradeId.RapierCount)) + Stats.BonusProjectileCount)
            : 0;

        private void InitializeRapier()
        {
            if (!data.magicRapier) return;
            rapierBody = GetComponent<Rigidbody>();
            var shader = Resources.Load<Shader>("MagicRapierThrust");
            if (!shader || !shader.isSupported || !SystemInfo.supportsIndirectArgumentsBuffer) return;
            rapierInstances = new NativeArray<HordeGpuInstance>(RapierCapacity, Allocator.Persistent);
            rapierBatch = new HordeIndirectBatch(CreateRapierMesh(), RapierCapacity, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        private void TickRapier(NativeHordeRuntime native)
        {
            var weapon = data.magicRapier;
            if (!weapon || !Stats || Stats.RapierLevel <= 0) return;
            float now = Time.time;
            if (rapierPending == 0 && now >= nextRapier)
            {
                float size = (1f + Stats.UpgradeBonus(SurvivorUpgradeId.RapierSize) * .01f) * Stats.WeaponSizeMultiplier;
                float reach = weapon.reach * size * AttackRangeMultiplier;
                var world = native ? native.Enemies : null;
                int skull = world?.ActiveSkullIndex ?? -1;
                EnemyHandle focusedSkull = default;
                Vector3 forward;
                float acquireRange = weapon.baseAcquireRange * size * AttackRangeMultiplier;
                if (skull >= 0)
                {
                    float range = Mathf.Min(acquireRange, reach);
                    if (world.SkullBodyDistanceSquared(skull, transform.position, planar: true) > range * range)
                        return;
                    focusedSkull = world.handles[skull];
                    forward = Vector3.ProjectOnPlane((Vector3)world.positions[skull] - transform.position, Vector3.up);
                }
                else
                    forward = FindRapierDirection(native, acquireRange);
                if (forward.sqrMagnitude < .0001f)
                {
                    forward = rapierBody ? rapierBody.linearVelocity : Vector3.zero;
                    forward.y = 0f;
                    if (forward.sqrMagnitude < .09f)
                        forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                }
                ScheduleRapier(weapon, forward.normalized, now, size, reach, focusedSkull);
            }

            while (rapierPending > 0 && rapierQueue[rapierHead].time <= now)
            {
                var line = rapierQueue[rapierHead];
                rapierHead = (rapierHead + 1) % RapierCapacity;
                rapierPending--;
                line.origin = transform.position + Vector3.up * RapierHeight + line.offset;
                if (line.focusedSkull.generation != 0)
                {
                    if (!native || !native.TryPosition(line.focusedSkull, out var boss)) continue;
                    Vector3 root = transform.position + Vector3.up * RapierHeight;
                    Vector3 towardBoss = Vector3.ProjectOnPlane(boss - root, Vector3.up).normalized;
                    if (towardBoss == Vector3.zero) towardBoss = line.direction;
                    line.origin = root + Vector3.Cross(Vector3.up, towardBoss) * line.lateralOffset;
                    Vector3 aim = Vector3.ProjectOnPlane(boss - line.origin, Vector3.up);
                    line.direction = aim.sqrMagnitude > .0001f ? aim.normalized : towardBoss;
                }
                if (native) FitRapierToTerrain(native, ref line);
                if (line.reach <= 0f) continue;
                HitRapierLine(native, line);
                if (now - line.time < RapierDuration && rapierLive < liveRapiers.Length)
                    liveRapiers[rapierLive++] = line;
            }
        }

        private Vector3 FindRapierDirection(NativeHordeRuntime native, float range)
        {
            Vector3 root = transform.position, direction = Vector3.zero;
            float nearest = range * range;
            if (native && native.TryPosition(native.GetNearestEnemy(root, range), out var target))
            {
                direction = target - root;
                nearest = direction.sqrMagnitude;
            }
            foreach (var enemy in CharacterHealth.HostileWorldBarActors)
            {
                if (!enemy || !enemy.isActiveAndEnabled || !enemy.IsTargetable) continue;
                Vector3 delta = enemy.transform.position - root;
                if (delta.sqrMagnitude >= nearest) continue;
                nearest = delta.sqrMagnitude;
                direction = delta;
            }
            direction.y = 0f;
            return direction;
        }

        private void ScheduleRapier(MagicRapierWeaponData weapon, Vector3 forward, float now, float size, float reach,
            EnemyHandle focusedSkull)
        {
            int count = Mathf.Min(RapierThrustCount, RapierCapacity);
            int front = Mathf.Min(count, 6), rear = count - front;
            var right = Vector3.Cross(Vector3.up, forward);
            var stats = Stats;
            var line = new RapierLine
            {
                reach = reach, radius = weapon.radius * size,
                damage = stats.CalculateSurvivorDamage(weapon.damage + stats.UpgradeBonus(SurvivorUpgradeId.RapierDamage)),
                critChance = stats.CriticalChance + stats.UpgradeBonus(SurvivorUpgradeId.RapierCritChance) * .01f,
                critMult = stats.CriticalMultiplier + 2f * stats.UpgradeBonus(SurvivorUpgradeId.RapierCritDamage) * .01f,
                damageType = weapon.damageType, knockback = weapon.knockback, focusedSkull = focusedSkull
            };
            for (int i = 0; i < count; i++)
            {
                float angle, offset;
                if (focusedSkull.generation != 0)
                {
                    angle = 0f;
                    offset = i == 0 ? 0f : ((i & 1) == 1 ? -1f : 1f) * Mathf.Min(.45f, .06f * ((i + 1) / 2));
                }
                else if (i < front)
                {
                    // Fire the precise center thrust first, then alternate left and right.
                    int pairs = (front - 1) / 2;
                    int pair = (i + 1) / 2;
                    float side = (i & 1) == 1 ? -1f : 1f;
                    bool extraCenter = (front & 1) == 0 && i == front - 1;
                    float arc = pairs > 0 && !extraCenter ? side * pair / pairs : 0f;
                    angle = arc * Mathf.Min(37.5f, 4.25f * (front - 1));
                    offset = extraCenter ? .12f : arc * .22f;
                }
                else
                {
                    float arc = rear == 1 ? 0f : (i - front) / (rear - 1f) - .5f;
                    angle = 180f + 30f * arc;
                    offset = .44f * arc;
                }
                line.direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                line.offset = right * offset;
                line.lateralOffset = offset;
                line.time = now + i * RapierStagger;
                rapierQueue[(rapierHead + i) % RapierCapacity] = line;
            }
            rapierPending = count;
            float attacksPerSecond = stats.CalculateAttacksPerSecond(stats.UpgradeBonus(SurvivorUpgradeId.RapierAttackSpeed));
            nextRapier = now + Mathf.Max(count * RapierStagger, weapon.interval * BaseFireRate / attacksPerSecond);
        }

        private static void FitRapierToTerrain(NativeHordeRuntime native, ref RapierLine line)
        {
            float baseHeight = native.RocketGround(line.origin);
            if (!float.IsFinite(baseHeight)) return;
            float clearance = Mathf.Max(.10f, line.origin.y - baseHeight);
            float previousHeight = baseHeight;
            float distance = 0f;
            int samples = Mathf.CeilToInt(line.reach / HordeEnvironmentGrid.CellSize);
            for (int sample = 1; sample <= samples; sample++)
            {
                float next = line.reach * sample / samples;
                float height = native.RocketGround(line.origin + line.direction * next);
                if (!float.IsFinite(height) || Mathf.Abs(height - previousHeight) > .75f) break;
                previousHeight = height;
                distance = next;
            }
            Vector3 segment = line.direction * distance;
            segment.y = previousHeight + clearance - line.origin.y;
            line.reach = distance > 0f ? segment.magnitude : 0f;
            if (line.reach > 0f) line.direction = segment / line.reach;
        }

        private void HitRapierLine(NativeHordeRuntime native, RapierLine line)
        {
            ForestPots.Active?.Strike(line.origin, line.origin + line.direction * line.reach, line.radius + .35f);
            var world = native ? native.Enemies : null;
            Vector3 center = line.origin + line.direction * (.5f * line.reach);
            if (world != null)
            {
                world.QuerySphere(center, .5f * line.reach + line.radius + world.MaximumRadius, nativeCandidates, planar: true);
                foreach (var handle in nativeCandidates)
                {
                    int index = world.Resolve(handle);
                    if (index < 0) continue;
                    float radius = world.HitRadius(index);
                    float height = world.tuning[world.speciesIds[index]].height * world.scales[index];
                    Vector3 point = world.positions[index];
                    point.y += Mathf.Clamp(ClosestOnRapier(line, point).y - point.y, radius, Mathf.Max(radius, height - radius));
                    Vector3 delta = point - ClosestOnRapier(line, point);
                    float combined = line.radius + radius;
                    if (delta.sqrMagnitude > combined * combined) continue;
                    int tier = CombatCritical.RollTier(line.critChance, UnityEngine.Random.value);
                    world.Damage(handle, CombatCritical.Scale(line.damage, line.critMult, tier), line.damageType,
                        gameObject, (float3)(line.direction * line.knockback), tier, weaponHit: true);
                }
                nativeCandidates.Clear();
            }

            // Damage callbacks may remove a dead boss from the registry.
            foreach (var enemy in CharacterHealth.HostileWorldBarActors)
            {
                if (!enemy || !enemy.isActiveAndEnabled || !enemy.IsTargetable) continue;
                enemy.TryGetComponent<Collider>(out var collider);
                Vector3 point = collider ? collider.bounds.center : enemy.transform.position + Vector3.up * .7f;
                float radius = line.radius;
                if (collider is CharacterController)
                {
                    var bounds = collider.bounds;
                    float bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
                    float spine = Mathf.Max(0f, bounds.extents.y - bodyRadius);
                    point.y = Mathf.Clamp(ClosestOnRapier(line, point).y, point.y - spine, point.y + spine);
                    radius += bodyRadius;
                }
                Vector3 onLine = ClosestOnRapier(line, point);
                if (collider && collider is not CharacterController)
                {
                    if (collider.Raycast(new Ray(line.origin, line.direction), out _, line.reach))
                    {
                        rapierLegacyTargets.Add(enemy);
                        continue;
                    }
                    point = collider is MeshCollider { convex: false } ? collider.bounds.ClosestPoint(onLine) : collider.ClosestPoint(onLine);
                }
                if ((point - onLine).sqrMagnitude <= radius * radius) rapierLegacyTargets.Add(enemy);
            }
            foreach (var enemy in rapierLegacyTargets)
            {
                if (!enemy || !enemy.IsTargetable) continue;
                int tier = CombatCritical.RollTier(line.critChance, UnityEngine.Random.value);
                float damage = CombatCritical.Scale(line.damage, line.critMult, tier);
                if (enemy.DealDamageWithTrueBonus(damage, line.damageType, gameObject, 0f, critTier: tier, weaponHit: true) > 0f && !enemy.TryGetBossContact(out _, out _, out _))
                    PlayerSupportUpgrades.Knockback(enemy, line.origin, line.knockback);
            }
            rapierLegacyTargets.Clear();
        }

        private static Vector3 ClosestOnRapier(RapierLine line, Vector3 point) =>
            line.origin + line.direction * Mathf.Clamp(Vector3.Dot(point - line.origin, line.direction), 0f, line.reach);

        private void LateUpdate()
        {
            if (!weaponView || !weaponView.isActiveAndEnabled) weaponView = Camera.main;
            rockets?.Draw(weaponView);
            if (rapierLive == 0) return;
            int count = 0;
            float now = Time.time;
            Bounds bounds = default;
            for (int i = 0; i < rapierLive; i++)
            {
                var line = liveRapiers[i];
                float phase = (now - line.time) / RapierDuration;
                if (phase >= 1f) continue;
                liveRapiers[count] = line;
                if (rapierBatch != null)
                {
                    Vector3 end = line.origin + line.direction * line.reach;
                    float padding = line.radius + .6f;
                    var extent = new Bounds((line.origin + end) * .5f, (Vector3.Max(line.origin, end) - Vector3.Min(line.origin, end)) +
                        Vector3.one * (2f * padding));
                    if (count == 0) bounds = extent;
                    else bounds.Encapsulate(extent);
                    var world = Matrix4x4.TRS(line.origin, Quaternion.LookRotation(line.direction),
                        new Vector3(line.radius, line.radius, line.reach));
                    rapierInstances[count] = new HordeGpuInstance { matrix = world, pose = new float4(phase, 0, 0, 0) };
                }
                count++;
            }
            rapierLive = count;
            rapierBatch?.Draw(rapierInstances, count, weaponView, bounds);
        }

        private void ClearRapier()
        {
            rapierHead = rapierPending = rapierLive = 0;
            nextRapier = 0f;
        }

        private void DisposeRapier()
        {
            rapierBatch?.Dispose();
            if (rapierInstances.IsCreated) rapierInstances.Dispose();
        }

        private static Mesh CreateRapierMesh()
        {
            var vertices = new List<Vector3>(48);
            var colors = new List<Color>(48);
            var indices = new List<int>(48);
            void Triangle(Vector3 a, Vector3 b, Vector3 c, Color tint)
            {
                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(tint); colors.Add(tint); colors.Add(tint);
                indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
            }

            var blue = new Color(.12f, .84f, 1.55f, .55f);
            var violet = new Color(.58f, .16f, 1.35f, .28f);
            var steel = new Color(.38f, .48f, .82f, 1f);
            var edge = new Color(.75f, .92f, 1.45f, 1f);
            var tip = new Vector3(0, 0, 1f);
            var basePoint = new Vector3(0, 0, .25f);
            for (int face = 0; face < 4; face++)
            {
                Vector3 a = Quaternion.AngleAxis(face * 90f, Vector3.forward) * Vector3.right;
                Vector3 b = Quaternion.AngleAxis((face + 1) * 90f, Vector3.forward) * Vector3.right;
                Triangle(basePoint + a * .22f, basePoint + b * .22f, tip, face % 2 == 0 ? edge : steel);
                Triangle(basePoint + a * .5f, basePoint + b * .5f, new Vector3(0, 0, .17f), steel);
                Triangle(basePoint + a * .5f, basePoint + b * .5f, basePoint, edge);
                Triangle(new Vector3(0, 0, .22f) + a * .13f, new Vector3(0, 0, .22f) + b * .13f,
                    new Vector3(0, 0, .05f), steel);
                Triangle(a * .82f + new Vector3(0, 0, .29f), b * .82f + new Vector3(0, 0, .29f), tip, violet);
                Triangle(a * .48f + new Vector3(0, 0, .46f), b * .48f + new Vector3(0, 0, .46f), tip, blue);
            }
            var mesh = new Mesh { name = "Magic Rapier and piercing streak" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
