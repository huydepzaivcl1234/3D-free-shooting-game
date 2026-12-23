using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    [DefaultExecutionOrder(10000), DisallowMultipleComponent]
    public sealed class TopDownSurvivor : MonoBehaviour
    {
        public Camera viewCamera;
        [Range(-8f,72f)] public float cameraAngle = 29f;
        [Range(4f,18f)] public float cameraDistance = 10.8f;
        [Range(50,80)] public float fieldOfView = 64f;
        public float cameraYaw;
        public float pivotHeight=1.2f;
        public float lookAhead = .85f;
        private GameData.Player.Manager.InputManager input;
        private SurvivorAutoCombat combat;
        private CharacterHealth health;
        [Range(.02f,.3f)] public float followSmoothTime = .072f;
        private Vector3 smoothedFocus, previousPlayerPosition, followVelocity;
        private Rigidbody body;
        private PlayerRagdoll ragdoll;
        private bool initialized, cursorCaptured;
        private PlayerController1 playerController;
        [Header("Death orbit")]
        [SerializeField,Min(1)] private float deathDistance=3.2f;
        [SerializeField,Range(10,70)] private float deathPitch=28f;
        [SerializeField,Range(30,80)] private float deathFov=50f;
        private bool deathView;
        private float deathDuration,deathElapsed,deathStartTime,deathYaw,deathStartFov;
        private Vector3 deathStartPosition,deathFocus,deathFocusVelocity,poseFocus;
        private Quaternion deathStartRotation;
        private Renderer[] deathObstacles=System.Array.Empty<Renderer>();
        private readonly Dictionary<Renderer,bool> hiddenForDeath=new();
        private float shakeDistance, shakeSeconds, shakeElapsed;

        internal void ShakeSideways(float distance, float seconds)
        {
            shakeDistance = distance;
            shakeSeconds = seconds;
            shakeElapsed = 0;
        }

        public void BeginDeathView(float seconds)
        {
            if(!viewCamera)return;
            shakeSeconds=0;
            deathView=true;deathDuration=Mathf.Max(.1f,seconds);deathElapsed=0;deathStartTime=Time.unscaledTime;
            deathYaw=viewCamera.transform.eulerAngles.y;deathStartPosition=viewCamera.transform.position;
            deathStartRotation=viewCamera.transform.rotation;deathStartFov=viewCamera.fieldOfView;
            deathFocus=poseFocus=DeathFocus();deathFocusVelocity=Vector3.zero;
            ReleaseCameraCursor();
            var obstacles=new List<Renderer>();
            foreach(var enemy in CharacterHealth.ActiveMonsters){if(!enemy||(enemy.transform.position-deathFocus).sqrMagnitude>900)continue;foreach(var r in enemy.GetComponentsInChildren<Renderer>())if(r is MeshRenderer||r is SkinnedMeshRenderer)obstacles.Add(r);}
            deathObstacles=obstacles.ToArray();
        }
        public void EndDeathView(){if(!deathView)return;deathView=false;if(viewCamera){viewCamera.fieldOfView=deathStartFov;viewCamera.transform.SetPositionAndRotation(deathStartPosition,deathStartRotation);}initialized=false;followVelocity=Vector3.zero;foreach(var pair in hiddenForDeath)if(pair.Key)pair.Key.forceRenderingOff=pair.Value;hiddenForDeath.Clear();deathObstacles=System.Array.Empty<Renderer>();}
        private void OnDisable()
        {
            ReleaseCameraCursor();
            EndDeathView();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) ReleaseCameraCursor();
        }
        Vector3 DeathFocus()=>ragdoll&&ragdoll.IsRagdoll?ragdoll.FollowPosition+Vector3.up*.2f:transform.position+Vector3.up*.8f;
        internal void SetDeathFocus(Vector3 focus) => poseFocus = focus;
        private void UpdateDeathView()
        {
            float dt=Mathf.Min(.1f,Time.unscaledDeltaTime);deathElapsed=Mathf.Clamp(Time.unscaledTime-deathStartTime,0,deathDuration);
            float impact = deathElapsed - .6776f;
            deathFocus=Vector3.SmoothDamp(deathFocus,poseFocus,ref deathFocusVelocity,.09f,Mathf.Infinity,dt);
            var rotation=Quaternion.Euler(deathPitch,deathYaw,0);
            var backwards=-(rotation*Vector3.forward);float distance=Mathf.Max(deathDistance,Mathf.Abs(transform.lossyScale.y)*deathDistance);
            int count=Physics.SphereCastNonAlloc(deathFocus,.15f,backwards,cameraHits,distance,deathCameraObstacles,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){var c=cameraHits[i].collider;if(c.transform.IsChildOf(transform)||c.GetComponentInParent<CharacterHealth>())continue;distance=Mathf.Min(distance,Mathf.Max(.5f,cameraHits[i].distance-.1f));}
            float zoom=Mathf.SmoothStep(0,1,Mathf.Clamp01(deathElapsed/.38f));
            viewCamera.transform.SetPositionAndRotation(Vector3.Lerp(deathStartPosition,deathFocus+backwards*distance,zoom),Quaternion.Slerp(deathStartRotation,rotation,zoom));
            if (impact >= 0 && impact < .24f)
            {
                float fade = 1f - impact / .24f;
                viewCamera.transform.position += rotation * new Vector3(.028f * Mathf.Sin(impact * 86f),
                    -.045f * Mathf.Cos(impact * 73f), 0) * (fade * fade);
            }
            viewCamera.fieldOfView=Mathf.Lerp(deathStartFov,deathFov,zoom);
            // Near-camera enemies must not fill the screen and hide the fallen player.
            var toward=deathFocus-viewCamera.transform.position;var ray=new Ray(viewCamera.transform.position,toward.normalized);
            foreach(var r in deathObstacles){if(!r||!r.enabled||hiddenForDeath.ContainsKey(r))continue;var bounds=r.bounds;bounds.Expand(.25f);if(bounds.IntersectRay(ray,out float hit)&&hit<toward.magnitude-.15f){hiddenForDeath[r]=r.forceRenderingOff;r.forceRenderingOff=true;}}
        }
        private float displayedYaw, displayedAngle, displayedDistance, collisionDistance;
        private float yawVelocity, pitchVelocity, zoomVelocity, collisionVelocity;
        private readonly RaycastHit[] cameraHits=new RaycastHit[64];
        private int cameraObstacles, solidMap, deathCameraObstacles;

        private float ClearDistance(Vector3 origin, Vector3 direction, float distance, float radius)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, cameraHits, distance,
                cameraObstacles, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = cameraHits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<CharacterHealth>())
                    continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - .04f));
            }
            return distance;
        }

        private Vector3 SweepCamera(Vector3 origin, Vector3 desired, float radius)
        {
            Vector3 delta = desired - origin;
            float distance = delta.magnitude;
            if (distance < .001f) return origin;
            Vector3 direction = delta / distance;
            return origin + direction * ClearDistance(origin, direction, distance, radius);
        }

        public Vector3 MovementDirection(Vector2 move)
        {
            return Quaternion.Euler(0,initialized?displayedYaw:cameraYaw,0)*new Vector3(move.x,0,move.y);
        }
        private void Awake()
        {
            body=GetComponent<Rigidbody>();ragdoll=GetComponent<PlayerRagdoll>();input=GetComponent<GameData.Player.Manager.InputManager>();
            playerController = GetComponent<PlayerController1>();
            combat=GetComponent<SurvivorAutoCombat>();
            health=GetComponent<CharacterHealth>();
            if(!viewCamera)viewCamera=Camera.main;
            solidMap = LayerMask.GetMask("Ground", "MapObstacle");
            cameraObstacles = solidMap | 1;
            deathCameraObstacles = ~LayerMask.GetMask("Enemy", "Ragdoll");
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        }
        private void FixedUpdate()
        {
            if(Time.timeScale<=0||(health&&health.Health<=0)||(combat&&!combat.CanAttack))return;
            Vector3 facing=input?MovementDirection(input.Move):Vector3.zero;
            if(facing.sqrMagnitude<.001f&&combat&&combat.CurrentTarget)facing=Vector3.ProjectOnPlane(combat.CurrentTarget.transform.position-transform.position,Vector3.up);
            if(facing.sqrMagnitude<.001f&&combat&&combat.NativeAimPoint is Vector3 aim)facing=Vector3.ProjectOnPlane(aim-transform.position,Vector3.up);
            if(facing.sqrMagnitude<.001f)return;
            Quaternion rotation=Quaternion.Slerp(body?body.rotation:transform.rotation,Quaternion.LookRotation(facing),1-Mathf.Exp(-14*Time.fixedDeltaTime));
            if(body)body.MoveRotation(rotation);else transform.rotation=rotation;
        }
        internal void SetStartupRevealPose(float progress)
        {
            if (!viewCamera) return;
            // Blend into the same orbit and collision solver used once gameplay takes control.
            initialized = false;
            var rotation = Quaternion.Euler(Mathf.Lerp(cameraAngle + 8f, cameraAngle, progress), cameraYaw, 0f);
            var pivot = transform.position + Vector3.up * pivotHeight;
            var focus = pivot + Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward * (lookAhead * progress);
            float distance = Mathf.Lerp(Mathf.Min(3.2f, cameraDistance), cameraDistance, progress);
            float radius = SetCameraProjection(Mathf.Lerp(48f, fieldOfView, progress));
            viewCamera.transform.SetPositionAndRotation(
                ResolveCameraPosition(pivot, focus, rotation, distance, radius, 0f), rotation);
        }

        private float SetCameraProjection(float fov)
        {
            viewCamera.orthographic = false;
            viewCamera.fieldOfView = fov;
            viewCamera.nearClipPlane = .1f;
            viewCamera.farClipPlane = 250f;
            float near = viewCamera.nearClipPlane;
            float halfHeight = near * Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
            return Mathf.Max(.22f, Mathf.Sqrt(near * near +
                halfHeight * halfHeight * (1f + viewCamera.aspect * viewCamera.aspect)) + .04f);
        }

        private Vector3 ResolveCameraPosition(Vector3 pivot, Vector3 focus, Quaternion rotation,
            float desiredDistance, float radius, float dt)
        {
            Vector3 backwards = -(rotation * Vector3.forward);
            // Look-ahead and follow lag can place the focus across a wall from the player.
            Vector3 clearFocus = SweepCamera(pivot, focus, radius);
            float distance = ClearDistance(clearFocus, backwards, desiredDistance, radius);
            // Retract immediately for safety, but ease back out after an obstruction clears.
            if (dt <= 0f || distance < collisionDistance)
            {
                collisionDistance = distance;
                collisionVelocity = 0f;
            }
            else collisionDistance = Mathf.SmoothDamp(collisionDistance, distance, ref collisionVelocity, .22f, Mathf.Infinity, dt);
            var cameraPosition = clearFocus + backwards * collisionDistance;
            // Sphere casts can miss a collider that already overlaps their origin.
            if (Physics.CheckSphere(cameraPosition, radius, solidMap, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(pivot, cameraPosition, solidMap, QueryTriggerInteraction.Ignore))
            {
                cameraPosition = SweepCamera(pivot, cameraPosition, radius);
                if (Physics.CheckSphere(cameraPosition, radius, solidMap, QueryTriggerInteraction.Ignore))
                    cameraPosition = pivot;
                collisionDistance = Mathf.Min(collisionDistance, Vector3.Distance(clearFocus, cameraPosition));
                collisionVelocity = 0f;
            }
            return cameraPosition;
        }

        private void ReleaseCameraCursor()
        {
            if (!cursorCaptured) return;
            cursorCaptured = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void UpdateCameraInput(bool active)
        {
            var mouse = Mouse.current;
            if (!active || !Application.isFocused || mouse == null || TowerPlacement.IsPlacing ||
                Keyboard.current?.leftAltKey.isPressed == true)
            {
                ReleaseCameraCursor();
                return;
            }

            if (!cursorCaptured || Cursor.lockState != CursorLockMode.Locked)
            {
                cursorCaptured = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                return; // Skip the mouse delta produced by recentering.
            }

            Vector2 delta = mouse.delta.ReadValue();
            float sensitivity = playerController ? playerController.EffectiveMouseSensitivity / 60f : .18f;
            cameraYaw = Mathf.Repeat(cameraYaw + delta.x * sensitivity, 360f);
            cameraAngle = Mathf.Clamp(cameraAngle - delta.y * sensitivity, -8f, 72f);

            float scroll = mouse.scroll.ReadValue().y;
            // Input System backends report either wheel ticks or 120-unit notches.
            float notches = Mathf.Abs(scroll) >= 20f ? scroll / 120f : scroll;
            cameraDistance = Mathf.Clamp(cameraDistance - notches * .8f, 4f, 18f);
        }

        private void LateUpdate()
        {
            if (!viewCamera) return;
            if (deathView) { UpdateDeathView(); return; }
            bool running = Time.timeScale > 0f;
            UpdateCameraInput(running && (!health || health.Health > 0f) && (!combat || combat.CanAttack));
            if (!running) return;
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            if (!initialized)
            {
                displayedYaw = cameraYaw;
                displayedAngle = cameraAngle;
                displayedDistance = collisionDistance = cameraDistance;
                yawVelocity = pitchVelocity = zoomVelocity = collisionVelocity = 0f;
            }
            displayedYaw = Mathf.SmoothDampAngle(displayedYaw, cameraYaw, ref yawVelocity, .043f, Mathf.Infinity, dt);
            displayedAngle = Mathf.SmoothDampAngle(displayedAngle, cameraAngle, ref pitchVelocity, .043f, Mathf.Infinity, dt);
            displayedDistance=Mathf.SmoothDamp(displayedDistance,cameraDistance,ref zoomVelocity,.14f,Mathf.Infinity,dt);
            Quaternion rotation=Quaternion.Euler(displayedAngle,displayedYaw,0);
            Vector3 playerPosition=ragdoll&&ragdoll.IsRagdoll?ragdoll.FollowPosition-Vector3.up*.9f:transform.position;
            float radius = SetCameraProjection(fieldOfView);
            Vector3 pivot = playerPosition + Vector3.up * pivotHeight;
            Vector3 focus = pivot + Quaternion.Euler(0, displayedYaw, 0) * Vector3.forward * lookAhead;
            // Rotation stays in the physics step, so Rigidbody interpolation remains valid.
            bool teleport=initialized&&(playerPosition-previousPlayerPosition).sqrMagnitude>64;
            previousPlayerPosition=playerPosition;
            if(!initialized||teleport){smoothedFocus=focus;followVelocity=Vector3.zero;}
            else
            {
                smoothedFocus = Vector3.SmoothDamp(smoothedFocus, focus, ref followVelocity, followSmoothTime, Mathf.Infinity, dt);
                Vector3 lag = Vector3.ClampMagnitude(smoothedFocus - focus, 1.1f);
                lag.y = Mathf.Clamp(lag.y, -.35f, .35f);
                smoothedFocus = focus + lag;
            }
            initialized=true;
            var cameraPosition = ResolveCameraPosition(pivot, smoothedFocus, rotation, displayedDistance, radius, dt);
            if (shakeElapsed < shakeSeconds)
            {
                shakeElapsed = Mathf.Min(shakeSeconds, shakeElapsed + dt);
                float progress = shakeElapsed / shakeSeconds;
                float offset = Mathf.Sin(progress * 4 * Mathf.PI) * (1 - progress) * shakeDistance;
                cameraPosition = SweepCamera(cameraPosition,
                    cameraPosition + rotation * Vector3.right * offset, radius);
            }
            viewCamera.transform.SetPositionAndRotation(cameraPosition, rotation);

        }
    }
}
