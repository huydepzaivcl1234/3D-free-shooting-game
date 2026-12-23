using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Optional, asset-authored additions to the monster spawn table.</summary>
    [CreateAssetMenu(menuName = "Survivor/Game Data/Monster Spawn Roster")]
    public sealed class MonsterSpawnRoster : ScriptableObject
    {
        [SerializeField] private List<MonsterSpawnEntry> entries = new();
        public IReadOnlyList<MonsterSpawnEntry> Entries => entries;
        [Header("Optional night thief encounters (share the field cap)")]
        public MonsterSpawnEntry nightThief;
        [Tooltip("Separate night-only encounter, never added to the ordinary daily pool.")]
        public MonsterSpawnEntry nightSkullclaw;
        [Min(0)] public int thievesPerNight = 1;
        [Range(0f, .95f)] public float nightThiefStartProgress = .05f;
    }
}
