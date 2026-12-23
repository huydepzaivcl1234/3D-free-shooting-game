using System;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Game Data/Survivor/Island Settings")]
    public sealed class SurvivorIslandSettings : ScriptableObject
    {
        [Serializable]
        public sealed class Layout
        {
            [Header("Footprint and terraces")]
            [HideInInspector] public bool flatGround; // Read checkpoints made with the old flat layout.
            [Tooltip("Keep terrace surfaces from dipping below their base height.")]
            public bool fillSurfaceDips;
            [Tooltip("Block terrain only. Level the tops of terraces without changing ramps or cliffs.")]
            public bool flattenTerraceSurfaces;
            [Tooltip("Length of each side of the island, in metres.")]
            [Range(80f, 480f)] public float worldSize = 320f;
            [Range(4, 32)] public int tilesPerSide = 20;
            [Range(2, 7)] public int terraceSteps = 4;
            [Min(1f)] public float maxHeight = 30f;
            [Tooltip("Higher values generate more uphill transitions.")]
            [Range(.2f, 3f)] public float hilliness = 2.08f;
            [Tooltip("Block terrain only. Zero derives the angle from max height, terrace count and tile size.")]
            [Range(0f, 34.5f)] public float blockRampAngle;

            [Tooltip("Frequency of downward ramps and low routes between hills.")]
            [Range(0f, 1f)] public float terraceDescent;
            [Tooltip("Block terrain only. Adds broad bumps and hollows between usable flats.")]
            [Range(0f, 3f)] public float surfaceRelief;

            [Header("Heightmap terrain")]
            [Range(.5f, .98f)] public float cliffSharpness = .86f;
            [Min(.001f)] public float noiseScale = .024f;
            [Min(3)] public int rampHalfWidth = 6;
            [Min(6)] public int rampHalfLength = 10;

            [Header("Coast")]
            [Min(.25f)] public float playableEdgeInset = .6f;
            public float waterPlaneY = -10f;
        }

        [Serializable]
        public sealed class Interactables
        {
            internal const int MaximumPerType = 50;
            [Header("Map counts")]
            [Range(0, MaximumPerType)] public int woodenChests = 10;
            [Range(0, MaximumPerType)] public int abilityLootBoxes = 14;
            [Range(0, MaximumPerType)] public int chargeShrines = 9;
            [Range(0, MaximumPerType)] public int greedShrines = 3;
            [Range(0, MaximumPerType)] public int challengeShrines = 2;
            [Range(0, MaximumPerType)] public int bloodyShrines = 2;
            [Range(0, MaximumPerType)] public int succShrines = 1;
            [Range(0, MaximumPerType)] public int lanterns = 9;
            [Range(0, MaximumPerType)] public int bossShrines;

            [Header("Shared placement")]
            [Min(4f), Tooltip("Horizontal separation in metres between any two map interactables.")]
            public float minimumSpacing = 20f;
            [Min(0f)] public float startAreaRadius = 20f;
            [Min(0), Tooltip("Maximum across all types near the run start. A radius of zero disables the zone.")]
            public int startAreaLimit = 2;
            [Min(0f)] public float localAreaRadius = 35f;
            [Min(0), Tooltip("Reject a new position if this many interactables are already within the local radius. Zero disables this check.")]
            public int localAreaLimit = 4;
        }

        public Layout layout = new();
        public Interactables interactables = new();
    }
}
