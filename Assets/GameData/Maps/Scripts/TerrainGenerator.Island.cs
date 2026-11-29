using UnityEngine;

namespace MiningSimulator.Ores
{
    public sealed partial class TerrainGenerator
    {
        [SerializeField, Min(.25f)] private float playableEdgeInset = .6f;
        [SerializeField] private float waterPlaneY = -10f;
        public Vector2 PlayableMinXZ { get; private set; }
        public Vector2 PlayableMaxXZ { get; private set; }
        internal float FallThreshold => waterPlaneY - 2f;
        private BoxCollider[] islandWalls;
        private PhysicsMaterial islandWallMaterial;

        private void ConfigureIslandPerimeter()
        {
            var origin = transform.position;
            PlayableMinXZ = new Vector2(origin.x + playableEdgeInset, origin.z + playableEdgeInset);
            PlayableMaxXZ = new Vector2(origin.x + worldSize - playableEdgeInset, origin.z + worldSize - playableEdgeInset);
            if (!Application.isPlaying) return;
            if (islandWalls == null)
            {
                var walls = new GameObject("Island Perimeter Colliders") { layer = LayerMask.NameToLayer("Ignore Raycast") };
                walls.transform.SetParent(transform, false);
                islandWallMaterial = new PhysicsMaterial("Island Perimeter Zero Friction")
                {
                    staticFriction = 0f, dynamicFriction = 0f, bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum
                };
                islandWalls = new BoxCollider[4];
                for (int i = 0; i < 4; i++)
                {
                    var wall = walls.AddComponent<BoxCollider>();
                    wall.sharedMaterial = islandWallMaterial;
                    islandWalls[i] = wall;
                }
            }

            const float thickness = 4f;
            float bottom = FallThreshold - 5f - origin.y;
            float top = maxHeight + 18f;
            float height = top - bottom, y = (top + bottom) * .5f;
            float middle = worldSize * .5f, length = worldSize + thickness * 2f;
            for (int i = 0; i < 4; i++)
            {
                float edge = (i & 1) == 0 ? playableEdgeInset - thickness * .5f : worldSize - playableEdgeInset + thickness * .5f;
                islandWalls[i].center = i < 2 ? new Vector3(edge, y, middle) : new Vector3(middle, y, edge);
                islandWalls[i].size = i < 2 ? new Vector3(thickness, height, length) : new Vector3(length, height, thickness);
            }
        }

        internal bool TryFindIslandRecovery(Vector3 position, float radius, float bodyHeight, out Vector3 result)
        {
            var nav = WorldNavigationGrid.Instance;
            if (CheckRecovery(position, radius, bodyHeight, nav, out result)) return true;
            for (int ring = 1; ring <= 12; ring++)
                for (int direction = 0; direction < 8; direction++)
                {
                    float angle = direction * .78539816f;
                    var candidate = position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * 1.25f);
                    if (CheckRecovery(candidate, radius, bodyHeight, nav, out result)) return true;
                }
            return false;
        }

        private bool CheckRecovery(Vector3 point, float radius, float bodyHeight, WorldNavigationGrid nav, out Vector3 ground)
        {
            point.x = Mathf.Clamp(point.x, PlayableMinXZ.x + radius, PlayableMaxXZ.x - radius);
            point.z = Mathf.Clamp(point.z, PlayableMinXZ.y + radius, PlayableMaxXZ.y - radius);
            return TryGetFlatSupport(point, radius, out ground, out _) &&
                (!nav || !nav.HasBaked || nav.IsCapsulePlacementClear(ground, radius, bodyHeight));
        }
    }
}
