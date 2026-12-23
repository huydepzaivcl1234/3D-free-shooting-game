using MiningSimulator.Ores;
using UnityEngine;

namespace GameData.Player.Script
{
    [DisallowMultipleComponent, RequireComponent(typeof(PlayerController1))]
    public sealed class PlayerFootsteps : MonoBehaviour
    {
        [SerializeField] private MiningAudioManager audioManager;
        [SerializeField] private SurfaceAudioData surfaceAudio;
        private readonly RaycastHit[] groundHits=new RaycastHit[24];
        public int LastSurfaceLayer{get;private set;}=-1;
        private AudioClip[] previousSet;
        private readonly int[] stepBag = new int[5];
        private int stepsLeft;
        private MegabonkPlayerMovement slide;
        private bool firstPlant = true;
        private Animator scoutAnimator;
        private int previousPlant = -1;
        private static readonly int Locomotion = Animator.StringToHash("Base Layer.Locomotion");

        internal void BindScout(Animator animator, Transform scout)
        {
            var hips = scout.Find("mixamorig:Hips");
            if (!hips) return;
            var left = hips.Find("mixamorig:LeftUpLeg/mixamorig:LeftLeg/mixamorig:LeftFoot");
            var rightBone = hips.Find("mixamorig:RightUpLeg/mixamorig:RightLeg/mixamorig:RightFoot");
            if (!left || !rightBone) return;
            leftFoot = left;
            rightFoot = rightBone;
            scoutAnimator = animator;
            previousPlant = -1;
        }

        private void TrackScoutStep()
        {
            if (!scoutAnimator.isActiveAndEnabled || !scoutAnimator.isInitialized || scoutAnimator.IsInTransition(0))
            {
                previousPlant = -1;
                return;
            }
            var state = scoutAnimator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != Locomotion || !body ||
                new Vector2(body.linearVelocity.x, body.linearVelocity.z).sqrMagnitude <= .04f)
            {
                previousPlant = -1;
                return;
            }

