using GameData.Player.Script;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    [DisallowMultipleComponent]
    internal sealed class PlayerImpactFeedback : MonoBehaviour
    {
        const float Slow = .05f, FlashDuration = .15f, EdgeDuration = .34f;
        ScoutPose scout;
        TopDownSurvivor view;
        AudioSource hurt;
        ParticleSystem sparks;
        Material sparkMaterial;
        Canvas overlay;
        Image edge;
        Texture2D mask;
        Sprite sprite;
        float flash, edgeTime, edgePeak, cooldown, stopTime, previousSpeed;
        int stopFrame;

        void Awake()
        {
            view = GetComponent<TopDownSurvivor>();
            var fx = new GameObject("Impact sparks");
            fx.SetActive(false);
            fx.transform.SetParent(transform,false);
            fx.transform.localPosition = Vector3.up * 1.05f;
            sparks = fx.AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 32;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.1f,.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(.035f,.085f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.8f,6f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1,.12f,.045f),new Color(1,.81f,.38f));
            main.gravityModifier = .65f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .32f;
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2f;
            renderer.velocityScale = .036f;
            sparkMaterial = new Material(Resources.Load<Shader>("ImpactSpark"));
            renderer.sharedMaterial = sparkMaterial;
            fx.SetActive(true);

            hurt = fx.AddComponent<AudioSource>();
            hurt.playOnAwake = false;
            hurt.spatialBlend = 0;
            hurt.clip = Resources.Load<AudioClip>("SurvivorPlayerHurt");
            if (hurt.clip) hurt.clip.LoadAudioData();
            CreateEdge();
        }

        void Start()
        {
            scout = GetComponentInChildren<ScoutPose>(true);
            var audioManager = FindAnyObjectByType<MiningAudioManager>();
            if (audioManager) audioManager.RegisterSfxSource(hurt,.62f);
            else hurt.volume = .62f;
        }

        void CreateEdge()
        {
            overlay = new GameObject("Impact edge",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 1;
            overlay.enabled = false;
            edge = new GameObject("Falloff",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            edge.transform.SetParent(overlay.transform,false);
            edge.rectTransform.anchorMin = Vector2.zero;
            edge.rectTransform.anchorMax = Vector2.one;
            edge.rectTransform.sizeDelta = Vector2.zero;
            edge.raycastTarget = false;
            const int w = 192, h = 108;
            mask = new Texture2D(w,h,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                float u = Mathf.Abs(2f*x/(w-1)-1), v = Mathf.Abs(2f*y/(h-1)-1);
                float falloff = Mathf.Clamp01(Mathf.Pow(u,9)+Mathf.Pow(v,7)+.28f*u*v);
                mask.SetPixel(x,y,new Color(1,1,1,falloff));
            }
            mask.Apply(false,true);
            sprite = Sprite.Create(mask,new Rect(0,0,w,h),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            edge.sprite = sprite;
        }

        internal void Hit(float amount, float remaining, bool periodic)
        {
            if (remaining <= 0f) { Clear(); return; }
            if (!isActiveAndEnabled || Time.timeScale <= 0 || MenuSceneHandoff.InTransition) return;
            float force = Mathf.Clamp01(amount / (amount+remaining) * 4f);
            edgePeak = Mathf.Max(edgePeak * edgeTime/EdgeDuration,periodic ? .14f : .38f + .23f*force);
            edgeTime = EdgeDuration;
            overlay.enabled = true;
            SetEdge(edgePeak);
            if (periodic || cooldown > 0) return;
            cooldown = .14f;
            flash = FlashDuration;
            if (scout) scout.Flash(1f);
            if (view) view.ShakeSideways(.045f+.05f*force,.11f);
            sparks.Emit(7 + Mathf.RoundToInt(5*force));
            if (hurt.clip && hurt.volume > 0) hurt.Play();
            if (CoopRoom.Playing || Time.timeScale <= Slow || previousSpeed > 0) return;
            previousSpeed = Time.timeScale;
            Time.timeScale = Slow;
            stopFrame = Time.frameCount;
            stopTime = .04f;
        }

        void SetEdge(float alpha) => edge.color = new Color(.94f,.035f,.075f,alpha);

        void Update()
        {
            if (previousSpeed > 0 && Time.frameCount != stopFrame)
            {
                stopTime -= Time.unscaledDeltaTime;
                if (stopTime <= 0 || CoopRoom.Playing) ReleaseStop();
            }
            float dt = Time.deltaTime;
            if (cooldown > 0) cooldown -= dt;
            if (flash > 0)
            {
                flash = Mathf.Max(0,flash-dt);
                if (scout) scout.Flash(flash/FlashDuration);
            }
            if (edgeTime > 0)
            {
                edgeTime = Mathf.Max(0,edgeTime-dt);
                float f = edgeTime/EdgeDuration;
                SetEdge(edgePeak*f*f);
                if (edgeTime == 0) overlay.enabled = false;
            }
        }

        void ReleaseStop()
        {
            // A modal may have saved the slowed rate. Wait for it to release the pause.
            if (previousSpeed <= 0 || Time.timeScale == 0) return;
            if (Time.timeScale == Slow) Time.timeScale = previousSpeed;
            previousSpeed = 0;
        }

        internal void Clear()
        {
            ReleaseStop();
            flash = edgeTime = cooldown = stopTime = 0;
            if (scout) scout.Flash(0);
            if (overlay) overlay.enabled = false;
            if (sparks) sparks.Clear();
            if (hurt) hurt.Stop();
        }

        void OnDisable() => Clear();

        void OnDestroy()
        {
            if (overlay) Destroy(overlay.gameObject);
            Destroy(sprite);
            Destroy(mask);
            Destroy(sparkMaterial);
        }
    }
}
