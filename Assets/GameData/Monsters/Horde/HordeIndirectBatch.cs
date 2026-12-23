using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    internal struct HordeGpuInstance
    {
        public float4x4 matrix;
        public float4 pose;
    }

    internal sealed class HordeIndirectBatch : IDisposable
    {
        private static readonly int Instances = Shader.PropertyToID("_HordeInstances");
        private readonly Material[] materials;
        private readonly Mesh mesh;
        private readonly GraphicsBuffer instances, args;
        private GraphicsBuffer visible;
        private bool boundToVisible;
        private readonly MaterialPropertyBlock properties = new();
        private readonly GraphicsBuffer.IndirectDrawIndexedArgs[] command;
        private readonly bool ownMesh;
        private readonly int capacity;

        internal static bool SupportsIndirectRendering =>
            SystemInfo.supportsInstancing && SystemInfo.supportsComputeShaders && SystemInfo.supportsIndirectArgumentsBuffer;

        internal static bool SupportsDefaultShader()
        {
            var shader = Shader.Find("Survivor/Horde/Indirect");
            return SupportsIndirectRendering && shader && shader.isSupported;
        }

        public HordeIndirectBatch(Mesh mesh, int capacity, Texture albedo, Color tint,
            HordeVatData vat = null, bool ownMesh = false, float cutoff = 0f, Shader shaderOverride = null,
            MonsterSpawnSettings.GhostSettings ghostSettings = null, SkullBossData skull = null)
        {
            this.mesh = mesh;
            this.ownMesh = ownMesh;
            this.capacity = capacity;
            var shader = shaderOverride ? shaderOverride : vat && vat.shader ? vat.shader : Shader.Find("Survivor/Horde/Indirect");
            if (!shader || !shader.isSupported || !SupportsIndirectRendering)
            {
                if (ownMesh && mesh) UnityEngine.Object.Destroy(mesh);
                throw new NotSupportedException("Horde indirect rendering is unavailable.");
            }
            var originals = vat ? vat.sourceMaterials : null;
            int count = originals is { Length: > 0 } ? originals.Length : 1;
            try
            {
                materials = new Material[count];
                command = new GraphicsBuffer.IndirectDrawIndexedArgs[count];
                for (int sub = 0; sub < count; sub++)
                {
                    var source = originals != null && sub < originals.Length ? originals[sub] : null;
                    var material = materials[sub] = new Material(shader) { enableInstancing = true };
                    Configure(material, source, albedo, tint, cutoff, vat);
                    if (skull) material.SetVector("_JawPivot", skull.jawPivot);
                    if (ghostSettings != null)
                    {
                        material.SetColor("_GhostWhite", ghostSettings.whiteColor);
                        material.SetColor("_GhostBlack", ghostSettings.blackColor);
                        material.SetColor("_GhostPurple", ghostSettings.purpleColor);
                        material.SetColor("_GhostRed", ghostSettings.redColor);
                        material.SetColor("_GhostGold", ghostSettings.goldColor);
                    }
                    // Keep the horde out of the opaque depth used as Hi-Z history.
                    if (vat && material.renderQueue <= (int)RenderQueue.GeometryLast)
                        material.renderQueue = (int)RenderQueue.GeometryLast + 1;
                    command[sub].indexCountPerInstance = mesh.GetIndexCount(sub);
                    command[sub].startIndex = mesh.GetIndexStart(sub);
                    command[sub].baseVertexIndex = mesh.GetBaseVertex(sub);
                }
                instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, 80);
                args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, count, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                args.SetData(command);
                properties.SetBuffer(Instances, instances);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static void Configure(Material material, Material source, Texture albedo, Color tint, float cutoff, HordeVatData vat)
        {
            if (source)
            {
                albedo = source.mainTexture;
                tint = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.color;
                cutoff = source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > .5f ? source.GetFloat("_Cutoff") : 0f;
                material.SetTextureScale("_BaseMap", source.mainTextureScale);
                material.SetTextureOffset("_BaseMap", source.mainTextureOffset);
                if (source.HasProperty("_Cull")) material.SetFloat("_Cull", source.GetFloat("_Cull"));
                if (source.renderQueue >= (int)RenderQueue.Transparent)
                {
                    material.renderQueue = source.renderQueue;
                    material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    material.SetFloat("_ZWrite", 0f);
                }
                if (source.IsKeywordEnabled("_EMISSION") && source.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
                if (source.shader.name.EndsWith("/Unlit", StringComparison.Ordinal))
                    material.SetFloat("_Unlit", 1f);
            }
            material.SetColor("_Tint", tint);
            material.SetFloat("_Cutoff", cutoff);
            if (cutoff > 0f && material.shader.name == "Survivor/Horde/Indirect")
                material.EnableKeyword("HORDE_ALPHA_TEST");
            if (albedo) material.SetTexture("_BaseMap", albedo);
            if (vat && vat.positions && vat.normals)
            {
                material.SetFloat("_UseVat", 1f);
                material.SetFloat("_VatWidth", vat.packedVertexWidth);
                material.SetFloat("_VatRows", vat.rowsPerFrame);
                material.SetTexture("_VatPositionTex", vat.positions);
                material.SetTexture("_VatNormalTex", vat.normals);
            }
        }

        public void Draw(NativeArray<HordeGpuInstance> source, int count, Camera camera, Bounds bounds, int offset = 0)
        {
            if (count == 0 || !camera) return;
            instances.SetData(source, offset, 0, count);
            if (boundToVisible)
            {
                properties.SetBuffer(Instances, instances);
                boundToVisible = false;
            }
            if (command[0].instanceCount != (uint)count)
            {
                for (int sub = 0; sub < command.Length; sub++) command[sub].instanceCount = (uint)count;
                args.SetData(command);
            }
            Submit(camera, bounds);
        }

        internal void DrawCulled(NativeArray<HordeGpuInstance> source, int offset, int count, Camera camera,
            Bounds bounds, HordeHiZRenderFeature hiZ, Vector3 center, float radius)
        {
            visible ??= new GraphicsBuffer(GraphicsBuffer.Target.Append, capacity, 80);
            instances.SetData(source, offset, 0, count);
            visible.SetCounterValue(0);
            hiZ.Cull(instances, visible, count, center, radius);
            for (int sub = 0; sub < command.Length; sub++)
                GraphicsBuffer.CopyCount(visible, args, sub * GraphicsBuffer.IndirectDrawIndexedArgs.size + sizeof(uint));
            // Force the CPU path to reinitialize the args after a switch back.
            command[0].instanceCount = 0;
            if (!boundToVisible)
            {
                properties.SetBuffer(Instances, visible);
                boundToVisible = true;
            }
            Submit(camera, bounds);
        }

        private void Submit(Camera camera, Bounds bounds)
        {
            for (int sub = 0; sub < materials.Length; sub++)
            {
                if (command[sub].indexCountPerInstance == 0) continue;
                var parameters = new RenderParams(materials[sub])
                {
                    camera = camera, worldBounds = bounds, matProps = properties,
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
                };
                Graphics.RenderMeshIndirect(parameters, mesh, args, 1, sub);
            }
        }

        public void Dispose()
        {
            visible?.Dispose();
            args?.Dispose();
            instances?.Dispose();
            if (materials != null)
                foreach (var material in materials)
                    DestroyOwnedObject(material);
            if (ownMesh) DestroyOwnedObject(mesh);
        }

        private static void DestroyOwnedObject(UnityEngine.Object value)
        {
            if (!value) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
