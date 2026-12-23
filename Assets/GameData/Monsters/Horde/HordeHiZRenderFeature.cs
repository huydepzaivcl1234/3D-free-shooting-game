using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace MiningSimulator.Ores
{
    public sealed class HordeHiZRenderFeature : ScriptableRendererFeature
    {
        [SerializeField] private ComputeShader hiZCompute;
        [SerializeField, Min(0f)] private float depthBias = 0.0005f;

        private static Camera requestedCamera;
        private static int requestedFrame = -1;
        private static bool skipBuild;
        private static Vector3 requestedPosition;
        private static Quaternion requestedRotation;
        private static Matrix4x4 requestedProjection;
        private static HordeHiZRenderFeature current;
        private HiZPass pass;

        public override void Create()
        {
            pass?.Dispose();
            pass = hiZCompute ? new HiZPass(hiZCompute) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (pass == null || !pass.supported ||
                !SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat, GraphicsFormatUsage.LoadStore) ||
                SystemInfo.copyTextureSupport == CopyTextureSupport.None ||
                requestedFrame != Time.frameCount || skipBuild || camera != requestedCamera ||
                renderingData.cameraData.renderType != CameraRenderType.Base || camera.stereoEnabled ||
                camera.allowDynamicResolution || camera.rect != new Rect(0, 0, 1, 1))
                return;

            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
            current = this;
        }

        private static bool Stable(Vector3 position, Quaternion rotation, Matrix4x4 projection,
            Vector3 previousPosition, Quaternion previousRotation, Matrix4x4 previousProjection) =>
            (position - previousPosition).sqrMagnitude <= .08f * .08f &&
            Mathf.Abs(Quaternion.Dot(rotation, previousRotation)) > .99996f &&
            projection == previousProjection;

        internal static HordeHiZRenderFeature Request(Camera camera)
        {
            int frame = Time.frameCount;
            camera.transform.GetPositionAndRotation(out var position, out var rotation);
            var projection = camera.projectionMatrix;
            if (requestedFrame != frame || requestedCamera != camera)
            {
                // Track requests even when there is no new depth. This lets the first
                // stable frame rebuild immediately after a long pan or teleport.
                skipBuild = requestedCamera == camera && requestedFrame == frame - 1 &&
                    !Stable(position, rotation, projection, requestedPosition, requestedRotation, requestedProjection);
                requestedCamera = camera;
                requestedFrame = frame;
                requestedPosition = position;
                requestedRotation = rotation;
                requestedProjection = projection;
            }

            if (skipBuild || !current || !current.isActive || current.pass == null || current.pass.camera != camera ||
                current.pass.frame != frame - 1 || !current.pass.pyramid.rt.IsCreated())
                return null;

            // The camera can still move between the request and render. Validate
            // the actual depth pose independently of the build prediction.
            var history = current.pass;
            return Stable(position, rotation, projection,
                history.cameraPosition, history.cameraRotation, history.projection) ? current : null;
        }

        internal void Cull(GraphicsBuffer source, GraphicsBuffer visible, int count, Vector3 center, float radius)
        {
            var texture = pass.pyramid.rt;
            int kernel = pass.cullKernel;
            hiZCompute.SetBuffer(kernel, "_AllInstances", source);
            hiZCompute.SetBuffer(kernel, "_VisibleInstances", visible);
            hiZCompute.SetTexture(kernel, "_HiZPyramid", texture);
            hiZCompute.SetMatrix("_PrevViewProj", pass.viewProjection);
            hiZCompute.SetVector("_BoundsCenter", center);
            hiZCompute.SetFloat("_BoundsRadius", radius);
            hiZCompute.SetFloat("_DepthBias", depthBias);
            hiZCompute.SetFloat("_UvYSign", SystemInfo.graphicsUVStartsAtTop ? -1f : 1f);
            pass.SetBaseSize(hiZCompute, texture.width, texture.height);
            hiZCompute.SetInt("_MaxMipLevel", texture.mipmapCount - 1);
            hiZCompute.SetInt("_InstanceCount", count);
            hiZCompute.SetInt("_ReversedZ", SystemInfo.usesReversedZBuffer ? 1 : 0);
            hiZCompute.Dispatch(kernel, (count + 63) / 64, 1, 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (current == this) current = null;
            pass?.Dispose();
            pass = null;
        }

        private sealed class HiZPass : ScriptableRenderPass
        {
            private static readonly int SrcDepth = Shader.PropertyToID("_SrcDepth");
            private static readonly int DstDepth = Shader.PropertyToID("_DstDepth");
            private static readonly int SrcSize = Shader.PropertyToID("_SrcSize");
            private static readonly int DstSize = Shader.PropertyToID("_DstSize");
            private static readonly int SrcMip = Shader.PropertyToID("_SrcMip");
            private static readonly int ReversedZ = Shader.PropertyToID("_ReversedZ");
            private static readonly int[] Dimensions = new int[2];

            private static readonly int BaseSize = Shader.PropertyToID("_HiZBaseSize");
            private readonly ComputeShader shader;
            private readonly int mipKernel;
            internal readonly int cullKernel;
            internal readonly bool supported;
            internal RTHandle pyramid;
            private RTHandle scratch;
            internal Camera camera;
            internal int frame = -1;
            internal Matrix4x4 viewProjection, projection;
            internal Vector3 cameraPosition;
            internal Quaternion cameraRotation;

            internal HiZPass(ComputeShader shader)
            {
                this.shader = shader;
                mipKernel = shader.FindKernel("CSBuildHiZMip");
                cullKernel = shader.FindKernel("CSCullHordeHiZ");
                supported = SystemInfo.supportsComputeShaders && mipKernel >= 0 && cullKernel >= 0 &&
                    shader.IsSupported(mipKernel) && shader.IsSupported(cullKernel);
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            }

            private sealed class PassData
            {
                internal HiZPass pass;
                internal TextureHandle depth, color, history, scratch;
                internal UniversalCameraData cameraData;
                internal int width, height;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                if (!resources.cameraDepthTexture.IsValid()) return;
                var depth = graph.GetTextureDesc(resources.cameraDepthTexture);
                if (depth.dimension != TextureDimension.Tex2D || depth.msaaSamples != MSAASamples.None ||
                    depth.width < 1 || depth.height < 1) return;

                EnsureTextures(depth.width, depth.height);
                // CopyTexture is needed to keep the source SRV and destination UAV
                // on different resources on every mip dispatch.
                using var builder = graph.AddUnsafePass<PassData>("Horde.BuildHiZ", out var data);
                data.pass = this;
                data.depth = resources.cameraDepthTexture;
                data.color = resources.activeColorTexture;
                data.history = graph.ImportTexture(pyramid);
                data.scratch = graph.ImportTexture(scratch);
                data.cameraData = cameraData;
                data.width = depth.width;
                data.height = depth.height;
                builder.UseTexture(data.depth, AccessFlags.Read);
                builder.UseTexture(data.color, AccessFlags.Read);
                builder.UseTexture(data.history, AccessFlags.ReadWrite);
                builder.UseTexture(data.scratch, AccessFlags.ReadWrite);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (PassData passData, UnsafeGraphContext ctx) =>
                    passData.pass.Build(passData, CommandBufferHelpers.GetNativeCommandBuffer(ctx.cmd)));
            }

            private void EnsureTextures(int width, int height)
            {
                // The reduction includes every depth texel even at quarter resolution.
                var size = new Vector2Int(Mathf.Max(1, width / 4), Mathf.Max(1, height / 4));
                if (pyramid != null && pyramid.rt.width == size.x && pyramid.rt.height == size.y) return;
                Dispose();
                var descriptor = new RenderTextureDescriptor(size.x, size.y, GraphicsFormat.R32_SFloat, 0)
                {
                    enableRandomWrite = true, useMipMap = true, autoGenerateMips = false,
                    mipCount = 1 + Mathf.FloorToInt(Mathf.Log(Mathf.Max(size.x, size.y), 2f))
                };
                pyramid = RTHandles.Alloc(new RenderTexture(descriptor) { name = "Horde Hi-Z history", filterMode = FilterMode.Point }, true);
                scratch = RTHandles.Alloc(new RenderTexture(descriptor) { name = "Horde Hi-Z scratch", filterMode = FilterMode.Point }, true);
                pyramid.rt.Create();
                scratch.rt.Create();
            }

            private void Build(PassData data, CommandBuffer cmd)
            {
                var output = pyramid.rt;
                int srcWidth = data.width, srcHeight = data.height;
                cmd.SetComputeIntParam(shader, ReversedZ, SystemInfo.usesReversedZBuffer ? 1 : 0);
                for (int mip = 0; mip < output.mipmapCount; mip++)
                {
                    int w = Mathf.Max(1, output.width >> mip);
                    int h = Mathf.Max(1, output.height >> mip);
                    RenderTargetIdentifier source = mip == 0 ? (RenderTargetIdentifier)data.depth : output;
                    cmd.SetComputeTextureParam(shader, mipKernel, SrcDepth, source);
                    cmd.SetComputeTextureParam(shader, mipKernel, DstDepth, mip == 0 ? output : scratch.rt, mip);
                    cmd.SetComputeIntParam(shader, SrcMip, Mathf.Max(0, mip - 1));
                    Dimensions[0] = srcWidth;
                    Dimensions[1] = srcHeight;
                    cmd.SetComputeIntParams(shader, SrcSize, Dimensions);
                    Dimensions[0] = w;
                    Dimensions[1] = h;
                    cmd.SetComputeIntParams(shader, DstSize, Dimensions);
                    cmd.DispatchCompute(shader, mipKernel, (w + 7) / 8, (h + 7) / 8, 1);
                    if (mip > 0) cmd.CopyTexture(scratch.rt, 0, mip, output, 0, mip);
                    srcWidth = w;
                    srcHeight = h;
                }

                camera = data.cameraData.camera;
                projection = camera.projectionMatrix;
                cameraPosition = camera.transform.position;
                cameraRotation = camera.transform.rotation;
                var flipped = data.cameraData.IsRenderTargetProjectionMatrixFlipped(data.color);
                viewProjection = GL.GetGPUProjectionMatrix(data.cameraData.GetProjectionMatrix(), flipped) * data.cameraData.GetViewMatrix();
                frame = Time.frameCount;
            }

            internal void SetBaseSize(ComputeShader compute, int width, int height)
            {
                Dimensions[0] = width;
                Dimensions[1] = height;
                compute.SetInts(BaseSize, Dimensions);
            }

            internal void Dispose()
            {
                pyramid?.Release();
                scratch?.Release();
                pyramid = scratch = null;
                frame = -1;
                camera = null;
            }
        }
    }
}
