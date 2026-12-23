using System;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MiningSimulator.Ores
{
    // A display-only debt. HP, death and on-hit effects are applied immediately.
    internal struct PeriodicBarDamage
    {
        internal double due;
        internal float pending;

        internal float Display(float health, float maximum, double now)
        {
            if (pending > 0 && now >= due) pending = 0;
            return math.min(maximum, health + pending);
        }

        internal void Record(float amount, double now)
        {
            if (!(amount > 0)) return;
            if (pending <= 0 || now >= due)
            {
                due = now + 3d;
                pending = 0;
            }
            pending += amount;
        }
    }

    internal sealed class HordeHealthBarRenderer : IDisposable
    {
        internal const float VisibleSeconds = 3f;
        internal const float GhostDelay = .05f;
        internal const float GhostDuration = .3f;
        private static readonly ProfilerMarker Marker = new("Horde.HealthBars");
        private static readonly int Bars = Shader.PropertyToID("_HordeBars");
        private static readonly int Viewport = Shader.PropertyToID("_HordeBarViewport");
        private static readonly int Clock = Shader.PropertyToID("_HordeBarClock");
        private static readonly int Timing = Shader.PropertyToID("_HordeBarTiming");
        private readonly MaterialPropertyBlock properties = new();
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly GraphicsBuffer instances, arguments;
        private readonly GraphicsBuffer.IndirectDrawIndexedArgs[] draw = new GraphicsBuffer.IndirectDrawIndexedArgs[1];
        private NativeArray<Bar> upload;

        private struct Bar
        {
            public float4 anchorAndHealth;
            public float4 ghost;
        }

        public HordeHealthBarRenderer(int capacity)
        {
            var shader = Resources.Load<Shader>("HordeHealthBar");
            if (!shader || !shader.isSupported || !HordeIndirectBatch.SupportsIndirectRendering) return;
            try
            {
                material = new Material(shader) { enableInstancing = true };
                mesh = new Mesh { name = "Horde health bar quad" };
                mesh.vertices = new[] { new Vector3(0,0,0), new Vector3(0,1,0), new Vector3(1,1,0), new Vector3(1,0,0) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);

                upload = new NativeArray<Bar>(capacity, Allocator.Persistent);
                instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, 32);
                arguments = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                draw[0].indexCountPerInstance = mesh.GetIndexCount(0);
                properties.SetBuffer(Bars, instances);
                properties.SetVector(Timing, new Vector4(GhostDelay, 1f / GhostDuration, 0f, 0f));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static float GhostAt(float from, float health, float elapsed)
        {
            float remaining = 1f - math.saturate((elapsed - GhostDelay) / GhostDuration);
            return health + (from - health) * remaining * remaining;
        }

        internal void Draw(Camera camera, Bounds bounds, HordeDataWorld world,
            NativeList<int> damaged, NativeArray<float2> transitions, Scene scene)
        {
            if (!material || !camera) return;
            using var measure = Marker.Auto();
            int count = 0;
            float3 eye = camera.transform.position;
            Matrix4x4 viewProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (scene.IsValid())
            {
                foreach (var actor in CharacterHealth.HostileWorldBarActors) AppendActor(actor);
                foreach (var actor in CharacterHealth.ActiveSupportAllies) AppendActor(actor);
            }

            var robot = OrbitalRobotSummon.Active;
            if (scene.IsValid() && robot && robot.gameObject.scene == scene && count < upload.Length &&
                robot.TryBar(out var robotAnchor, out float robotHealth, out var robotGhost))
                Append(robotAnchor, robotHealth, robotGhost);

            double now = Time.timeAsDouble;
            float lastVisibleHit=Time.time-VisibleSeconds;
            if (damaged.IsCreated)
                for (int n = 0; n < damaged.Length && count < upload.Length; n++)
                {
                    int id = damaged[n];
                    int i = world.VisibleBarIndex(id,lastVisibleHit);
                    if (i < 0) { n--; continue; } // Check the entry swapped into this slot.
                    Append(world.HealthBarAnchor(i), world.DisplayBarRatio(id, i, now), transitions[id], world.IsElite(i));
                }
            if (count == 0) return;
            instances.SetData(upload, 0, 0, count);
            if (draw[0].instanceCount != (uint)count)
            {
                draw[0].instanceCount = (uint)count;
                arguments.SetData(draw);
            }
            properties.SetVector(Viewport, new Vector4(camera.pixelWidth, camera.pixelHeight, 0f, 0f));
            properties.SetFloat(Clock, Time.time);
            Graphics.RenderMeshIndirect(new RenderParams(material)
            {
                camera = camera, matProps = properties, worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            }, mesh, arguments);

            void AppendActor(CharacterHealth actor)
            {
                if (count < upload.Length && actor && actor.gameObject.scene == scene &&
                    actor.TryGetEnemyBar(out var anchor, out float ratio, out var transition))
                    Append(anchor, ratio, new float2(transition.x, transition.y));
            }

            void Append(float3 anchor, float ratio, float2 transition, bool elite = false)
            {
                if (math.distancesq(anchor, eye) > 36f * 36f) return;
                Vector4 clip = viewProjection * new Vector4(anchor.x, anchor.y, anchor.z, 1f);
                if (clip.w <= 0f || Mathf.Abs(clip.z) > clip.w ||
                    Mathf.Abs(clip.x) > clip.w * 1.06f || Mathf.Abs(clip.y) > clip.w * 1.06f) return;
                upload[count++] = new Bar
                {
                    anchorAndHealth = new float4(anchor, ratio),
                    ghost = new float4(transition.x, transition.y, elite ? 1f : 0f, 0f)
                };
            }
        }

        public void Dispose()
        {
            if (upload.IsCreated) upload.Dispose();
            instances?.Dispose();
            arguments?.Dispose();
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
