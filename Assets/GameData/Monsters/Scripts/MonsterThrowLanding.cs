using UnityEngine;

namespace MiningSimulator.Ores
{
    internal readonly struct MonsterThrowLanding
    {
        internal const float Radius = .85f;
        private const float MaxClearance = .55f;
        private static readonly int GroundMask = LayerMask.GetMask("Ground");
        private static readonly int ObstacleMask = LayerMask.GetMask("Wall", "MapObstacle");
        private static readonly Color WarningColor = new(1f, .22f, .12f, .85f);

        internal readonly Vector3 Center, Normal;
        internal Vector3 End => Center + Vector3.up * .10f;
        internal bool IsSet => Normal.y > 0f;

        private MonsterThrowLanding(Vector3 center, Vector3 normal)
        {
            Center = center;
            Normal = normal;
        }

        internal static bool TryLock(CharacterHealth player, out MonsterThrowLanding landing)
        {
            landing = default;
            if (!player || !player.IsTargetable) return false;
            var position = player.transform.position;
            if (player.TryGetComponent<Collider>(out var body) && body.enabled)
            {
                position.x = body.bounds.center.x;
                position.z = body.bounds.center.z;
                position.y = body.bounds.min.y;
            }
            // Sample below the feet, not above the head where a different terrace might be hit.
            if (!Physics.Raycast(position + Vector3.up * .20f, Vector3.down, out var floor, 10f,
                    GroundMask, QueryTriggerInteraction.Ignore) || floor.normal.y < .6f)
                return false;
            landing = new MonsterThrowLanding(floor.point, floor.normal);
            return true;
        }

        internal bool Contains(CharacterHealth player)
        {
            if (!IsSet || !player || !player.IsTargetable) return false;
            Vector3 feet = player.transform.position;
            if (player.TryGetComponent<Collider>(out var body) && body.enabled)
            {
                feet = body.bounds.center;
                feet.y = body.bounds.min.y;
            }
            float height = Vector3.Dot(feet - Center, Normal) / Normal.y;
            if (height > MaxClearance || height < -.35f) return false;
            Vector3 plane = feet - Vector3.up * height;
            return (plane - Center).sqrMagnitude <= Radius * Radius &&
                !Physics.Linecast(Center + Vector3.up * .25f, plane + Vector3.up * .25f,
                    ObstacleMask, QueryTriggerInteraction.Ignore);
        }

        internal static bool Blocked(Vector3 previous, Vector3 next) =>
            Physics.Linecast(previous, next, GroundMask | ObstacleMask, QueryTriggerInteraction.Ignore);

        internal bool Show(GameObject host, ref MonsterAttackWarning warning)
        {
            var shader = Shader.Find("Mining Simulator/Monster Attack Warning");
            if (!shader || !shader.isSupported) return false;
            if (!warning) warning = host.AddComponent<MonsterAttackWarning>();
            warning.ShowGrounded(Center, Normal, Radius, WarningColor, shader);
            return true;
        }
    }
}
