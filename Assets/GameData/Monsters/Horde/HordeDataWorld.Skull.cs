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
            if (i >= 0) currentHPs[i] = math.min(maxHPs[i], currentHPs[i] + math.max(0f, amount));
        }

        internal void RestoreSkullHealth(EnemyHandle handle, float health)
        {
            int i = Resolve(handle);
            if (i >= 0) currentHPs[i] = math.clamp(health, 1f, maxHPs[i]);
        }

        internal float SkullHealth(EnemyHandle handle)
        {
            int i = Resolve(handle);
            return i < 0 ? 0f : currentHPs[i];
        }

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
            skullDeathTime = Time.time;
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
            float phase = (Time.time - skullDeathTime) / .12f;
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
