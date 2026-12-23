using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        private NativeArray<HordeGpuInstance> skullDeathPose;
        private int skullDeathSpecies = -1, skullRecycleSlot = -1;
        private float skullDeathTime, skullDeathYaw, skullDeathScale, skullResistance;
        private float3 skullDeathPoint;
        private EnemyHandle activeSkull;
        // Small hits must still subtract from a boss with millions of HP.
        private double skullHealth;

        internal int ActiveSkullIndex => Resolve(activeSkull);

        internal float SkullBodyDistanceSquared(int index, float3 point, bool planar = false)
        {
            float radius = HitRadius(index);
            float3 offset = SkullAimPoint(index, point.y) - point;
            float distance = planar ? math.length(offset.xz) : math.length(offset);
            float gap = math.max(0f, distance - radius);
            return gap * gap;
        }

        internal float3 SkullAimPoint(int index, float height)
        {
            float3 center = HitCenter(index);
            float spine = math.max(0f, center.y - positions[index].y - HitRadius(index));
            center.y = math.clamp(height, center.y - spine, center.y + spine);
            return center;
        }

        internal static bool RobotInAggroRange(float3 enemy, float3 robot, float radius)
        {
            float2 offset = enemy.xz - robot.xz;
            return math.all(math.abs(offset) <= radius) && math.lengthsq(offset) <= radius * radius;
        }

        private float SkullControlMultiplier(int dense) => tuning[speciesIds[dense]].skull ? 1f - skullResistance : 1f;

        internal void SetSkullProgress(EnemyHandle handle, float speed, float resistance)
        {
            int index = Resolve(handle);
            if (index < 0) return;
            speedMultipliers[index] = speed;
            skullResistance = math.saturate(resistance);
        }

        internal void HealSkull(EnemyHandle handle, float amount)
        {
            int i = Resolve(handle);
            if (i < 0 || !handle.Equals(activeSkull)) return;
            skullHealth = math.min(maxHPs[i], skullHealth + math.max(0f, amount));
            currentHPs[i] = (float)skullHealth;
        }

        internal void RestoreSkullHealth(EnemyHandle handle, double health)
        {
            int i = Resolve(handle);
            if (i < 0 || !handle.Equals(activeSkull)) return;
            skullHealth = math.clamp(health, double.Epsilon, maxHPs[i]);
            currentHPs[i] = (float)skullHealth;
        }

        internal double SkullHealth(EnemyHandle handle) =>
            handle.Equals(activeSkull) && Resolve(handle) >= 0 ? skullHealth : 0d;

        internal bool CanSkullAttack(EnemyHandle handle)
        {
            int i = Resolve(handle);
            return i >= 0 && statuses[i].stunTime <= 0f && statuses[i].airDuration <= 0f;
        }

        private static HordeGpuInstance SkullPose(float3 point, float yaw, float time, int id, float scale, float hit, bool chase)
        {
            float phase = math.frac(id * .6180339f) * 6.2831853f;
            float frame = math.floor((time + phase) * 12f) / 12f;
            float sway = math.sin(frame * 6.5f);
            point.y += math.abs(sway) * .28f;
            float reaction = math.saturate(hit / .09f);
            var rotation = math.mul(quaternion.RotateY(yaw), quaternion.EulerXYZ(chase ? .27925f : 0f, 0f, sway * .17453f));
            float3 squash = new float3(1f + .28f * reaction, 1f - .28f * reaction, 1f + .28f * reaction);
            return new HordeGpuInstance { matrix = float4x4.TRS(point, rotation, squash * scale),
                pose = new float4(phase, 0f, reaction, 0f) };
        }

        private void RecordSkullDeath(int dense, int handleSlot)
        {
            ReleaseSkullDeathSlot();
            skullRecycleSlot = handleSlot;
            skullDeathSpecies = speciesIds[dense];
            skullDeathTime = Time.unscaledTime;
            skullDeathPoint = positions[dense];
            skullDeathYaw = yaw[dense];
            skullDeathScale = tuning[skullDeathSpecies].modelScale * scales[dense];
        }

        private void ReleaseSkullDeathSlot()
        {
            if (skullRecycleSlot >= 0) freeHandles[freeCount++] = skullRecycleSlot;
            skullDeathSpecies = skullRecycleSlot = -1;
        }

        private void DrawSkullDeath(Camera camera, Bounds bounds)
        {
            if (skullDeathSpecies < 0) return;
            float phase = (Time.unscaledTime - skullDeathTime) / .12f;
            if (phase >= 1f) { ReleaseSkullDeathSlot(); return; }
            if (!camera) return;
            var point = skullDeathPoint + new float3(0f, 1.35f * phase, 0f);
            skullDeathPose[0] = new HordeGpuInstance
            {
                matrix = float4x4.TRS(point, quaternion.RotateY(skullDeathYaw + phase * 6.2831853f),
                    new float3(skullDeathScale * (1f - phase))),
                pose = new float4(0f, 0f, 1f - phase, 0f)
            };
            renderers[skullDeathSpecies].Draw(skullDeathPose, 1, camera, bounds);
        }
    }
}
