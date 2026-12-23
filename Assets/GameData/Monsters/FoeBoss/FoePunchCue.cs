using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    /// <summary>The single source of truth for the world-space horizontal strike footprint.</summary>
    internal static class FoeMeleeSector
    {
        internal static bool Contains(Vector3 origin, Vector3 forward, Vector3 target, float radius, float elevation)
        {
            Vector3 offset = target - origin;
            if (Mathf.Abs(offset.y) > elevation) return false;
            offset.y = forward.y = 0f;
            return offset.sqrMagnitude <= radius * radius + .00001f && Vector3.Dot(offset, forward) >= -.00001f;
        }
    }

    /// <summary>Two persistent 4-vertex overlays, no gameplay colliders, lights, particles or recurring allocation.</summary>
    internal sealed class FoePunchCue : System.IDisposable
    {
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Mode = Shader.PropertyToID("_Mode");
        private static readonly int Progress = Shader.PropertyToID("_Progress");
        private static readonly int Pulse = Shader.PropertyToID("_Pulse");
        private static readonly int Opacity = Shader.PropertyToID("_Opacity");
        private static readonly Color WarningTint = new(1f, .51f, .10f, 1f);
        private static readonly Color SwingTint = new(1f, .76f, .24f, 1f);
        private static readonly Color DamageTint = new(1f, .16f, .07f, 1f);
        private static readonly Vector2[] ArcCoordinates = { new(-1, 0), new(1, 0), new(-1, 1), new(1, 1) };
        private static readonly Vector2[] MarkCoordinates = { new(-1, -1), new(1, -1), new(-1, 1), new(1, 1) };
        private static readonly int[] Indices = { 0, 2, 1, 1, 2, 3 };
        internal const float SwingSeconds = .135f;
        internal const float DamageMarkSeconds = .21f;
        private readonly MeshRenderer arc, mark;
        private readonly Mesh arcMesh, markMesh;
        private readonly Material material;
        private readonly MaterialPropertyBlock arcProperties = new(), markProperties = new();
        private readonly Vector3[] arcVertices = new Vector3[4];
        private CharacterHealth hitActor;
        private float hitRemaining;

        private FoePunchCue(Transform owner, Shader shader)
        {
            material = new Material(shader) { name = "Foe Melee Read", hideFlags = HideFlags.DontSave };
            arcMesh = MakeMesh("Foe half circle quad", ArcCoordinates);
            markMesh = MakeMesh("Foe contact marker quad", MarkCoordinates);
            arcMesh.MarkDynamic();
            arc = MakeRenderer(owner, "Foe Melee Warning", arcMesh, material);
            mark = MakeRenderer(owner, "Foe Confirmed Hit", markMesh, material);
            arcProperties.SetFloat(Mode, 0f);
            markProperties.SetFloat(Mode, 1f);
            markProperties.SetColor(Tint, DamageTint);
            markProperties.SetFloat(Progress, 1f);
        }

        internal static FoePunchCue Create(Transform owner)
        {
            var shader = Resources.Load<Shader>("FoeBoss/Foe Punch Cue");
            return shader && shader.isSupported ? new FoePunchCue(owner, shader) : null;
        }

        private static Mesh MakeMesh(string name, Vector2[] shape)
        {
            var vertices = new Vector3[4];
            for (int i = 0; i < 4; i++) vertices[i] = new Vector3(shape[i].x, 0f, shape[i].y);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.vertices = vertices;
            mesh.uv = shape;
            mesh.triangles = Indices;
            return mesh;
        }

        private static MeshRenderer MakeRenderer(Transform owner, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.hideFlags = HideFlags.DontSave;
            go.layer = owner.gameObject.layer;
            go.transform.SetParent(owner, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.enabled = false;
            return renderer;
        }

        internal void SetSector(Vector3 facing, Vector3 groundNormal, float radius)
        {
            var rotation = Quaternion.LookRotation(facing, Vector3.up);
            arc.transform.rotation = rotation;
            arc.transform.localScale = Vector3.one * radius;
            Vector3 normal = Quaternion.Inverse(rotation) * groundNormal;
            float invY = 1f / Mathf.Max(.58f, normal.y);
            for (int i = 0; i < 4; i++)
            {
                Vector2 point = ArcCoordinates[i];
                arcVertices[i] = new Vector3(point.x,
                    -(normal.x * point.x + normal.z * point.y) * invY, point.y);
            }
            // All elevation comes from the already-computed terrain normal; no extra ground casts.
            arcMesh.vertices = arcVertices;
            arcMesh.bounds = new Bounds(new Vector3(0f, 0f, .5f), new Vector3(2f, 4f, 1f));
        }

        internal void ShowSector(Vector3 origin, Vector3 facing, float progress, float swing)
        {
            arc.transform.SetPositionAndRotation(origin + Vector3.up * .055f, Quaternion.LookRotation(facing, Vector3.up));
            arcProperties.SetColor(Tint, swing > 0f ? SwingTint : WarningTint);
            arcProperties.SetFloat(Progress, progress);
            arcProperties.SetFloat(Pulse, swing);
            arcProperties.SetFloat(Opacity, 1f);
            arc.SetPropertyBlock(arcProperties);
            arc.enabled = true;
        }

        internal void HideSector() => arc.enabled = false;

        internal void ConfirmDamage(CharacterHealth actor)
        {
            hitActor = actor;
            hitRemaining = DamageMarkSeconds;
            AdvanceHitMark(0f);
        }

        internal void AdvanceHitMark(float seconds)
        {
            hitRemaining -= seconds;
            if (!hitActor || hitRemaining <= 0f)
            {
                mark.enabled = false;
                hitActor = null;
                return;
            }
            float ratio = Mathf.Clamp01(hitRemaining / DamageMarkSeconds);
            mark.transform.SetPositionAndRotation(hitActor.transform.position + Vector3.up * .069f, Quaternion.identity);
            mark.transform.localScale = Vector3.one * Mathf.Lerp(1.05f, .70f, ratio);
            markProperties.SetFloat(Opacity, Mathf.Sqrt(ratio));
            mark.SetPropertyBlock(markProperties);
            mark.enabled = true;
        }

        internal void Reset()
        {
            HideSector();
            hitRemaining = 0f;
            AdvanceHitMark(0f);
        }

        public void Dispose()
        {
            Release(arc ? arc.gameObject : null);
            Release(mark ? mark.gameObject : null);
            Release(arcMesh);
            Release(markMesh);
            Release(material);
        }

        private static void Release(Object item)
        {
            if (!item) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}

