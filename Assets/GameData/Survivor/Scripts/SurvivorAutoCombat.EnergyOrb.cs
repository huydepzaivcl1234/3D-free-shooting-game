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

        private bool FireEnergyOrbVolley(NativeHordeRuntime native, EnergyOrbWeaponData weapon)
        {
            if (Time.time < nextAttack) return true;
            int count = OrbProjectileCount;
            float speed = ProjectileSpeed, radius = ProjectileRadius, damage = EffectiveDamage;
            int bounces = weapon.projectileBounces + Mathf.FloorToInt(Stats ? Stats.UpgradeBonus(SurvivorUpgradeId.OrbBounces) : 0f);
            var support = Stats ? Stats.Support : null;
            float crit = ProjectileCriticalChance(support);
            float impulse = support ? MonsterTerrainRules.StandardImpactSpeed *
                support.Scaled(SupportUpgradeId.ProjectileKnockback, 1f, .25f) * .01f : 0f;
            Vector3 center = transform.position + Vector3.up * weapon.muzzleHeight;
            bool hasExtras = Stats && (Stats.UpgradeLevel(SurvivorUpgradeId.TwinMagic) > 0 || TrueProjectileCount > 0 || ElementalProjectileCount > 0);
            int aimed = FindOrbTargets(native, center, count, radius, weapon.muzzleRadius);
            if (aimed == 0)
            {
                if (!CurrentTarget) nextAttack = Time.time + .05f;
                return false;
            }

            var impact = new ProjectileManager.Impact { bounceRange = Mathf.Min(weapon.bounceRange, AttackRange), bounceDamage = damage, attackRange = AttackRange };
            bool fired = false;
            for (int i = 0; i < count; i++)
            {
                int target = i % aimed;
                Vector3 origin = orbMuzzles[target];
                fired |= native.Fire(origin, orbAim[target] - origin, speed, radius, damage, weapon.lifetime, gameObject,
                    critChance: crit, critMult: Stats ? Stats.CriticalMultiplier : 2f, knockback: impulse, bounces: bounces, impact: impact, energyOrb: true);
            }
            float interval = AttackInterval;
            nextAttack = Time.time - nextAttack > interval ? Time.time + interval : nextAttack + interval;
            NativeAimPoint = orbAim[0];
            if (!fired) return false;
            if (hasExtras)
                FireNativeExtras(native, center, orbAim[0] - center, weapon.lifetime, Stats.AbilityData, impact,
                    Stats.UpgradeLevel(SurvivorUpgradeId.Ricochet));
            VolleysFired++;
            if (audioManager && shotSfx)
            {
                audioManager.PlayWorldSfx(shotSfx, center, shotVolume);
                ShotSoundsPlayed++;
            }
            return true;
        }

        private int FindOrbTargets(NativeHordeRuntime native, Vector3 center, int slots, float radius, float muzzleRadius)
        {
            native.QuerySphere(transform.position, AttackRange, nativeCandidates);
            int count = 0;
            foreach (var handle in nativeCandidates)
            {
                if (!native.TryHitCenter(handle, out var target)) continue;
                float distance = (target - center).sqrMagnitude;
                if (count == slots && distance >= orbDistance[count - 1]) continue;
                Vector3 horizontal = target - center;
                horizontal.y = 0f;
                Vector3 muzzle = center + horizontal.normalized *
                    (horizontal.sqrMagnitude > muzzleRadius * muzzleRadius ? muzzleRadius : -muzzleRadius);
                if (!native.ClearShot(muzzle, target, radius))
                {
                    muzzle = center;
                    if (!native.ClearShot(muzzle, target, radius)) continue;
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
            nativeCandidates.Clear();
            return count;
        }
    }
}
