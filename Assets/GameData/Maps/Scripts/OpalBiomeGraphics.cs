using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    internal sealed class OpalBiomeGraphics : MonoBehaviour
    {
        private const string AssetRoot = "Maps/OpalBiome/";
        private const int Capacity = 192;
        private static Material ground;
        private static bool groundLoaded;
        private static TerrainLayer[] fallbackLayers;
        private static bool fallbackLoaded;
        private readonly Mesh[] reeds = new Mesh[4];
        private readonly Quaternion[] bases = new Quaternion[4];
        private readonly RenderParams[] renders = new RenderParams[4];
        private readonly Matrix4x4[][] batches = new Matrix4x4[4][];
        private readonly int[] batchCounts = new int[4];
        private readonly Matrix4x4[] rest = new Matrix4x4[Capacity];
        private readonly Plane[] planes = new Plane[6];
        private int count;
        private Camera view;

        internal static Material BlockSurface
        {
            get
            {
                if (!groundLoaded)
                {
                    ground = Resources.Load<Material>(AssetRoot + "OpalLoam Terrain");
                    groundLoaded = true;
                }
                return ground;
            }
        }

        internal static TerrainLayer[] TerrainLayers(TerrainLayer[] original)
        {
            if (!fallbackLoaded)
            {
                var flat = Resources.Load<TerrainLayer>(AssetRoot + "OpalLoam Meadow");
                var cliff = Resources.Load<TerrainLayer>(AssetRoot + "OpalLoam Cliff");
                var soil = Resources.Load<TerrainLayer>(AssetRoot + "OpalLoam Soil");
                if (flat && cliff && soil) fallbackLayers = new[] { flat, cliff, soil };
                fallbackLoaded = true;
            }
            return fallbackLayers ?? original;
        }

        private static MeshFilter Model(string name)
        {
            var root = Resources.Load<GameObject>(AssetRoot + name);
            return root ? root.GetComponentInChildren<MeshFilter>() : null;
        }

        internal static void ReplaceVisual(Transform root, MeshFilter model, Material material, IProceduralArena terrain, bool tree)
        {
            if (!model || !material) return;
            var originals = root.GetComponentsInChildren<MeshRenderer>();
            bool found = false, casts = false;
            Bounds authored = default;
            foreach (var source in originals)
            {
                if (!source.enabled || !source.gameObject.activeInHierarchy ||
                    !source.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                casts |= source.shadowCastingMode != ShadowCastingMode.Off;
                var local = filter.sharedMesh.bounds;
                for (int n = 0; n < 8; n++)
                {
                    var corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((n & 1) == 0 ? -1 : 1, (n & 2) == 0 ? -1 : 1, (n & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(source.transform.TransformPoint(corner));
                    if (!found) { authored = new Bounds(p, Vector3.zero); found = true; }
                    else authored.Encapsulate(p);
                }
            }
            if (!found || authored.size.y < .015f) return;
            var mesh = model.sharedMesh;
            var visualBounds = mesh.bounds;
            float baseY = tree ? visualBounds.min.y : 0f;
            float scaleY = authored.size.y / Mathf.Max(.01f, visualBounds.max.y - baseY);
            // Keep the two-dimensional already-occupied footprint from this seeded placement.
            var scale = new Vector3(
                authored.size.x / visualBounds.size.x,
                scaleY,
                authored.size.z / visualBounds.size.z);
            var offset = new Vector3(authored.center.x - scale.x * visualBounds.center.x, -baseY * scaleY,
                authored.center.z - scale.z * visualBounds.center.z);
            if (!tree && terrain.TrySample(root.TransformPoint(offset), out var surface, out _))
                offset.y = root.InverseTransformPoint(surface).y;
            var o = new GameObject(tree ? "Veilwood" : "Riftstone") { layer = root.gameObject.layer };
            o.transform.SetParent(root, false);
            o.transform.localPosition = offset;
            o.transform.localScale = scale;
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = o.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
            foreach (var old in originals) old.enabled = false;

            var lod = o.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(tree ? .023f : .018f, new Renderer[] { renderer }) });
            lod.RecalculateBounds();
        }

        internal static MeshFilter Tree => Model("Veilwood");
        internal static MeshFilter Stone => Model("Riftstone");
        internal static Material Bark => Resources.Load<Material>(AssetRoot + "Veilwood");
        internal static Material Slate => Resources.Load<Material>(AssetRoot + "Riftstone");

        internal bool PlaceReeds(IProceduralArena arena, List<Vector3> reserved)
        {
            var material = Resources.Load<Material>(AssetRoot + "CirrusReed");
            if (!material || !material.shader.isSupported) return false;
            string[] meshNames = { "CirrusReed_A_Full", "CirrusReed_B_Full", "CirrusReed_A_Lite", "CirrusReed_B_Lite" };
            for (int k = 0; k < 4; k++)
            {
                var model = Model(meshNames[k]);
                if (!model || !model.sharedMesh || model.sharedMesh.subMeshCount != 1) return false;
                reeds[k] = model.sharedMesh;
                bases[k] = model.transform.rotation;
                batches[k] = new Matrix4x4[Capacity];
                renders[k] = new RenderParams(material)
                {
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true
                };
            }
            bool gpu = SystemInfo.supportsInstancing && material.enableInstancing;
            var rng = new System.Random(arena.Seed ^ 0x7523A);
            var terrain = arena as TerrainGenerator;
            Vector3 origin = arena.Center;
            int mask = LayerMask.GetMask("MapObstacle");
            Physics.SyncTransforms();
            for (int cluster = 0; cluster < 240 && count < Capacity; cluster++)
            {
                // Start with a few restrained nearby clusters for a visible transition at spawn.
                Vector3 point;
                if (cluster < 16)
                {
                    float angle = cluster * 2.39996323f;
                    float radius = 5.65f + cluster * .52f;
                    point = origin + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                }
                else if (terrain)
                {
                    point = new Vector3(Mathf.Lerp(terrain.PlayableMinXZ.x + 1.1f, terrain.PlayableMaxXZ.x - 1.1f, (float)rng.NextDouble()),
                        0, Mathf.Lerp(terrain.PlayableMinXZ.y + 1.1f, terrain.PlayableMaxXZ.y - 1.1f, (float)rng.NextDouble()));
                }
                else break;
                if (!arena.TryGetFlatSupport(point, 1.15f, out var ground, out _) ||
                    (terrain && !terrain.IsOnConnectedGround(ground)) ||
                    !MapFeaturePopulator.HasLootClearance(reserved, ground, 3.1f) ||
                    Physics.CheckSphere(ground + Vector3.up * .36f, 1.05f, mask, QueryTriggerInteraction.Ignore)) continue;
                int clusterCount = 3 + rng.Next(3);
                for (int i = 0; i < clusterCount && count < (gpu ? Capacity : 64); i++)
                {
                    float yaw = (float)rng.NextDouble() * 360f;
                    float radius = .24f + .76f * (float)rng.NextDouble();
                    var pos = ground + Quaternion.Euler(0f,yaw,0f) * Vector3.forward * radius;
                    if (!arena.TrySample(pos, out pos, out var n) || n.y < .985f) continue;
                    float scale = .59f + (float)rng.NextDouble() * .58f;
                    if (!gpu)
                    {
                        var o = new GameObject("Cirrus Reed Lite");
                        o.transform.SetParent(transform, false);
                        o.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0) * bases[2 + (count & 1)]);
                        o.transform.localScale = Vector3.one * scale;
                        var mf = o.AddComponent<MeshFilter>();mf.sharedMesh = reeds[2 + (count & 1)];
                        var mr = o.AddComponent<MeshRenderer>();mr.sharedMaterial = material;
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                        var lod = o.AddComponent<LODGroup>();
                        lod.SetLODs(new[] { new LOD(.018f, new Renderer[] { mr }) });lod.RecalculateBounds();
                    }
                    else rest[count] = Matrix4x4.TRS(pos - n * .004f,
                        Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0,yaw,0) * bases[count & 1], Vector3.one * scale);
                    count++;
                }
            }
            enabled = gpu && count > 0;
            return true;
        }

        private void LateUpdate()
        {
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            if (!view) return;
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            var eye = view.transform.position;
            Array.Clear(batchCounts, 0, 4);
            for (int i = 0; i < count; i++)
            {
                var point = (Vector3)rest[i].GetColumn(3);
                float d2 = (point - eye).sqrMagnitude;
                if (d2 > 42f * 42f || !GeometryUtility.TestPlanesAABB(planes, new Bounds(point, Vector3.one * 1.2f))) continue;
                int k = (d2 <= 19f * 19f ? 0 : 2) + (i & 1);
                batches[k][batchCounts[k]++] = rest[i];
            }
            for (int k = 0; k < 4; k++)
            {
                if (batchCounts[k] == 0) continue;
                renders[k].camera = view;
                Graphics.RenderMeshInstanced(renders[k], reeds[k], 0, batches[k], batchCounts[k]);
            }
        }
    }
}