            // ScoutLocomotion aligns left/right contact at 20% and 70% of each
            // stride. Follow the blended cycle, so diagonal clips share one impact.
            int plant = Mathf.FloorToInt((state.normalizedTime + .8f) * 2f);
            if (previousPlant >= 0 && plant > previousPlant)
                PlayStep((plant & 1) != 0);
            previousPlant = plant;
        }
        [SerializeField] private AudioClip[] grassClips=System.Array.Empty<AudioClip>();
        [SerializeField] private AudioClip jumpClip,landingClip;
        [SerializeField] private Transform leftFoot,rightFoot;
        [SerializeField] private bool useAnimationEvents=true;
        [SerializeField,Min(.1f)] private float walkStepMeters=1.2f,runStepMeters=1.6f;
        [SerializeField,Min(.05f)] private float minimumInterval=.18f;
        [SerializeField] private float animatedFootContactHeight = .34f;
        [SerializeField, Min(.01f)] private float animatedFootLift = .04f;
        private bool leftLifted, rightLifted;
        [SerializeField,Range(0,1)] private float volume=.65f,jumpVolume=.5f,landingVolume=.7f;
        private PlayerController1 controller;
        private GameData.Player.Manager.InputManager input;
        private AnimationRunMana stamina;
        private CharacterHealth health;
        private Rigidbody body;
        private Vector3 previousPosition;
        private float travelled,nextStep,nextLanding;
        private int previousClip=-1;
        private bool right;
        public int StepsPlayed{get;private set;}
        public int JumpsPlayed{get;private set;}
        public int LandingsPlayed{get;private set;}
        private void Awake(){
            slide = GetComponent<MegabonkPlayerMovement>();
            controller=GetComponent<PlayerController1>();input=GetComponent<GameData.Player.Manager.InputManager>();
            stamina=GetComponent<AnimationRunMana>();health=GetComponent<CharacterHealth>();body=GetComponent<Rigidbody>();
            if(!audioManager)audioManager=FindAnyObjectByType<MiningAudioManager>();
            var animator=GetComponent<Animator>();
            if(animator&&animator.isHuman){if(!leftFoot)leftFoot=animator.GetBoneTransform(HumanBodyBones.LeftFoot);if(!rightFoot)rightFoot=animator.GetBoneTransform(HumanBodyBones.RightFoot);}
            if (!leftFoot || !rightFoot)
            {
                foreach (var bone in GetComponentsInChildren<Transform>(true))
                {
                    if (!leftFoot && bone.name == "Foot.L") leftFoot = bone;
                    if (!rightFoot && bone.name == "Foot.R") rightFoot = bone;
                }
            }
            controller.Jumped+=OnJump;controller.Landed+=OnLanding;
        }
        private void OnDestroy(){if(controller){controller.Jumped-=OnJump;controller.Landed-=OnLanding;}}
        private void OnEnable(){previousPlant=-1;previousPosition=transform.position;travelled=0;nextStep=nextLanding=0;leftLifted=rightLifted=false;firstPlant=true;}
        private bool Active=>isActiveAndEnabled&&Time.timeScale>0&&controller&&controller.enabled&&(!health||health.Health>0);
        public void OnFootstep(AnimationEvent evt){
            if(scoutAnimator||!useAnimationEvents||evt!=null&&evt.animatorClipInfo.weight<.3f)return;
            bool moving=body&&new Vector2(body.linearVelocity.x,body.linearVelocity.z).sqrMagnitude>.04f;
            if(!Active||!controller.IsGrounded||slide && slide.IsSliding||!moving||input&&input.Move.sqrMagnitude<.01f)return;
            PlayStep(evt!=null?evt.intParameter==1:right);
        }
        public SurfaceAudioData.Surface SurfaceAt(Vector3 point)
        {
            int count=Physics.RaycastNonAlloc(point+Vector3.up*.5f,Vector3.down,groundHits,2.5f,GroundSurfaceLayers.Mask,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;LastSurfaceLayer=-1;
            for(int i=0;i<count;i++){var hit=groundHits[i];if(hit.transform.IsChildOf(transform)||hit.distance>=nearest)continue;nearest=hit.distance;LastSurfaceLayer=hit.collider.gameObject.layer;}
            return surfaceAudio&&LastSurfaceLayer>=0?surfaceAudio.ForLayer(LastSurfaceLayer):null;
        }
        private int NextStepIndex(AudioClip[] clips)
        {
            if (previousSet != clips)
            {
                previousSet = clips;
                previousClip = -1;
                stepsLeft = 0;
            }

            // Five real takes, once each per shuffle, with no repeat at a bag boundary.
            if (clips.Length == stepBag.Length)
            {
                if (stepsLeft == 0)
                {
                    for (int i = 0; i < stepBag.Length; i++) stepBag[i] = i;
                    stepsLeft = stepBag.Length;
                    if (previousClip >= 0)
                    {
                        int last = stepsLeft - 1;
                        stepBag[previousClip] = last;
                        stepBag[last] = previousClip;
                    }
                }

                int choices = stepsLeft == stepBag.Length && previousClip >= 0 ? stepsLeft - 1 : stepsLeft;
                int slot = Random.Range(0, choices);
                int result = stepBag[slot];
                stepBag[slot] = stepBag[--stepsLeft];
                return result;
            }

            if (clips.Length == 1) return 0;
            int index = Random.Range(0, previousClip >= 0 ? clips.Length - 1 : clips.Length);
            return previousClip >= 0 && index >= previousClip ? index + 1 : index;
        }

        private void PlayStep(bool isRight){
            if(Time.time<nextStep||!audioManager)return;
            var foot=isRight?rightFoot:leftFoot;var point=foot?foot.position:transform.position;
            var surface=SurfaceAt(point);var clips=surface!=null&&surface.footsteps.Length>0?surface.footsteps:surfaceAudio&&surfaceAudio.fallbackSteps.Length>0?surfaceAudio.fallbackSteps:grassClips;
            if (clips.Length == 0) return;
            int index = NextStepIndex(clips);
            if(!clips[index])return;previousClip=index;
            audioManager.PlayWorldSfx(clips[index],point,volume);
            right=!isRight;nextStep=Time.time+minimumInterval;StepsPlayed++;
        }
        private void OnJump(){
            if(!Active||!audioManager)return;var surface=SurfaceAt(transform.position);var clip=surface!=null&&surface.jump?surface.jump:jumpClip;if(!clip)return;
            audioManager.PlayWorldSfx(clip,transform.position,jumpVolume);nextStep=Time.time+.15f;JumpsPlayed++;
        }
        private void OnLanding(float speed){
            // Ignore tiny airborne corrections at seams; actual jumps land well above this.
            if (!Active || !audioManager || Time.time < nextLanding || speed < 1.5f) return;
            Vector3 point=leftFoot&&rightFoot?(leftFoot.position+rightFoot.position)*.5f:transform.position;
            var surface = SurfaceAt(point);
            var clip = surface != null && surface.landing ? surface.landing :
                surfaceAudio && surfaceAudio.fallbackLanding ? surfaceAudio.fallbackLanding : landingClip;
            if (!clip) return;
            audioManager.PlayWorldSfx(clip,point,landingVolume*Mathf.Clamp(speed/5f,.4f,1f));nextLanding=Time.time+.2f;nextStep=Time.time+.16f;LandingsPlayed++;
        }
        private void LateUpdate()
        {
            Vector3 delta = transform.position - previousPosition;
            previousPosition = transform.position;
            delta.y = 0f;
            if (useAnimationEvents && !scoutAnimator) return;
            float distance = delta.magnitude;
            if (!Active || !controller.IsGrounded || slide && slide.IsSliding ||
                input && input.Move.sqrMagnitude < .01f ||
                distance > Mathf.Max(2f, Time.deltaTime * 20f))
            {
                travelled = 0f;
                leftLifted = rightLifted = false;
                firstPlant = true;
                previousPlant = -1;
                return;
            }

            if (scoutAnimator)
            {
                TrackScoutStep();
                return;
            }
            if (leftFoot && rightFoot)
            {
                // Track the final blended pose so the sound follows the foot through gait changes.
                bool leftDown = WasPlanted(leftFoot, ref leftLifted);
                bool rightDown = WasPlanted(rightFoot, ref rightLifted);
                Vector3 planarVelocity = body ? body.linearVelocity : Vector3.zero;
                planarVelocity.y = 0f;
                if (planarVelocity.sqrMagnitude > .04f && (leftDown || rightDown))
                {
                    firstPlant = false;
                    PlayStep(rightDown && (!leftDown || right));
                }
                return;
            }

            travelled += distance;
            float stride = input && input.Run && (!stamina || stamina.CanRun) ? runStepMeters : walkStepMeters;
            if (travelled < stride) return;
            travelled = Mathf.Repeat(travelled, stride);
            PlayStep(right);
        }

        private bool WasPlanted(Transform foot, ref bool lifted)
        {
            float height = transform.InverseTransformPoint(foot.position).y;
            // The first swing out of idle is shallow in the blended pose. Arm it on a
            // smaller lift, then require the usual hysteresis for the rest of the gait.
            float lift = firstPlant ? Mathf.Min(.005f, animatedFootLift) : animatedFootLift;
            if (height >= animatedFootContactHeight + lift) lifted = true;
            if (!lifted || height > animatedFootContactHeight) return false;
            lifted = false;
            return true;
        }
    }
}
