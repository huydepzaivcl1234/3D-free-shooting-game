using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace MiningSimulator.Ores
{
    // One temporary stage, sampled on the same timeline for playback and capture.
    public sealed class ScoutArrival : System.IDisposable
    {
        internal static bool Playing { get; private set; }
        const int Layer = 30;
        readonly GameObject stage = new GameObject("Scout arrival");
        GameObject actor;
        SkinnedMeshRenderer body;
        Material gate;
        readonly List<Renderer> hidden = new();
        GameObject partner;
        Camera gameplay;
        int ground;
        RenderTexture target;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable walk, idle;
        public Camera View { get; private set; }

        public static IEnumerator Play(Transform cover)
        {
            var zone = Object.FindAnyObjectByType<MonsterSpawnZone>();
            bool online = CoopRoom.Playing;
            if (!zone || Time.timeScale <= 0 || GameSave.WorldRestoreFailed ||
                (online ? CoopRoom.Current.IsReturning : zone.SpawnElapsedSeconds > .25f)) yield break;
            var player = Object.FindAnyObjectByType<GameData.Player.Script.PlayerController1>();
            if (!player || !Camera.main) yield break;
            var health = player.GetComponent<CharacterHealth>();
            float startingHp = health ? health.Health : 0;
            Vector3 start = player.transform.position;
            float speed = Time.timeScale;
            using var shot = new ScoutArrival();
            try
            {
                Playing = true;
                if (!online) Time.timeScale = 0;
                shot.Setup(Mathf.Min(Screen.height, 900));
                var panel = new GameObject("Arrival", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                panel.transform.SetParent(cover, false);
                panel.rectTransform.anchorMin = Vector2.zero;
                panel.rectTransform.anchorMax = Vector2.one;
                panel.rectTransform.sizeDelta = Vector2.zero;
                panel.texture = shot.target;
                float ratio = Screen.width / (float)Screen.height / shot.View.aspect;
                panel.uvRect = new Rect((1-ratio)*.5f,0,ratio,1);
                float t = 0;
                while (t < 9.6f)
                {
                    // The room keeps running. Return control immediately if play has started.
                    if (online && (!CoopRoom.Playing || !player || (health && health.Health < startingHp) ||
                        (player.transform.position-start).sqrMagnitude > .16f)) break;
                    if (t > .3f && (Keyboard.current?.spaceKey.wasPressedThisFrame == true ||
                        Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                        Mouse.current?.leftButton.wasPressedThisFrame == true)) break;
                    shot.Sample(t);
                    panel.color = new Color(1,1,1,Mathf.Clamp01(Mathf.Min(t,9.6f-t)*2.5f));
                    yield return null;
                    t += Mathf.Min(.1f, Time.unscaledDeltaTime);
                }
                panel.enabled = false;
                Object.Destroy(panel.gameObject);
            }
            finally { Playing = false; if (!online) Time.timeScale = speed; }
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(stage.transform,false);
            return go;
        }

        public void Setup(int height)
        {
            gameplay = Camera.main;
            var player = Object.FindAnyObjectByType<GameData.Player.Script.PlayerController1>();
            ground = LayerMask.GetMask("Ground");
            var facing = Vector3.ProjectOnPlane(gameplay.transform.forward,Vector3.up);
            if (facing.sqrMagnitude < .001f) facing = Vector3.forward;
            var rotation = Quaternion.LookRotation(facing);
            // End the walk exactly at this client's spawn, looking into the map.
            stage.transform.SetPositionAndRotation(OnGround(player.transform.position +
                rotation * new Vector3(0,0,3.1284f)),rotation);
            Hide(player.gameObject);
            gate = new Material(Resources.Load<Shader>("ScoutGate"));
            var disk = GameObject.CreatePrimitive(PrimitiveType.Quad);
            disk.layer = Layer;
            disk.transform.SetParent(stage.transform,false);
            disk.transform.localPosition = Vector3.up*1.4f;
            disk.transform.localScale = Vector3.one*6;
            disk.GetComponent<Collider>().enabled = false;
            disk.GetComponent<Renderer>().sharedMaterial = gate;
            View = Child("Lens").AddComponent<Camera>();
            View.cullingMask = gameplay.cullingMask | (1<<Layer);
            View.clearFlags = gameplay.clearFlags;
            View.backgroundColor = gameplay.backgroundColor;
            View.farClipPlane = gameplay.farClipPlane;
            View.allowHDR = gameplay.allowHDR;
            View.fieldOfView = 32;
            target = new RenderTexture(Mathf.RoundToInt(height * Mathf.Max(16f/9,Screen.width/(float)Screen.height)),height,24);
            View.targetTexture = target;
            actor = Child("Scout");
            var model = Object.Instantiate(Resources.Load<ScoutPose>("ScoutAppearance"),actor.transform,false);
            model.name = "ScoutAppearance";
            model.transform.localScale = Vector3.one;
            body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            body.updateWhenOffscreen = true;
            body.gameObject.layer = Layer;
            var original = player ? player.GetComponentInChildren<ScoutPose>(true) : null;
            if (original) model.CopyDye(original);
            var anim = actor.AddComponent<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Arrival");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph,2);
            walk = AnimationClipPlayable.Create(graph,System.Array.Find(model.motions.animationClips,c=>c.name=="Walking"));
            idle = AnimationClipPlayable.Create(graph,model.breathingIdle);
            graph.Connect(walk,0,mixer,0);
            graph.Connect(idle,0,mixer,1);
            AnimationPlayableOutput.Create(graph,"Scout",anim).SetSourcePlayable(mixer);
            graph.Play();
            Sample(0);
        }

        Vector3 OnGround(Vector3 point)
        {
            if (Physics.Raycast(point + Vector3.up*4,Vector3.down,out var hit,10,ground,QueryTriggerInteraction.Ignore))
                point.y = hit.point.y;
            return point;
        }

        // Suppress only local rendering. Both real actors keep their poses, networking and physics.
        void Hide(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                hidden.Add(renderer);
                renderer.forceRenderingOff = true;
            }
        }

        static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        public void Sample(float t)
        {
            float k = Ease(.55f,2.33f,t)*(1-Ease(7,8.43f,t));
            gate.SetFloat("_Clock",t);
            gate.SetFloat("_Open",k);
            if (CoopRoom.Playing && !partner && CoopRoom.Current.PartnerAvatar)
            {
                partner = CoopRoom.Current.PartnerAvatar;
                Hide(partner);
            }
            body.enabled = t >= 2.42f;
            float turn=Ease(5.1f,6.86f,t);
            // Two full walking cycles out of the portal, then two shorter turning steps.
            const float duration = 2.24f;
            float progress = Mathf.Clamp01((t-2.42f)/duration);
            float stride = progress * 2f;
            float clipLength = walk.GetAnimationClip().length;
            actor.transform.position = OnGround(stage.transform.TransformPoint(0,0,
                Mathf.Lerp(.59f,-3.1284f,progress)));
            actor.transform.localRotation=Quaternion.Euler(0,180+turn*180,0);
            float weight=1-Ease(4.51f,4.88f,t)+.66f*Ease(5,5.4f,t)*(1-Ease(6.45f,6.98f,t));
            walk.SetTime(Mathf.Repeat(stride+turn+.25f,1f)*clipLength);
            idle.SetTime(t);
            mixer.SetInputWeight(0,weight);
            mixer.SetInputWeight(1,1-weight);
            graph.Evaluate(0);
            View.transform.localPosition=new Vector3(1.42f*turn,1.24f,-8.25f+.6f*Ease(0,4,t)-.55f*turn);
            View.transform.localRotation=Quaternion.Euler(1,-8*turn,0);
        }

        public void Dispose()
        {
            foreach (var renderer in hidden)
                if (renderer) renderer.forceRenderingOff = false;
            if(graph.IsValid()) graph.Destroy();
            if(View) View.targetTexture=null;
            stage.SetActive(false);
            Object.Destroy(stage);
            Object.Destroy(target);
            Object.Destroy(gate);
        }
    }
}
