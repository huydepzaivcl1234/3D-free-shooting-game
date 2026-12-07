using MiningSimulator.Ores;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GameData.Player.Script
{
    public sealed partial class SurvivorAbilities
    {
        private HordeIndirectBatch auraRing;
        private Camera auraView;
        private PlayerController1 auraMotor;
        private NativeArray<HordeGpuInstance> auraInstance;

        private void InitializeAuraRing()
        {
            auraMotor = GetComponent<PlayerController1>();
            var shader = Resources.Load<Shader>("HordeRocketEffects");
            if (!shader || !shader.isSupported || !SystemInfo.supportsIndirectArgumentsBuffer) return;
            var quad = new Mesh
            {
                name = "Aura range ring",
                vertices = new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            quad.UploadMeshData(true);
            auraInstance = new NativeArray<HordeGpuInstance>(1, Allocator.Persistent);
            auraRing = new HordeIndirectBatch(quad, 1, null, Color.white, ownMesh: true, shaderOverride: shader);
        }

        private void LateUpdate()
        {
            DrawMoneyCoins();
            if (auraRing == null || !stats || stats.AuraLevel <= 0 || !health || health.Health <= 0) return;
            var point = transform.position;
            var native = NativeHordeRuntime.ActiveRun;
            if (native)
            {
                float ground = native.RocketGround(point);
                if (float.IsFinite(ground)) point.y = ground;
            }
            Quaternion rotation = auraMotor ? auraMotor.VisualSlopeRotation : Quaternion.identity;
            point += rotation * Vector3.up * .04f;
            float radius = AuraRadius;
            auraInstance[0] = new HordeGpuInstance
            {
                matrix = Matrix4x4.TRS(point, rotation, Vector3.one * radius),
                pose = new float4(.5f + .5f * Mathf.Sin(Time.time * 4f), 2, 0, 0)
            };
            if (!auraView || !auraView.isActiveAndEnabled) auraView = Camera.main;
            auraRing.Draw(auraInstance, 1, auraView, new Bounds(point, Vector3.one * (radius * 2f)));
        }

        private void DisposeAuraRing()
        {
            auraRing?.Dispose();
            if (auraInstance.IsCreated) auraInstance.Dispose();
        }
    }
}
