using UnityEngine;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    public sealed class MapAtmosphere : MonoBehaviour
    {
        [SerializeField] private Camera view;
        [SerializeField] private Transform player;
        [SerializeField] private ParticleSystem dust;
        [SerializeField] private Color horizon = new Color32(53, 184, 232, 255);
        [SerializeField] private float fogStart = 18f;
        [SerializeField] private float fogEnd = 56f;

        private void OnEnable() => Apply();

        public void Apply()
        {
            if (view)
            {
                // A per-camera sky keeps menu previews and ambient/reflection lighting independent.
                Material sky = Resources.Load<Material>("Maps/Opal Meridian");
                if (sky && sky.shader && sky.shader.isSupported)
                {
                    if (!view.TryGetComponent(out Skybox layer))
                        layer = view.gameObject.AddComponent<Skybox>();
                    layer.material = sky;
                    view.clearFlags = CameraClearFlags.Skybox;
                }
                else
                {
                    view.clearFlags = CameraClearFlags.SolidColor;
                }
                view.backgroundColor = horizon;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = horizon;
            ApplyRange();
        }

        private float lastClip;

        private void ApplyRange()
        {
            lastClip = view ? view.farClipPlane : fogEnd;
            float end = Mathf.Min(fogEnd, lastClip * .96f);
            RenderSettings.fogStartDistance = Mathf.Min(fogStart, end * .36f);
            RenderSettings.fogEndDistance = end;
        }

        private void LateUpdate()
        {
            if (view && !Mathf.Approximately(lastClip, view.farClipPlane)) ApplyRange();
            if (player && dust) dust.transform.position = player.position + Vector3.up * 3.5f;
        }
    }
}
