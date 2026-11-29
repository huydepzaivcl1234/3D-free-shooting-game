using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class EnemyManager
    {
        private float capsulePadding;

        internal bool CastProjectile(Vector3 origin, Vector3 direction, float distance, float radius,
            int layers, out CharacterHealth target, out float hitDistance)
        {
            target = null;
            hitDistance = distance;
            if (activeCount == 0 || distance <= 0f || direction.sqrMagnitude < .000001f) return false;

            EnsureGrid();
            float padding = capsulePadding + radius;
            Vector3 end = origin + direction * distance;
            int minZ = HordeSpatialGrid.Cell(Mathf.Min(origin.z, end.z) - padding);
            int maxZ = HordeSpatialGrid.Cell(Mathf.Max(origin.z, end.z) + padding);

            int zStep = direction.z >= 0f ? 1 : -1;
            int firstZ = zStep > 0 ? minZ : maxZ;
            int pastZ = (zStep > 0 ? maxZ : minZ) + zStep;
            for (int z = firstZ; z != pastZ; z += zStep)
            {
                // Intersect the sweep with each expanded grid row. Long diagonal shots
                // visit a narrow strip instead of the entire enclosing rectangle.
                float start = 0f, finish = hitDistance;
                if (Mathf.Abs(direction.z) > .000001f)
                {
                    float a = (z - padding - origin.z) / direction.z;
                    float b = (z + 1f + padding - origin.z) / direction.z;
                    start = Mathf.Max(0f, Mathf.Min(a, b));
                    finish = Mathf.Min(finish, Mathf.Max(a, b));
                    if (start > finish) continue;
                }
                float x0 = origin.x + direction.x * start;
                float x1 = origin.x + direction.x * finish;
                int minX = HordeSpatialGrid.Cell(Mathf.Min(x0, x1) - padding);
                int maxX = HordeSpatialGrid.Cell(Mathf.Max(x0, x1) + padding);
                for (int x = minX; x <= maxX; x++)
                {
                    for (int i = grid.Head(x, z); i >= 0; i = grid.Next(i))
                    {
                        var unit = units[i];
                        if ((layers & (1 << unit.RenderLayer)) == 0) continue;
                        Vector3 offset = origin - unit.AimCenter(positions[i]);
                        float capsuleRadius = unit.CapsuleRadius + radius;
                        float height = unit.CapsuleHalfAxis + capsuleRadius;
                        float endY = offset.y + direction.y * hitDistance;
                        if ((offset.y > height && endY > height) || (offset.y < -height && endY < -height)) continue;
                        if (!IntersectCapsule(offset, direction, unit.CapsuleHalfAxis, capsuleRadius, hitDistance,
                                out float candidate) || unit.Bridge is null || !IsHostile(i) || !unit.Capsule.enabled) continue;
                        hitDistance = candidate;
                        target = unit.Bridge.Health;
                    }
                }
            }

            return target != null;
        }

        private static bool IntersectCapsule(Vector3 origin, Vector3 direction, float halfAxis,
            float radius, float limit, out float distance)
        {
            distance = limit;
            float radiusSquared = radius * radius;
            float axisOffset = origin.y - Mathf.Clamp(origin.y, -halfAxis, halfAxis);
            float horizontalSquared = origin.x * origin.x + origin.z * origin.z;
            // Unity's sphere cast ignores colliders already overlapped at the origin.
            if (horizontalSquared + axisOffset * axisOffset <= radiusSquared) return false;

            float a = direction.x * direction.x + direction.z * direction.z;
            if (a > .000001f)
            {
                float b = origin.x * direction.x + origin.z * direction.z;
                float discriminant = b * b - a * (horizontalSquared - radiusSquared);
                if (discriminant >= 0f)
                {
                    float contact = (-b - Mathf.Sqrt(discriminant)) / a;
                    if (contact >= 0f && contact < distance && Mathf.Abs(origin.y + direction.y * contact) <= halfAxis)
                        distance = contact;
                }
            }

            Vector3 axis = Vector3.up * halfAxis;
            CheckCap(origin - axis, direction, radiusSquared, ref distance);
            if (halfAxis > 0f) CheckCap(origin + axis, direction, radiusSquared, ref distance);
            return distance < limit;
        }

        private static void CheckCap(Vector3 origin, Vector3 direction, float radiusSquared, ref float distance)
        {
            float b = Vector3.Dot(origin, direction);
            float discriminant = b * b - (origin.sqrMagnitude - radiusSquared);
            if (discriminant < 0f) return;
            float contact = -b - Mathf.Sqrt(discriminant);
            if (contact >= 0f && contact < distance) distance = contact;
        }
    }
}
