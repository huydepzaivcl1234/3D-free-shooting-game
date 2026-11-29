using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    // Only the prefab's render data is used. Projectile motion and hit tests stay in ProjectileManager.
    internal sealed class HordeProjectileVisuals : IDisposable
    {
        private struct Part
        {
            public Mesh mesh;
            public int submesh;
            public Material material;
            public Matrix4x4 local;
        }

        private sealed class Batch
        {
            public readonly List<Part> parts = new();
            public readonly List<Matrix4x4> poses = new(64);
        }

        private readonly Dictionary<GameObject, int> ids = new();
        private readonly Dictionary<Material, Material> materials = new();
        private readonly List<Batch> batches = new();
        private readonly Matrix4x4[] drawMatrices = new Matrix4x4[511];

        public int Register(GameObject prefab)
        {
            if (!prefab || !SystemInfo.supportsInstancing) return 0;
            if (ids.TryGetValue(prefab, out int id)) return id;
            var batch = new Batch();
            Transform root = prefab.transform;
            var rootLocal = Matrix4x4.TRS(root.localPosition, root.localRotation, root.localScale);
            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var mesh = filter.sharedMesh;
                var authored = renderer.sharedMaterials;
                var local = rootLocal * root.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int i = 0; i < authored.Length; i++)
                {
                    var source = authored[i];
                    if (!source || !source.shader.isSupported) continue;
                    if (!materials.TryGetValue(source, out var material))
                    {
                        material = new Material(source) { enableInstancing = true };
                        materials.Add(source, material);
                    }
                    batch.parts.Add(new Part { mesh = mesh, submesh = Math.Min(i, mesh.subMeshCount - 1), material = material, local = local });
                }
            }
            if (batch.parts.Count > 0)
            {
                batches.Add(batch);
                id = batches.Count;
            }
            ids.Add(prefab, id);
            return id;
        }

        public void Add(int id, Vector3 position, Vector3 direction, float scale)
        {
            var facing = direction.sqrMagnitude > .000001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            batches[id - 1].poses.Add(Matrix4x4.TRS(position, facing, Vector3.one * scale));
        }

        public void Draw(Camera camera)
        {
            foreach (var batch in batches)
            {
                if (camera && batch.poses.Count > 0)
                    foreach (var part in batch.parts)
                    {
                        var render = new RenderParams(part.material)
                        {
                            camera = camera,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = false
                        };
                        for (int start = 0; start < batch.poses.Count; start += drawMatrices.Length)
                        {
                            int count = Math.Min(drawMatrices.Length, batch.poses.Count - start);
                            for (int i = 0; i < count; i++) drawMatrices[i] = batch.poses[start + i] * part.local;
                            Graphics.RenderMeshInstanced(render, part.mesh, part.submesh, drawMatrices, count);
                        }
                    }
                batch.poses.Clear();
            }
        }

        public void Dispose()
        {
            foreach (var material in materials.Values) UnityEngine.Object.Destroy(material);
        }
    }
}

