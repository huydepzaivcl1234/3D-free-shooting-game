using System.Collections.Generic;
using UnityEngine;

namespace GameData.Player.Script
{
    // A snapshot keeps the hit pose without moving colliders, save transforms or the live rig.
    internal sealed class PlayerDeathPose
    {
        private readonly GameObject pivot = new("Frozen hit pose");
        private readonly List<Renderer> hidden = new();
        private readonly List<Mesh> baked = new();
        private readonly Vector3 axis, feet;
        private readonly float thickness, height;

        internal PlayerDeathPose(Transform owner, Camera camera)
        {
            var forward = camera ? camera.transform.forward : owner.forward;
            axis = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (axis.sqrMagnitude < .01f) axis = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, axis);
            var capsule = owner.GetComponent<CapsuleCollider>();
            feet = owner.position;
            if (capsule && capsule.enabled) feet.y = capsule.bounds.min.y;
            pivot.transform.position = feet;
            height = capsule && capsule.enabled ? capsule.bounds.size.y : 1.8f;
            thickness = height * .16f;
            var vertices = new List<Vector3>();
            float extent = 0;
            foreach (var source in owner.GetComponentsInChildren<Renderer>())
            {
                if (!source.enabled || source.forceRenderingOff || source.GetComponentInParent<Canvas>()) continue;
                Mesh mesh;
                if (source is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    mesh = new Mesh { name = "Death pose" };
                    // Include the inverse import scale before copying the renderer transform.
                    skin.BakeMesh(mesh, true);
                    baked.Add(mesh);
                    mesh.GetVertices(vertices);
                    var matrix = skin.transform.localToWorldMatrix;
                    foreach (var v in vertices)
                        extent = Mathf.Max(extent, Vector3.Dot(feet - matrix.MultiplyPoint3x4(v), right));
                }
                else if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    mesh = filter.sharedMesh;
                else continue;
                var part = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer));
                part.layer = source.gameObject.layer;
                part.transform.SetParent(pivot.transform, false);
                part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                part.transform.localScale = source.transform.lossyScale;
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                var copy = part.GetComponent<MeshRenderer>();
                copy.sharedMaterials = source.sharedMaterials;
                copy.shadowCastingMode = source.shadowCastingMode;
                copy.receiveShadows = source.receiveShadows;
                copy.renderingLayerMask = source.renderingLayerMask;
                if (source.HasPropertyBlock())
                {
                    var block = new MaterialPropertyBlock();
                    source.GetPropertyBlock(block);
                    copy.SetPropertyBlock(block);
                }
                hidden.Add(source);
                source.forceRenderingOff = true;
            }
            if (extent > 0) thickness = Mathf.Clamp(extent, height * .12f, height * .32f);
        }

        internal Vector3 Animate(float time)
        {
            float t = Mathf.Clamp01((time - .35f) / .42f);
            float fall = t < .78f ? t * t / (.78f * .78f) : 1 - .08f * Mathf.Sin((t - .78f) / .22f * Mathf.PI);
            var turn = Quaternion.AngleAxis(90 * fall, axis);
            pivot.transform.SetPositionAndRotation(feet + Vector3.up * (thickness * Mathf.Sin(fall * Mathf.PI * .5f)), turn);
            return pivot.transform.position + turn * Vector3.up * (height * .48f);
        }

        internal void Release()
        {
            foreach (var r in hidden) if (r) r.forceRenderingOff = false;
            // Scene unload can release the standalone snapshot before the player.
            if (pivot) { pivot.SetActive(false); Object.Destroy(pivot); }
            foreach (var mesh in baked) Object.Destroy(mesh);
        }
    }
}
