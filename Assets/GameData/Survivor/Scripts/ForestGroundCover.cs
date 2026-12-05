using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed class ForestGroundCover : MonoBehaviour
    {
        private NativeArray<HordeGpuInstance> instances;
        private HordeIndirectBatch batch;
        private Camera view;
        private Bounds bounds;
        private int count;

        internal void Initialize(GameObject prefab, IProceduralArena arena, System.Random random)
        {
            if (!prefab || !SystemInfo.supportsIndirectArgumentsBuffer) return;
            var mesh = prefab.GetComponent<MeshFilter>()?.sharedMesh;
            var material = prefab.GetComponent<MeshRenderer>()?.sharedMaterial;
            var shader = Shader.Find("Survivor/Horde/Indirect");
            if (!mesh || mesh.subMeshCount != 1 || !shader || !shader.isSupported) return;
            const int capacity = 96;
            instances = new NativeArray<HordeGpuInstance>(capacity, Allocator.Persistent);
            batch = new HordeIndirectBatch(mesh, capacity, material ? material.mainTexture : null, Color.white);
            view = Camera.main;
            Vector3 center = arena.Center;
            for (int group = 0; group < 35 && count < capacity; group++)
            {
                if (!arena.TryGetDecorationSpot(random, 1.5f, 4f,
                    p => Mathf.Max(Mathf.Abs(p.x-center.x), Mathf.Abs(p.z-center.z)) > 38f, out var corner)) break;
                for (int i = 0; i < 4 && count < capacity; i++)
                {
                    float angle = (float)random.NextDouble() * 2f * Mathf.PI;
                    Vector3 p = corner + 1.2f * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    if (!arena.TryGetFlatSupport(p, .24f, out p, out _)) continue;
                    float size = .85f + (float)random.NextDouble() * .4f;
                    instances[count++] = new HordeGpuInstance
                    {
                        matrix = float4x4.TRS(p, quaternion.RotateY(angle), (float3)prefab.transform.localScale * size)
                    };
                    bounds.Encapsulate(new Bounds(p, Vector3.one * 3f));
                }
            }
        }

        private void LateUpdate()
        {
            if (count == 0) return;
            if (!view || !view.isActiveAndEnabled) view = Camera.main;
            batch.Draw(instances, count, view, bounds);
        }

        private void OnDestroy()
        {
            batch?.Dispose();
            if (instances.IsCreated) instances.Dispose();
        }
    }
}
