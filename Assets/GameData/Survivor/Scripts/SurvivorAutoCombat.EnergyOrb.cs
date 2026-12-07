using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAutoCombat
    {
        private const int MaxOrbProjectiles = 128;
        private readonly Vector3[] orbAim = new Vector3[MaxOrbProjectiles];
        private readonly Vector3[] orbMuzzles = new Vector3[MaxOrbProjectiles];
        private readonly float[] orbDistance = new float[MaxOrbProjectiles];

        public int OrbProjectileCount => data && data.energyOrb ? Mathf.Clamp(data.energyOrb.projectileCount +
            Mathf.FloorToInt(Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.OrbCount) : 0f) + (Stats ? Stats.BonusProjectileCount : 0), 1, MaxOrbProjectiles) : 1;

        private float OrbSizeMultiplier => (1f + (Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.ProjectileSize) +
            Stats.UpgradeBonus(SurvivorUpgradeId.OrbSize) : 0f) * .01f) * (Stats ? Stats.WeaponSizeMultiplier : 1f);
        private float OrbLifetime => data.energyOrb.lifetime * Mathf.Max(.1f,
            1f + (ProjectileSpeed / data.energyOrb.projectileSpeed - 1f) * .15f + (OrbSizeMultiplier - 1f) * .25f);
        internal float OrbAcquireRange => Mathf.Min(ProjectileSpeed * OrbLifetime, AttackRangeMultiplier *
            Mathf.Min(data.energyOrb.maximumAcquireRange, data.energyOrb.baseAcquireRange * Mathf.Sqrt(ProjectileSpeed / data.energyOrb.projectileSpeed * OrbSizeMultiplier)));

        private bool FireEnergyOrbVolley(NativeHordeRuntime native, EnergyOrbWeaponData weapon, float range, float best)
        {
            if (Time.time < nextAttack && !CurrentTarget) return true;
            int count = OrbProjectileCount;
            float speed = ProjectileSpeed, radius = ProjectileRadius, damage = EffectiveDamage;
            int bounces = weapon.projectileBounces + Mathf.FloorToInt(Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.OrbBounces) : 0f);
            var support = Stats ? Stats.Support : null;
            float crit = ProjectileCriticalChance(support);
            float impulse = weapon.knockback + (support ? MonsterTerrainRules.StandardImpactSpeed *
                support.Scaled(SupportUpgradeId.ProjectileKnockback, 1f, .25f) * .01f : 0f);
            Vector3 center = transform.position + Vector3.up * weapon.muzzleHeight;
            float lifetime = OrbLifetime;
            int aimed = FindOrbTargets(native, center, count, radius, weapon.muzzleRadius, range, speed * lifetime, best);
            if (aimed == 0)
            {
                if (!CurrentTarget) nextAttack = Time.time + .05f;
                return false;
            }

            NativeAimPoint = orbAim[0];
            if (Time.time < nextAttack) return true;
            var impact = new ProjectileManager.Impact
            {
                bounceRange = Mathf.Min(range, weapon.bounceRange * Mathf.Sqrt(speed / weapon.projectileSpeed * OrbSizeMultiplier)),
                bounceDamage = damage, attackRange = range, weaponHit = true
            };
            bool fired = false;
            for (int i = 0; i < count; i++)
            {
                int target = i % aimed;
                Vector3 origin = orbMuzzles[target];
                fired |= native.Fire(origin, orbAim[target] - origin, speed, radius, damage, lifetime, gameObject,
                    critChance: crit, critMult: Stats ? Stats.CriticalMultiplier : 2f, knockback: impulse, bounces: bounces, impact: impact, energyOrb: true);
            }
            float interval = AttackInterval;
            nextAttack = Time.time - nextAttack > interval ? Time.time + interval : nextAttack + interval;
            if (!fired) return false;
            FireNativeExtras(native, center, orbAim[0] - center, lifetime);
            VolleysFired++;
            if (audioManager && shotSfx)
            {
                audioManager.PlayWorldSfx(shotSfx, center, shotVolume);
                ShotSoundsPlayed++;
            }
            return true;
        }

        private int FindOrbTargets(NativeHordeRuntime native, Vector3 center, int slots, float radius, float muzzleRadius,
            float range, float travelReach, float nearestLegacy)
        {
            var world = native.Enemies;
            if (world == null || world.HostileCount == 0) return 0;
            Vector3 root = transform.position;
            var search = world.SearchTargets(root, range);
            float rangeSquared = range * range, travelSquared = travelReach * travelReach;
            int count = 0;
            center = KeepOrbAboveGround(native, center, radius);
            int skull = world.ActiveSkullIndex;
            if (skull >= 0)
                Consider(world.SkullAimPoint(skull, center.y), world.SkullBodyDistanceSquared(skull, center));
            while (search.Next(count == slots ? orbDistance[count - 1] : rangeSquared, out int index))
            {
                if (index == skull) continue;
                float distance = (root - (Vector3)world.positions[index]).sqrMagnitude;
                Consider(world.HitCenter(index), distance);
            }
            return count;

            void Consider(Vector3 target, float distance)
            {
                if (distance > rangeSquared || (count == 0 && distance > nearestLegacy) ||
                    (count == slots && distance >= orbDistance[count - 1])) return;
                target = KeepOrbAboveGround(native, target, radius);
                Vector3 horizontal = target - center;
                horizontal.y = 0f;
                Vector3 muzzle = center + horizontal.normalized *
                    (horizontal.sqrMagnitude > muzzleRadius * muzzleRadius ? muzzleRadius : -muzzleRadius);
                muzzle = KeepOrbAboveGround(native, muzzle, radius);
                if ((muzzle - target).sqrMagnitude > travelSquared || !native.ClearShot(muzzle, target, radius))
                {
                    muzzle = center;
                    if ((muzzle - target).sqrMagnitude > travelSquared || !native.ClearShot(muzzle, target, radius)) return;
                }
                int at = Mathf.Min(count, slots - 1);
                while (at > 0 && distance < orbDistance[at - 1])
                {
                    orbDistance[at] = orbDistance[at - 1];
                    orbAim[at] = orbAim[at - 1];
                    orbMuzzles[at] = orbMuzzles[at - 1];
                    at--;
                }
                orbDistance[at] = distance;
                orbAim[at] = target;
                orbMuzzles[at] = muzzle;
                count = Mathf.Min(count + 1, slots);
            }
        }

        private static Vector3 KeepOrbAboveGround(NativeHordeRuntime native, Vector3 point, float radius)
        {
            float ground = native.RocketGround(point);
            if (float.IsFinite(ground)) point.y = Mathf.Max(point.y, ground + radius + .04f);
            return point;
        }
    }
}
