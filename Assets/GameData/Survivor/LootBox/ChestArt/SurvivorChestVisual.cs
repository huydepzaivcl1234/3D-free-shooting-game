using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Events;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    [DisallowMultipleComponent]
    public sealed class SurvivorChestVisual : MonoBehaviour
    {
        internal const float OpenSeconds = .35f;
        private const float EffectSeconds = .67f;
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Beam = Shader.PropertyToID("_Beam");
        private static Material beamMaterial;
        private static Mesh beamMesh;
        private static int users;

        [SerializeField] private Animation openingVisual;
        [SerializeField] private ParticleSystem openingBurst;
        [SerializeField] private Transform chestLid;
        [SerializeField] private UnityEvent openingSfx = new();

        private Quaternion lidClosed;
        private Vector3 restScale;
        private MeshRenderer pillar;
        private MaterialPropertyBlock properties;
        private Color rarityColor;
        private float elapsed;
        private bool opened;

        private void Awake()
        {
            if (openingVisual) openingVisual.enabled = false;
            if (chestLid) lidClosed = chestLid.localRotation;
            restScale = transform.localScale;
            if (openingBurst)
            {
                var main = openingBurst.main;
                main.useUnscaledTime = true;
            }

            users++;
            if (!beamMaterial) CreateSharedBeam();
            if (beamMaterial)
            {
                properties = new MaterialPropertyBlock();
                var light = new GameObject("Chest Rarity Light");
                light.transform.SetParent(transform, false);
                light.transform.localPosition = Vector3.up * .43f;
                light.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                pillar = light.AddComponent<MeshRenderer>();
                pillar.sharedMaterial = beamMaterial;
                pillar.shadowCastingMode = ShadowCastingMode.Off;
                pillar.receiveShadows = false;
                pillar.enabled = false;
            }
            enabled = false;
        }

        internal void RestoreOpened()
        {
            opened = true;
            if (chestLid) chestLid.localRotation = lidClosed * Quaternion.Euler(-115f, 0, 0);
        }

        public void PlayOpening() => PlayOpening(new Color(1f, .72f, .32f));

        internal void PlayOpening(Color tint)
        {
            if (opened) return;
            opened = true;
            rarityColor = tint;
            elapsed = 0f;
            if (pillar) WorldActorVisibility.SetRendererVisible(pillar, true);
            if (openingBurst) openingBurst.Play(false);
            Sample();
            enabled = true;
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            Sample();
            if (elapsed >= EffectSeconds)
            {
                if (pillar) WorldActorVisibility.SetRendererVisible(pillar, false);
                enabled = false;
            }
        }

        private void Sample()
        {
            float t = Mathf.Clamp01(elapsed / OpenSeconds);
            float x = t - 1f;
            float flip = 1f + x * x * (2.70158f * x + 1.70158f);
            if (chestLid) chestLid.localRotation = lidClosed * Quaternion.Euler(-115f * flip, 0, 0);
            transform.localScale = restScale * (1f + .18f * Mathf.Sin(t * Mathf.PI));
            if (!pillar) return;
            float opacity = 1f - Mathf.Clamp01((elapsed - .30f) / (EffectSeconds - .30f));

            pillar.transform.localScale = new Vector3(1f, Mathf.Max(.02f, Mathf.SmoothStep(0, 1, t * 2f)), 1f);
            properties.SetColor(Tint, new Color(rarityColor.r, rarityColor.g, rarityColor.b, .78f * opacity));
            pillar.SetPropertyBlock(properties);
        }

        private static void CreateSharedBeam()
        {
            var shader = Resources.Load<Shader>("SurvivorChestGlow");
            if (!shader) return;
            beamMaterial = new Material(shader);
            beamMaterial.SetFloat(Beam, 1f);
            beamMesh = new Mesh { name = "Chest crossed light pillar" };
            beamMesh.vertices = new[]
            {
                new Vector3(-.22f, 0, 0), new Vector3(.22f, 0, 0), new Vector3(.32f, 7, 0), new Vector3(-.32f, 7, 0),
                new Vector3(0, 0, -.22f), new Vector3(0, 0, .22f), new Vector3(0, 7, .32f), new Vector3(0, 7, -.32f)
            };
            beamMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up,
                Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            beamMesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 };
            beamMesh.UploadMeshData(true);
        }

        private void OnDestroy()
        {
            if (--users != 0) return;
            if (beamMaterial) Destroy(beamMaterial);
            if (beamMesh) Destroy(beamMesh);
            beamMaterial = null;
            beamMesh = null;
        }
    }
}
