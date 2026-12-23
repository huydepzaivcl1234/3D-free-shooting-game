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
            public Vector3 direction, origin;
            public float time, reach, range, radius, damage, critChance, critMult, knockback;
            public CombatDamageType damageType;
        }

        private struct RapierTarget
        {
            public EnemyHandle handle;
            public CharacterHealth legacy;
            public float distance;
        }

        private Vector3 rapierAim;
        private int rapierTargetCursor;
        private bool rapierHasLegacyTargets;
        private readonly List<RapierTarget> rapierTargets = new(3000);
        private readonly RapierLine[] rapierQueue = new RapierLine[RapierCapacity];
        private readonly RapierLine[] liveRapiers = new RapierLine[RapierCapacity];
        private readonly List<CharacterHealth> rapierLegacyTargets = new(256);
        private int rapierHead, rapierPending, rapierLive;
        private float nextRapier;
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
            var shader = Resources.Load<Shader>("MagicRapierThrust");
            if (!shader || !shader.isSupported || !SystemInfo.supportsIndirectArgumentsBuffer) return;
            rapierInstances = new NativeArray<HordeGpuInstance>(RapierCapacity, Allocator.Persistent);
            rapierBatch = new HordeIndirectBatch(CreateRapierMesh(), RapierCapacity, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        private void TickRapier(NativeHordeRuntime native)
        {
            var weapon = data.magicRapier;
            if (!weapon || !Stats || Stats.RapierLevel <= 0) return;
            var world = native ? native.Enemies : null;
            float now = Time.time;
            if (rapierPending == 0 && now >= nextRapier)
            {
                float size = (1f + Stats.UpgradeBonus(SurvivorUpgradeId.RapierSize) * .01f) * Stats.WeaponSizeMultiplier;
                float reach = weapon.reach * size * AttackRangeMultiplier;
                float range = Mathf.Min(reach, weapon.baseAcquireRange * size * AttackRangeMultiplier);
                rapierAim = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                if (rapierAim == Vector3.zero) rapierAim = Vector3.Cross(transform.right, Vector3.up).normalized;
                GatherRapierTargets(world, transform.position, range + weapon.radius * size);
                ScheduleRapier(weapon, now, size, reach, range);
            }

            while (rapierPending > 0 && rapierQueue[rapierHead].time <= now)
            {
                var line = rapierQueue[rapierHead];
                rapierHead = (rapierHead + 1) % RapierCapacity;
                rapierPending--;
                Vector3 root = transform.position;
                // A full pass with no survivors leaves both cursor and aim unchanged.
                // Still emit each scheduled thrust and test pots and legacy hitboxes.
                int candidates = !rapierHasLegacyTargets && world != null && world.HostileCount == 0
                    ? 0 : rapierTargets.Count;
                for (int i = 0; i < candidates; i++)
                {
                    var target = rapierTargets[rapierTargetCursor];
                    rapierTargetCursor = (rapierTargetCursor + 1) % rapierTargets.Count;
                    if (!TryRapierTarget(world, target, root, line.range + line.radius, out var delta, out _))
                        continue;
                    if (delta.sqrMagnitude > .0001f) rapierAim = delta.normalized;
                    break;
                }
                line.origin = root + Vector3.up * RapierHeight;
                line.direction = rapierAim;
                if (native) FitRapierToTerrain(native, ref line);
                if (line.reach <= 0f) continue;
                HitRapierLine(native, line);
                if (now - line.time < RapierDuration && rapierLive < liveRapiers.Length)
                    liveRapiers[rapierLive++] = line;
            }

            if (rapierPending == 0) rapierTargets.Clear();
        }

        private void GatherRapierTargets(HordeDataWorld world, Vector3 root, float range)
        {
            rapierTargets.Clear();
            rapierTargetCursor = 0;
            rapierHasLegacyTargets = false;
            if (world != null && world.HostileCount > 0)
            {
                world.QuerySphere(root, range + world.MaximumRadius, nativeCandidates, planar: true);
                foreach (var handle in nativeCandidates)
                {
                    var target = new RapierTarget { handle = handle };
                    if (!TryRapierTarget(world, target, root, range, out _, out target.distance)) continue;
                    rapierTargets.Add(target);
                }
                nativeCandidates.Clear();
            }

            foreach (var enemy in CharacterHealth.HostileWorldBarActors)
            {
                var target = new RapierTarget { legacy = enemy };
                if (!TryRapierTarget(world, target, root, range, out _, out target.distance)) continue;
                rapierTargets.Add(target);
                rapierHasLegacyTargets = true;
            }
            rapierTargets.Sort(static (a, b) => a.distance.CompareTo(b.distance));
        }

        private static bool TryRapierTarget(HordeDataWorld world, RapierTarget target, Vector3 root,
            float range, out Vector3 delta, out float distance)
        {
            delta = default;
            distance = 0f;
            Vector3 point;
            float bodyRadius = 0f;
            if (target.handle.generation != 0)
            {
                int index = world?.Resolve(target.handle) ?? -1;
                if (index < 0) return false;
                point = (Vector3)world.positions[index];
                bodyRadius = world.HitRadius(index);
            }
            else
            {
                var enemy = target.legacy;
                if (!enemy || !enemy.isActiveAndEnabled || !enemy.IsTargetable) return false;
                point = enemy.transform.position;
                if (enemy.TryGetComponent<Collider>(out var collider) && collider.enabled)
                {
                    var bounds = collider.bounds;
                    point = bounds.center;
                    bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
                }
            }

            delta = point - root;
            delta.y = 0f;
            distance = Mathf.Max(0f, delta.magnitude - bodyRadius);
            return distance <= range;
        }

        private void ScheduleRapier(MagicRapierWeaponData weapon, float now, float size, float reach, float range)
        {
            int count = Mathf.Min(RapierThrustCount, RapierCapacity);
            var stats = Stats;
            var line = new RapierLine
            {
                reach = reach, range = range, radius = weapon.radius * size,
                damage = stats.CalculateSurvivorDamage(weapon.damage + stats.UpgradeBonus(SurvivorUpgradeId.RapierDamage)),
                critChance = stats.CriticalChance + stats.UpgradeBonus(SurvivorUpgradeId.RapierCritChance) * .01f,
                critMult = stats.CriticalMultiplier + 2f * stats.UpgradeBonus(SurvivorUpgradeId.RapierCritDamage) * .01f,
                damageType = weapon.damageType, knockback = weapon.knockback
            };
            for (int i = 0; i < count; i++)
            {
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
                float armorStrike = HordeDataWorld.ArmorStrikeBonus(Stats);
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
                        gameObject, (float3)(line.direction * line.knockback), tier, weaponHit: true, armorStrike: armorStrike);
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
            DrawBatchedBolts();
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
            rapierTargets.Clear();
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

            var flash = new Color(1.24f, .31f, 1.58f, .64f);
            var violet = new Color(.75f, .12f, 1.36f, .34f);
            var steel = new Color(.57f, .26f, .81f, 1f);
            var edge = new Color(1.38f, .91f, 1.42f, 1f);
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
                Triangle(a * .48f + new Vector3(0, 0, .46f), b * .48f + new Vector3(0, 0, .46f), tip, flash);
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
