using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAutoCombat
    {
        private const int MaxOrbProjectiles = 128;
        private readonly Vector3[] orbAim = new Vector3[MaxOrbProjectiles];
        private readonly Vector3[] orbMuzzles = new Vector3[MaxOrbProjectiles];
        private readonly float[] orbLift = new float[MaxOrbProjectiles];
        private float previousOrbInterval;
        private int orbCursor;
        private float nextOrbSound;

        private float OrbSpacing(int total)
        {
            float interval = Mathf.Max(.001f, AttackInterval) / total;
            float now = Time.time;
            if (previousOrbInterval > 0f && interval != previousOrbInterval && nextAttack > now)
                nextAttack = now + Mathf.Min(1f, (nextAttack - now) / previousOrbInterval) * interval;
            previousOrbInterval = interval;
            return interval;
        }

        private int OrbsDue(float interval, int total)
        {
            float now = Time.time;
            // Only make up shots from this frame, never bank a burst while out of range.
            nextAttack = Mathf.Max(nextAttack, now - Mathf.Min((8 * total - 1) * interval, Time.deltaTime));
            return Mathf.Clamp(1 + Mathf.FloorToInt((now - nextAttack) / interval), 1, 8 * total);
        }

        private int OrbIndex(int count, int total)
        {
            if (orbCursor >= total) orbCursor = 0;
            // Interleave bonus shots while keeping the first shot a regular orb.
            int before = (orbCursor * count + total - 1) / total;
            return (orbCursor + 1) * count > before * total
                ? before : count + orbCursor - before;
        }

        private void AdvanceOrb(float interval, int total)
        {
            if (orbCursor == 0) VolleysFired++;
            orbCursor = (orbCursor + 1) % total;
            nextAttack += interval;
        }

        private void PlayOrbSound(Vector3 center)
        {
            if (!audioManager || !shotSfx || Time.time < nextOrbSound) return;
            nextOrbSound = Time.time + .06f;
            audioManager.PlayWorldSfx(shotSfx, center, shotVolume);
            ShotSoundsPlayed++;
        }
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
            float now = Time.time;
            int count = OrbProjectileCount;
            int extra = TrueProjectileCount;
            int total = count + extra;
            float interval = OrbSpacing(total);
            if (now < nextAttack) return true;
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
                if (!CurrentTarget) nextAttack = now;
                return false;
            }

            NativeAimPoint = orbAim[0];
            var impact = new ProjectileManager.Impact
            {
                bounceRange = Mathf.Min(range, weapon.bounceRange * Mathf.Sqrt(speed / weapon.projectileSpeed * OrbSizeMultiplier)),
                bounceDamage = damage, attackRange = range, weaponHit = true,
                orbTrail = Mathf.Min(1.65f, speed * Mathf.Clamp(interval * .38f, .016f, .065f))
            };
            int due = OrbsDue(interval, total);
            float bonusDamage = extra == 0 ? 0f : damage * Stats.AbilityData.epic.trueBarrage.attackDamagePercent * .01f;
            float critMultiplier = Stats ? Stats.CriticalMultiplier : 2f;
            var source = gameObject;
            for (int shot = 0; shot < due; shot++)
            {
                int i = OrbIndex(count, total);
                bool fired;
                int cycle = orbCursor == 0 ? VolleysFired : VolleysFired - 1;
                bool bonus = i >= count;
                int target = bonus ? 0 : i % aimed;
                Vector3 aim = orbAim[target];
                Vector3 origin = orbMuzzles[target];
                float lift = orbLift[target];
                float reach = speed * lifetime;
                if (aimed == 1 || bonus)
                {
                    Vector3 candidate = SingleTargetOrbMuzzle(center, aim, aimed == 1 ? i : i - count,
                        aimed == 1 ? total : extra, cycle,
                        weapon.muzzleRadius, radius);
                    if (!TryOrbMuzzle(native, center, aim, candidate, radius, reach, ref origin, ref lift, maxRaise: .35f))
                        TryOrbMuzzle(native, center, aim, Vector3.Lerp(center, candidate, .55f),
                            radius, reach, ref origin, ref lift, maxRaise: .35f);
                }
                else
                {
                    int lanes = 1 + (count - 1 - target) / aimed;
                    float lane = lanes > 1 ? 2f * (i / aimed) / (lanes - 1) - 1f :
                        interval < .25f ? ((cycle & 1) == 0 ? -1f : 1f) : 0f;
                    if (lane != 0f)
                    {
                        var side = Vector3.Cross(Vector3.up, aim - center).normalized;
                        float width = Mathf.Clamp(Mathf.Max(weapon.muzzleRadius, radius * 1.8f), .35f, 1.25f);
                        var offset = side * (lane * width);
                        if (interval < .25f)
                            offset += Vector3.up * ((cycle & 1) == 0 ? .14f : .48f);
                        TryOrbMuzzle(native, center, aim, origin + offset, radius, reach, ref origin, ref lift);
                    }
                }
                impact.arcHeight = lift;
                impact.arcDuration = lift > 0f ? (aim - origin).magnitude / speed : 0f;
                if (bonus)
                {
                    var bonusImpact = new ProjectileManager.Impact
                    {
                        arcHeight = lift, arcDuration = impact.arcDuration, orbTrail = impact.orbTrail
                    };
                    fired = native.Fire(origin, aim - origin, speed, radius, bonusDamage, lifetime, source,
                        CombatDamageType.True, impact: bonusImpact, energyOrb: true);
                }
                else fired = native.Fire(origin, aim - origin, speed, radius, damage, lifetime, source,
                    critChance: crit, critMult: critMultiplier,
                    knockback: impulse, bounces: bounces, impact: impact, energyOrb: true);
                if (!fired) return true;
                AdvanceOrb(interval, total);
                PlayOrbSound(center);
            }
            return true;
        }

        private static Vector3 SingleTargetOrbMuzzle(Vector3 center, Vector3 aim, int index, int count,
            int volley, float muzzleRadius, float projectileRadius)
        {
            // Spread across the player's silhouette so front and back shots don't overlap.
            Vector3 forward = Vector3.ProjectOnPlane(aim - center, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float side = (volley & 1) == 0 ? -1f : 1f;
            if (count == 1)
                return center + right * (side * muzzleRadius) + Vector3.up * .28f;

            const int rowSize = 7;
            int row = index / rowSize;
            int slots = Mathf.Min(rowSize, count - row * rowSize);
            float lane = slots == 1 ? 0f : 2f * (index % rowSize) / (slots - 1) - 1f;
            float angle = lane * 1.32f + side * .13f;
            float width = Mathf.Clamp(Mathf.Max(muzzleRadius * 1.55f, projectileRadius * slots * .55f), 1f, 2.1f);
            float rise = .12f + Mathf.Cos(angle) * width * .85f + (row % 4) * .45f;
            return center + right * (Mathf.Sin(angle) * width) + Vector3.up * rise
                - forward * (row / 4 * .32f);
        }

        private static bool TryOrbMuzzle(NativeHordeRuntime native, Vector3 center, Vector3 aim, Vector3 candidate,
            float radius, float reach, ref Vector3 origin, ref float lift, float maxRaise = float.PositiveInfinity)
        {
            float initialHeight = candidate.y;
            candidate = KeepOrbAboveGround(native, candidate, radius);
            if (candidate.y - initialHeight > maxRaise || (aim - candidate).sqrMagnitude > reach * reach ||
                !native.TryOrbPath(center, candidate, radius, out _) ||
                !native.TryOrbPath(candidate, aim, radius, out float candidateLift))
                return false;
            origin = candidate;
            lift = candidateLift;
            return true;
        }

        private void FireLegacyOrbStream()
        {
            int count = OrbProjectileCount;
            int total = count + TrueProjectileCount;
            float spacing = OrbSpacing(total);
            if (Time.time < nextAttack) return;
            int due = OrbsDue(spacing, total);
            Vector3 center = Origin;
            float radius = ProjectileRadius;
            float damage = EffectiveDamage;
            float bonusDamage = TrueProjectileCount > 0 ? damage * Stats.AbilityData.epic.trueBarrage.attackDamagePercent * .01f : 0f;
            for (int shot = 0; shot < due; shot++)
            {
                int i = OrbIndex(count, total);
                bool bonus = i >= count;
                var target = volleyTargets[i % volleyTargets.Count];
                Vector3 aim = Point(target);
                Vector3 candidate = SingleTargetOrbMuzzle(center, aim, i, total,
                    orbCursor == 0 ? VolleysFired : VolleysFired - 1, data.energyOrb.muzzleRadius, radius);
                if (!ClearLegacyOrbMuzzle(center, candidate, aim, target))
                {
                    candidate = Vector3.Lerp(center, candidate, .55f);
                    if (!ClearLegacyOrbMuzzle(center, candidate, aim, target)) candidate = center;
                }
                if (bonus)
                    Launch(target, bonusDamage,
                        true, CombatDamageType.True, false, candidate);
                else Launch(target, damage, origin: candidate);
                AdvanceOrb(spacing, total);
                PlayOrbSound(center);
            }
        }

        private bool ClearLegacyOrbMuzzle(Vector3 center, Vector3 candidate, Vector3 aim, CharacterHealth target)
        {
            Vector3 offset = candidate - center;
            if (FirstCollision(center, offset, offset.magnitude, out _)) return false;
            Vector3 direction = aim - candidate;
            return !FirstCollision(candidate, direction, direction.magnitude, out var hit) || hit == target;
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
                if ((muzzle - target).sqrMagnitude > travelSquared || !native.TryOrbPath(muzzle, target, radius, out float lift))
                {
                    muzzle = center;
                    if ((muzzle - target).sqrMagnitude > travelSquared || !native.TryOrbPath(muzzle, target, radius, out lift)) return;
                }
                int at = Mathf.Min(count, slots - 1);
                while (at > 0 && distance < orbDistance[at - 1])
                {
                    orbDistance[at] = orbDistance[at - 1];
                    orbAim[at] = orbAim[at - 1];
                    orbMuzzles[at] = orbMuzzles[at - 1];
                    orbLift[at] = orbLift[at - 1];
                    at--;
                }
                orbDistance[at] = distance;
                orbAim[at] = target;
                orbMuzzles[at] = muzzle;
                orbLift[at] = lift;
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
