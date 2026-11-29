using System.Collections.Generic;
using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    internal static class SurvivorTargetQuery
    {
        private static readonly List<EnemyUnit> horde = new(128);
        private static readonly List<CharacterHealth> nearestCandidates = new(128);

        internal static bool UsesGrid(CharacterHealth health)
        {
            var unit = health.HordeUnit;
            return unit && unit.ManagerIndex >= 0 && EnemyManager.Instance;
        }

        internal static Vector3 HitCenter(CharacterHealth health)
        {
            var unit = health.HordeUnit;
            if (unit) return unit.AimCenter(unit.PositionRoot.position);
            var collider = health.GetComponent<Collider>();
            return collider ? collider.bounds.center : health.transform.position + Vector3.up * .7f;
        }

        internal static void CollectHorde(List<EnemyUnit> results, Vector3 center, float radius, bool planar)
        {
            var manager = EnemyManager.Instance;
            if (manager) manager.QueryTargets(center, radius, results, planar);
            else results.Clear();
        }

        internal static void Collect(List<CharacterHealth> results, Vector3 center, float radius,
            bool planar = false, bool aimCenter = false, CharacterHealth exclude = null)
        {
            results.Clear();
            var manager = EnemyManager.Instance;
            if (manager)
            {
                manager.QueryTargets(center, radius, horde, planar, aimCenter);
                foreach (var unit in horde)
                {
                    var health = unit.Bridge ? unit.Bridge.Health : null;
                    if (health && health != exclude) results.Add(health);
                }
                horde.Clear();
            }

            float squared = radius * radius;
            var fallback = manager ? CharacterHealth.ActiveLegacyMonsters : CharacterHealth.HostileWorldBarActors;
            foreach (var health in fallback)
            {
                if (!health || health == exclude || !health.isActiveAndEnabled || !health.IsTargetable) continue;
                Vector3 delta = (aimCenter ? HitCenter(health) : health.transform.position) - center;
                if (planar) delta.y = 0f;
                if (delta.sqrMagnitude <= squared) results.Add(health);
            }
        }

        internal static CharacterHealth Nearest(Vector3 center, float radius, CharacterHealth exclude)
        {
            Collect(nearestCandidates, center, radius, exclude: exclude);
            CharacterHealth closest = null;
            float best = radius * radius;
            foreach (var health in nearestCandidates)
            {
                float distance = (health.transform.position - center).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                closest = health;
            }
            nearestCandidates.Clear();
            return closest;
        }
    }
}
