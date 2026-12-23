using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        private HordeIndirectBatch contactWarnings;

        private void InitializeContactWarnings(int capacity) =>
            contactWarnings = CreateContactWarningBatch(capacity, "Horde Elite Slam Warning");

        internal static HordeIndirectBatch CreateContactWarningBatch(int capacity, string meshName)
        {
            var shader = Resources.Load<Shader>("HordeContactWarning");
            if (!shader || !shader.isSupported) return null;
            var mesh = new Mesh { name = meshName };
            mesh.vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f),
                new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.UploadMeshData(true);
            return new HordeIndirectBatch(mesh, capacity, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        internal void DrawContactWarnings(Camera camera, Bounds bounds, HordeEnvironmentGrid environment)
        {
            if (contactWarnings == null || !camera) return;
            int queued = 0;
            for (int i = 0; i < Count; i++)
            {
                if (isEliteFlags[i] == 0 || affiliations[i] != 0 || animStates[i] != 1 ||
                    attackTargets[i].generation != 0) continue;
                var stats = tuning[speciesIds[i]];
                if (stats.ranged || stats.flies) continue;
                float hitAt = EliteSlamHitTime(stats.attackDuration / EliteStats, stats.hitMoment);
                if (animTimers[i] >= hitAt) continue;
                var point = positions[i];
                float floor = environment.Ground(point);
                if (math.isfinite(floor)) point.y = floor;
                point.y += .048f;
                float radius = stats.range * scales[i];
                renderScratch[queued++] = new HordeGpuInstance
                {
                    matrix = float4x4.TRS(point, quaternion.identity, new float3(radius, 1f, radius)),
                    pose = new float4(animTimers[i] / hitAt, 0, 0, 0)
                };
            }
            contactWarnings.Draw(renderScratch, queued, camera, bounds);
        }

        private static float EliteSlamHitTime(float attackDuration, float hitMoment) =>
            math.max(.28f, attackDuration * hitMoment);

        internal void ApplyPlayerContact(CharacterHealth player, float elapsedSeconds)
        {
            if (!player.CanTakeContactDamage) return;
            if (TryContact(player.transform.position, player.ContactHurtRadius, out float amount, out var type, out var source))
                player.TakeContactDamage(amount, type, source, elapsedSeconds);
        }

        internal void Stun(EnemyHandle target, float duration)
        {
            int index = Resolve(target);
            if (index < 0) return;
            var value = statuses[index];
            value.stunTime = math.max(value.stunTime, duration * SkullControlMultiplier(index));
            statuses[index] = value;
        }

        internal bool TryContact(float3 root, float radius, out float amount, out CombatDamageType type, out GameObject source)
        {
            float ceiling = root.y + CharacterHealth.ContactBodyHeight;
            float best = float.PositiveInfinity;
            amount = 0f;
            type = CombatDamageType.Physical;
            source = null;
            if (HostileCount > 0)
            {
                EnsureGrid();
                float search = radius + MaximumRadius;
                int2 min = Cell(root - search), max = Cell(root + search);
                for (int z = min.y; z <= max.y; z++)
                    for (int x = min.x; x <= max.x; x++)
                        if (cells.TryGetFirstValue(new int2(x, z), out int i, out var iterator))
                            do
                            {
                                if (affiliations[i] != 0 || (statuses[i].stunTime > 0f || statuses[i].airDuration > 0f)) continue;
                                var point = positions[i];
                                var stats = tuning[speciesIds[i]];
                                float combined = radius + stats.radius * scales[i];
                                if (point.y >= ceiling || point.y + stats.height * scales[i] <= root.y ||
                                    math.any(math.abs(root.xz - point.xz) > combined)) continue;
                                float distance = math.distancesq(root.xz, point.xz);
                                if (distance >= best || distance > combined * combined) continue;
                                float damage = AttackDamage(i);
                                if (damage <= 0f) continue;
                                best = distance;
                                amount = damage;
                                type = species[speciesIds[i]].rewards.attackDamageType;
                            } while (cells.TryGetNextValue(out i, ref iterator));
            }

            // GameObject bosses keep their authored special attacks and use the same contact window.
            foreach (var boss in CharacterHealth.ActiveLegacyMonsters)
            {
                if (!boss || !boss.CombatEnabled || !boss.IsTargetable || boss.CombatStunned ||
                    !boss.TryGetBossContact(out var body, out float damage, out var attackType) ||
                    body.min.y >= ceiling || body.max.y <= root.y) continue;
                float combined = radius + Mathf.Max(body.extents.x, body.extents.z);
                var center = new float2(body.center.x, body.center.z);
                if (damage <= 0f || math.any(math.abs(root.xz - center) > combined)) continue;
                float distance = math.distancesq(root.xz, center);
                if (distance >= best || distance > combined * combined) continue;
                best = distance;
                amount = damage;
                type = attackType;
                source = boss.gameObject;
            }
            return amount > 0f;
        }
    }
}
