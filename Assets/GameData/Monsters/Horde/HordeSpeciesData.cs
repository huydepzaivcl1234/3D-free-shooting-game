using UnityEngine;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Survivor/Native Horde Species")]
    public sealed class HordeSpeciesData : ScriptableObject
    {
        public MonsterRewardData rewards;
        public HordeVatData vat;
        public string prefabName;
        public float modelScale = 1f;
        public bool flies;
        public Vector3 projectileMuzzle;
        [Min(0f)] public float moveSpeed = 3f;
        [Min(0f)] public float climbSpeed = 4f;
        [Min(.05f)] public float radius = .41f;
        [Min(.1f)] public float height = 1.18f;
        [Min(0f)] public float startingArmor;
        [Min(0f)] public float startingMagicResistance;
        [Min(0f)] public float maxStackHeight = 1.8f;
        [Min(0f)] public float separationStrength = 14f;
    }
}
