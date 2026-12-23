using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MiningSimulator.Ores
{
    /// <summary>Presentation for the baked Mosswood Outpost menu art, independent of gameplay time.</summary>
    public sealed partial class MenuForestStage : MonoBehaviour
    {
        public enum Shot { Home, Skins, Quest, Other }
        public static readonly Color Horizon = new Color32(72, 111, 151, 255);
        public static readonly Color Sky = new Color32(142, 171, 217, 255);
        public static readonly Color Equator = new Color32(94, 133, 164, 255);
        public static readonly Color Earth = new Color32(61, 68, 93, 255);
        public const float FogDensity = .029f;

        [SerializeField] private Light key, amber;
        [SerializeField] private Transform sign, embers;
        [SerializeField] private HordeSpeciesData[] passers;
        private readonly Passer[] actors = new Passer[2];
        private Unity.Mathematics.Random random;
        [SerializeField] private Shader passerShader;
        private static readonly int MenuFrame = Shader.PropertyToID("_MenuFrame");
        private static readonly int JawAngle = Shader.PropertyToID("_JawAngle");
        private readonly System.Collections.Generic.Dictionary<HordeSpeciesData, Material[]> passerMaterials = new();
        private bool passEnabled;
        private float nextPass;

        private struct Passer
        {
            public MeshFilter mesh;
            public MeshRenderer renderer;
            public MaterialPropertyBlock pose;
            public float start, duration, lane, floorOffset, moveDuration;
            public int moveFrames, previousFrame;
            public bool goingRight, flies, skull;
        }
        private Vector3 signPosition, amberPosition, emberPosition;
        private bool initialized, closeUp;

        public Light KeyLight => key;

        internal Transform roadKite, phone;
        private System.IDisposable roadsideRoof;
        internal bool Shopping;
        internal static readonly Vector3 Counter = new(0,.08f,1.35f);
        internal static Vector3 Hover(float t) => new(.56f,.59f+.028f*Mathf.Sin(t*1.65f),2.35f);

        private void PlaceKite()
        {
            Transform Place(string resource, Vector3 at, float scale, float turn)
            {
                var prop=Instantiate(Resources.Load<GameObject>(resource),transform,false).transform;
                prop.localPosition=at;
                prop.localScale=Vector3.one*scale;
                prop.localRotation=Quaternion.Euler(0,turn,0);
                foreach(var part in prop.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=gameObject.layer;
                return prop;
            }
            phone=Place("KitePhone/Kite 05",new Vector3(-.64f,0,2.64f),.74f,167);
            roadsideRoof=GemShopPanel.FitRoadsideRoof(phone);
            roadKite=Place("KiteCourier/Kite",Hover(0),.46f,0);
        }

        private void Awake() => Initialize();

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            random = new Unity.Mathematics.Random((uint)System.Environment.TickCount | 1u);
            signPosition = sign ? sign.localPosition : Vector3.zero;
            amberPosition = amber ? amber.transform.localPosition : Vector3.zero;
            emberPosition = embers ? embers.localPosition : Vector3.zero;
            if (Application.isPlaying)
            {
                if (key)
                {
                    key.color = new Color32(163, 198, 255, 255);
                    key.intensity = .72f;
                }
                DressClearing();
                PlaceKite();
            }
            SetPage(Shot.Home);
        }

        public static void ConfigureCamera(Camera camera)
        {
            camera.fieldOfView = 39f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 112f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Horizon;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }

        public void GetCameraPose(out Vector3 position, out Quaternion rotation)
        {
            if (closeUp)
            {
                position = transform.TransformPoint(new Vector3(2.65f, 2.16f, -7.82f));
                rotation = transform.rotation * Quaternion.Euler(3.75f, 0, 0);
                return;
            }
            position = transform.TransformPoint(new Vector3(.15f, 3.23f, -9.65f));
            rotation = transform.rotation * Quaternion.LookRotation(new Vector3(-.011f, -.154f, 1f));
        }

        // The caller keeps and restores the global RenderSettings and existing sun.
        public void ApplyAtmosphere()
        {
            RenderSettings.sun = key;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Sky;
            RenderSettings.ambientEquatorColor = Equator;
            RenderSettings.ambientGroundColor = Earth;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.fogColor = Horizon;
        }

        public void SetPage(string page) => SetPage(ParsePage(page));
        public void SetPage(Shot page)
        {
            Initialize();
            closeUp = page == Shot.Skins;
            var offset = new Vector3(-5.16f, 0, -3.77f);
            if (roadKite) roadKite.gameObject.SetActive(page == Shot.Home);
            if (phone) phone.gameObject.SetActive(page == Shot.Home);
            if (sign) sign.localPosition = signPosition + offset;
            if (amber) amber.transform.localPosition = amberPosition + offset;
            if (embers) embers.localPosition = emberPosition + offset;
            passEnabled = page == Shot.Home && !Shopping;
            nextPass = Time.unscaledTime + random.NextFloat(4f, 8f);
            HidePassers();
        }

        public bool PlaceAvatar(Transform actor, string page) => PlaceAvatar(actor, ParsePage(page));
        public bool PlaceAvatar(Transform actor, Shot page)
        {
            if (!actor) return false;
            var height = page == Shot.Quest ? 2.55f : 3.64f;
            var spot = page == Shot.Quest ? new Vector3(-.1f, 0, 1.4f) : new Vector3(2.65f, 0, -.72f);
            GetCameraPose(out var camera, out _);
            var facing = camera - transform.TransformPoint(spot);
            facing.y = 0f;
            // The idle pose turns the face slightly to the left of the rig's forward axis.
            actor.rotation = Quaternion.LookRotation(facing) * Quaternion.Euler(0, closeUp ? -9f : 0, 0);
            var renderers = actor.GetComponentsInChildren<Renderer>();
            if (!TryGetBodyBounds(renderers, out var bounds)) return false;
            actor.localScale *= height / bounds.size.y;
            if (!TryGetBodyBounds(renderers, out bounds)) return false;
            var soles = new Vector3(bounds.center.x, bounds.min.y + .006f, bounds.center.z);
            actor.position += transform.TransformPoint(spot) - soles;
            if (glowPaint) glowPaint.SetVector("_Feet",new Vector4(Shopping ? 100 : spot.x,spot.z,height/3.64f,actor.localEulerAngles.y*Mathf.Deg2Rad));
            return true;
        }

        private static bool TryGetBodyBounds(Renderer[] renderers, out Bounds bounds)
        {
            bounds = default;
            var found = false;
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled || (renderer is not MeshRenderer && renderer is not SkinnedMeshRenderer))
                    continue;
                // Animated bounds include space for running and jumping. Frame the standing pose.
                if (renderer.transform.parent && renderer.transform.parent.TryGetComponent<ScoutPose>(out var scout))
                {
                    var t = scout.transform;
                    bounds = new Bounds(t.TransformPoint(Vector3.up * .8975f), Vector3.one * (1.795f * t.lossyScale.y));
                    return true;
                }
                if (renderer.bounds.size.y < .005f) continue;
                if (found) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; found = true; }
            }
            return found && bounds.size.y >= .005f;
        }

        private static Shot ParsePage(string page) => page switch
        {
            "SkinSelect" or "Skins" => Shot.Skins,
            "Quests" or "Quest" => Shot.Quest,
            "MainMenu" or "Home" or "Shop" => Shot.Home,
            _ => Shot.Other
        };

        private void Update()
        {
            var now = Time.unscaledTime;
            if (roadKite && !Shopping) roadKite.localPosition = Hover(now);
            if (glowPaint) glowPaint.SetFloat(Clock, now);
            if (amber) amber.intensity = 1.85f + .11f * Mathf.Sin(now * 4.1f) + .06f * Mathf.Sin(now * 9.4f);
            if (!passEnabled || passers == null || passers.Length == 0) return;
            if (now >= nextPass)
            {
                int count = random.NextInt(1, 3);
                bool goingRight = random.NextBool();
                int first = random.NextInt(passers.Length);
                StartPass(ref actors[0], passers[first], now, 5.7f, goingRight);
                if (count == 2)
                {
                    int second = (first + random.NextInt(1, Mathf.Max(2, passers.Length))) % passers.Length;
                    StartPass(ref actors[1], passers[second], now + .72f, 6.8f, goingRight);
                }
                nextPass = now + random.NextFloat(14f, 24f);
            }

            for (int i = 0; i < actors.Length; i++) Walk(ref actors[i], now);
        }

        private void StartPass(ref Passer actor, HordeSpeciesData species, float start, float lane, bool goingRight)
        {
            if (!species || !species.vat || !species.vat.mesh) return;
            if (!actor.mesh)
            {
                var body = new GameObject("Menu passer", typeof(MeshFilter), typeof(MeshRenderer));
                body.layer = gameObject.layer;
                body.transform.SetParent(transform, false);
                actor.mesh = body.GetComponent<MeshFilter>();
                actor.renderer = body.GetComponent<MeshRenderer>();
                actor.renderer.shadowCastingMode = ShadowCastingMode.Off;
                actor.pose = new MaterialPropertyBlock();
            }

            var vat = species.vat;
            actor.mesh.gameObject.name = "Menu passer - " + species.prefabName;
            actor.mesh.sharedMesh = vat.mesh;
            actor.renderer.sharedMaterials = GetPasserMaterials(species);
            actor.moveFrames = vat.positions && vat.normals ? vat.moveFrames : 0;
            actor.moveDuration = Mathf.Max(.05f, vat.moveDuration);
            actor.previousFrame = -1;
            actor.skull = species.skullBoss;
            var bounds = vat.mesh.bounds;
            float scale = Mathf.Min(1.05f, 2.55f / Mathf.Max(.1f, bounds.size.y));
            actor.floorOffset = -bounds.min.y * scale;
            actor.start = start;
            actor.duration = random.NextFloat(4.6f, 5.8f);
            actor.lane = lane;
            actor.goingRight = goingRight;
            actor.flies = species.flies || species.skullBoss || species.prefabName == "BatMonster";
            actor.mesh.transform.localScale = Vector3.one * scale;
            actor.mesh.gameObject.SetActive(false);
        }

        private static void Walk(ref Passer actor, float now)
        {
            if (!actor.mesh) return;
            float t = now - actor.start;
            var body = actor.mesh.gameObject;
            if (t < 0f || t >= actor.duration)
            {
                if (body.activeSelf) body.SetActive(false);
                return;
            }
            float u = t / actor.duration;
            if (!actor.goingRight) u = 1f - u;
            float wave = Mathf.Sin(t * (actor.flies ? 5.3f : 9f));
            float lift = actor.flies ? .65f + .16f * wave : 0f;
            body.transform.localPosition = new Vector3(Mathf.Lerp(-12.55f, 12.55f, u),
                actor.floorOffset + lift, actor.lane);
            body.transform.localRotation = Quaternion.Euler(0f, actor.goingRight ? 90f : -90f, actor.flies ? wave * 5f : 0f);
            ApplyPose(ref actor, t);
            if (!body.activeSelf) body.SetActive(true);
        }

        private static void ApplyPose(ref Passer actor, float time)
        {
            int frame = actor.moveFrames > 0
                ? Mathf.FloorToInt(time / actor.moveDuration * actor.moveFrames) % actor.moveFrames
                : Mathf.FloorToInt(time * 12f);
            if (frame == actor.previousFrame) return;
            actor.previousFrame = frame;
            actor.pose.SetFloat(MenuFrame, actor.moveFrames > 0 ? frame : 0);
            actor.pose.SetFloat(JawAngle, actor.skull ? Mathf.Abs(Mathf.Sin(frame * (8f / 12f))) * .42f : 0f);
            actor.renderer.SetPropertyBlock(actor.pose);
        }

        private Material[] GetPasserMaterials(HordeSpeciesData species)
        {
            if (passerMaterials.TryGetValue(species, out var materials)) return materials;
            var vat = species.vat;
            var sources = vat.sourceMaterials;
            materials = new Material[vat.mesh.subMeshCount];
            var shader = passerShader ? passerShader : Shader.Find("Survivor/Menu/Monster Preview");
            for (int i = 0; i < materials.Length; i++)
            {
                var source = sources != null && i < sources.Length ? sources[i] : null;
                var material = new Material(shader);
                HordeIndirectBatch.Configure(material, source, vat.albedo, Color.white, 0f, vat);
                if (species.skullBoss) material.SetVector("_JawPivot", species.skullBoss.jawPivot);
                materials[i] = material;
            }
            passerMaterials.Add(species, materials);
            return materials;
        }

        private void HidePassers()
        {
            for (int i = 0; i < actors.Length; i++)
            {
                ref var actor = ref actors[i];
                actor.start = float.NegativeInfinity;
                if (actor.mesh) actor.mesh.gameObject.SetActive(false);
            }
        }

        private void OnDisable() => HidePassers();

        private void OnDestroy()
        {
            roadsideRoof?.Dispose();
            ReleaseClearing();
            foreach (var materials in passerMaterials.Values)
                foreach (var material in materials) Destroy(material);
        }
    }
}
