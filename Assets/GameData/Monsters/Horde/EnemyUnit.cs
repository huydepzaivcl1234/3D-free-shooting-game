using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class EnemyUnit : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 3f;
        [SerializeField, Min(0f)] private float climbSpeed = 4f;
        [SerializeField, Min(0f)] private float footRayOffset = .15f;
        [SerializeField, Min(0f)] private float climbCheckDistance = .6f;
        [SerializeField] private BakedAnimationData animData;

        internal int ManagerIndex { get; set; } = -1;
        internal Rigidbody Body { get; private set; }
        internal CapsuleCollider Capsule { get; private set; }
        internal Transform PositionRoot { get; private set; }
        internal float MoveSpeed => moveSpeed;
        internal float ClimbSpeed => climbSpeed;
        internal float FootHeight { get; private set; }
        internal float ProbeHeight => FootHeight + footRayOffset;
        internal float ClimbCheckDistance => climbCheckDistance;
        internal float CapsuleRadius { get; private set; }
        internal float CapsuleTop { get; private set; }
        internal Vector3 CapsuleCenter { get; private set; }
        internal float CapsuleHalfAxis { get; private set; }
        internal float HorizontalCenterOffset { get; private set; }
        internal Vector3 AimCenter(Vector3 root) => root + (HorizontalCenterOffset > 0f ? PositionRoot.rotation * CapsuleCenter : CapsuleCenter);
        internal BakedClip MoveClip { get; private set; }
        internal float MovePhase { get; private set; }
        internal Vector3 WorldScale { get; private set; }
        internal HordeEnemyBridge Bridge { get; private set; }
        internal int RenderLayer { get; private set; }
        internal BakedClip ActiveClip => EnemyManager.Instance ? EnemyManager.Instance.ClipFor(ManagerIndex) : null;
        internal bool IsPlayingAttack => EnemyManager.Instance && EnemyManager.Instance.PlayingAttack(ManagerIndex);
        private BakedClip attackClip;
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;

        private void Awake()
        {
            Bridge = GetComponent<HordeEnemyBridge>();
            Body = GetComponent<Rigidbody>();
            Capsule = GetComponent<CapsuleCollider>();
            Capsule.excludeLayers = ~0;
            PositionRoot = transform;
            WorldScale = transform.lossyScale;
            RenderLayer = gameObject.layer;
            float halfHeight = Capsule.height * Mathf.Abs(WorldScale.y) * .5f;
            FootHeight = Capsule.center.y * WorldScale.y - halfHeight;
            CapsuleTop = Capsule.center.y * WorldScale.y + halfHeight;
            CapsuleRadius = Capsule.radius * Mathf.Max(Mathf.Abs(WorldScale.x), Mathf.Abs(WorldScale.z));
            CapsuleCenter = Vector3.Scale(Capsule.center, WorldScale);
            HorizontalCenterOffset = new Vector2(CapsuleCenter.x, CapsuleCenter.z).magnitude;
            CapsuleHalfAxis = Mathf.Max(0f, halfHeight - CapsuleRadius);
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();
            Body.isKinematic = true;
            Body.useGravity = false;
            Body.interpolation = RigidbodyInterpolation.None;
            Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            MovePhase = (unchecked((uint)GetHashCode() * 2654435761u) & 65535u) / 65536f;
            MoveClip = animData ? animData.FindClip("Move") ?? animData.LegacyClip() : null;
            attackClip = animData ? animData.FindClip("Attack") : null;
            meshRenderer.enabled = false;
        }

        private void OnEnable()
        {
            if (EnemyManager.Instance) EnemyManager.Instance.Register(this);
        }

        private void OnDisable()
        {
            UseInstancedRendering();
            if (EnemyManager.Instance) EnemyManager.Instance.Unregister(this);
        }

        internal void PlayDefaultAnimation()
        {
            if (EnemyManager.Instance) EnemyManager.Instance.PlayMove(this);
        }

        public void PlayAttackAnimation() => PlayAttackAnimation(1f);

        internal void PlayAttackAnimation(float speed, BakedAnimationData legacyAttack = null)
        {
            var clip = attackClip ?? (legacyAttack ? legacyAttack.LegacyClip() : null);
            if (EnemyManager.Instance) EnemyManager.Instance.PlayAttack(this, clip, speed);
        }

        internal int ResolveFrame(float _) => EnemyManager.Instance ? EnemyManager.Instance.ResolveFrame(ManagerIndex) : -1;

        internal void DrawFallback(Mesh mesh, Material[] materials)
        {
            if (meshFilter.sharedMesh != mesh) meshFilter.sharedMesh = mesh;
            if (!drawingFallback)
            {
                meshRenderer.enabled = true;
                drawingFallback = true;
            }
            if (fallbackMaterials == materials) return;
            fallbackMaterials = materials;
            if (materials is { Length: > 0 }) meshRenderer.sharedMaterials = materials;
        }

        internal void UseInstancedRendering()
        {
            if (!drawingFallback) return;
            meshRenderer.enabled = false;
            drawingFallback = false;
        }

        private Material[] fallbackMaterials;
        private bool drawingFallback;
    }
}
