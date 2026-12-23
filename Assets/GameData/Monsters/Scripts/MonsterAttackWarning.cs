using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>A reusable world-space disk. Progress is driven by the attack's normalized contact frame.</summary>
    public sealed class MonsterAttackWarning : MonoBehaviour
    {
        private GameObject disk;
        private Material material;
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private readonly RaycastHit[] groundHits = new RaycastHit[32];
        public void Show(Vector3 center, float radius, Color color, Shader shader, Transform owner)
        {
            if (shader == null) return;
            EnsureDisk(shader);
            MoveCenter(center, owner);
            ConfigureDisk(radius, color, false);
        }

        internal void ShowGrounded(Vector3 point, Vector3 normal, float radius, Color color, Shader shader)
        {
            EnsureDisk(shader);
            disk.transform.SetPositionAndRotation(point + normal * .045f,
                Quaternion.FromToRotation(Vector3.back, normal));
            ConfigureDisk(radius, color, true);
        }

        private void EnsureDisk(Shader shader)
        {
            if (disk == null)
            {
                disk = GameObject.CreatePrimitive(PrimitiveType.Quad);
                disk.name = "Monster Area Warning (world space)";
                var collider = disk.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                material = new Material(shader);
                var renderer = disk.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private void ConfigureDisk(float radius, Color color, bool dashed)
        {
            disk.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            material.SetColor("_Color", color);
            material.SetFloat("_Dashed", dashed ? 1f : 0f);
            SetProgress(0f);
            disk.SetActive(true);
        }
        public void MoveCenter(Vector3 center, Transform owner)
        {
            if (disk == null) return;
            // Ignore the monster and other actors: the marker belongs on ground, never on a head.
            int count = Physics.RaycastNonAlloc(center + Vector3.up * 3f, Vector3.down, groundHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.transform.IsChildOf(owner) || hit.collider.GetComponentInParent<CharacterHealth>() != null || hit.normal.y < .6f) continue;
                if (hit.distance < distance) { distance = hit.distance; center.y = hit.point.y; }
            }
            disk.transform.SetPositionAndRotation(center + Vector3.up * .035f, Quaternion.Euler(90f, 0f, 0f));
        }
        public void SetProgress(float progress) { if (material != null) material.SetFloat(Progress, Mathf.Clamp01(progress)); }
        public void Hide() { if (disk != null) disk.SetActive(false); }
        private void OnDisable() => Hide();
        private void OnDestroy()
        {
            if (disk != null) Destroy(disk);
            if (material != null) Destroy(material);
        }
    }
}
