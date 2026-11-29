using UnityEngine;

namespace MiningSimulator.Ores
{
    [CreateAssetMenu(menuName = "Survivor/Horde VAT")]
    public sealed class HordeVatData : ScriptableObject
    {
        public Mesh mesh;
        public Shader shader;
        public Texture2D positions, normals, albedo;
        public Material[] sourceMaterials;
        public int moveFrames, attackFrames;
        public int packedVertexWidth, rowsPerFrame;
        public float moveDuration, attackDuration;
    }
}
