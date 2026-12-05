using System;
using GameData.Player.Script;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        private readonly GameObject[] airborneSources;
        private NativeList<EnemyHandle> airborneLandings;
        private float[] airborneHits;
        private int airborneStride = 10;

        private void RecordAirborneHit(int dense, int slot, PlayerStats stats, GameObject source)
        {
            int level = stats.UpgradeLevel(SurvivorUpgradeId.Airborne);
            if (level <= 0) return;

            var status = statuses[dense];
            float control = SkullControlMultiplier(dense);
            if (status.airDuration > 0f || status.airCooldown > 0f || control <= 0f) return;
            var rule = stats.AbilityData.uncommon.airborne;
            int required = math.max(1, rule.requiredHits);
            if (required > airborneStride) GrowAirborneHistory(required);

            int start = slot * airborneStride;
            float now = Time.time;
            float oldest = now - math.max(.01f, rule.hitWindow);
            while (status.airComboCount > 0 && airborneHits[start + status.airComboHead] < oldest)
            {
                status.airComboHead = (status.airComboHead + 1) % airborneStride;
                status.airComboCount--;
            }
            airborneHits[start + (status.airComboHead + status.airComboCount) % airborneStride] = now;
            if (++status.airComboCount >= required)
            {
                status.airComboCount = status.airComboHead = 0;
                status.airElapsed = 0f;
                status.airDuration = math.max(.01f, rule.flightDuration * control);
                status.airHeight = math.max(0f, rule.height * control);
                status.airBaseY = positions[dense].y;
                status.airDamage = maxHPs[dense] * rule.enemyMaxHealthPercent * .01f + rule.landingDamage.At(level);
                status.airCooldownOnLanding = math.max(0f, rule.cooldown);
                airborneSources[slot] = source;
            }
            statuses[dense] = status;
        }

        private void GrowAirborneHistory(int stride)
        {
            var larger = new float[checked(airborneSources.Length * stride)];
            for (int i = 0; i < Count; i++)
            {
                int slot = handles[i].index;
                var status = statuses[i];
                for (int hit = 0; hit < status.airComboCount; hit++)
                    larger[slot * stride + hit] = airborneHits[slot * airborneStride +
                        (status.airComboHead + hit) % airborneStride];
                status.airComboHead = 0;
                statuses[i] = status;
            }
            airborneHits = larger;
            airborneStride = stride;
        }

        private void ResolveAirborneLandings()
        {
            for (int i = 0; i < airborneLandings.Length; i++)
            {
                var handle = airborneLandings[i];
                int dense = Resolve(handle);
                if (dense < 0) continue;
                var source = airborneSources[handle.index];
                airborneSources[handle.index] = null;
                int tier = CombatCritical.RollAbility(source);
                float amount = CombatCritical.Scale(statuses[dense].airDamage, CombatCritical.AbilityMultiplier(source), tier);
                Damage(handle, amount, CombatDamageType.Physical, source, float3.zero, tier,
                    abilityProc: true, countAirborne: false);
            }
        }
    }
}
