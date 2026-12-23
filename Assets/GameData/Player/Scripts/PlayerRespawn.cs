using MiningSimulator.Ores;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;

namespace GameData.Player.Script
{
    [DisallowMultipleComponent, RequireComponent(typeof(CharacterHealth))]
    public sealed class PlayerRespawn : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private Button respawnButton;
        [SerializeField] private Transform spawnPoint;
        private TopDownSurvivor cameraView;
        private Coroutine deathRoutine;
        private PlayerDeathScreen screen;
        private PlayerDeathPose pose;
        private UiPanelCoordinator coordinator;
        private float previousTimeScale;
        private CharacterHealth health;
        private PlayerRagdoll ragdoll;
        private PlayerController1 controller;
        private PistolShooting presentation;
        private bool dead, menuOpen, controllerWasEnabled, weaponWasEquipped;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private void Awake()
        {
            health = GetComponent<CharacterHealth>();ragdoll=GetComponent<PlayerRagdoll>();
            cameraView=GetComponent<TopDownSurvivor>();
            controller = GetComponent<PlayerController1>();
            presentation = GetComponent<PistolShooting>();
            initialPosition = transform.position; initialRotation = transform.rotation;
            if (panel) panel.SetActive(false);
        }
        private void OnEnable()
        {
            health.Died += HandleDeath;
            if (respawnButton) respawnButton.onClick.AddListener(RespawnNow);
        }
        private void OnDisable()
        {
            CancelDeathPresentation();
            if (health) health.Died -= HandleDeath;
            if (respawnButton) respawnButton.onClick.RemoveListener(RespawnNow);
        }
        internal void RestoreCheckpointDeath()
        {
            if (health.Health <= 0f) HandleDeath();
        }

        private void HandleDeath()
        {
            if (dead) return;
            if (!RunCheckpoint.IsRestoring)
                pose = new PlayerDeathPose(transform, cameraView ? cameraView.viewCamera : Camera.main);
            if (CoopRoom.Playing) menuOpen = false;
            dead = true; controllerWasEnabled = controller && controller.enabled;
            weaponWasEquipped = presentation && presentation.Equipped;
            if (controller) controller.enabled = false;
            GetComponent<PistolShooting>()?.CancelReload();
            if (presentation) { presentation.SetEquipped(false); presentation.SetCursorReleased(true); }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (panel) panel.SetActive(false);
            previousTimeScale = Time.timeScale;
            coordinator = FindAnyObjectByType<UiPanelCoordinator>();
            if (coordinator) coordinator.SetDeathPause(true);
            else if (!CoopRoom.Playing) Time.timeScale = 0f;
            screen = new PlayerDeathScreen(this);
            screen.SetVisible(!menuOpen);
            if (pose != null)
            {
                cameraView?.BeginDeathView(DeathSpiralGraphic.Duration);
                screen.StartSound();
            }
            deathRoutine = StartCoroutine(DeathPresentation());
        }

        private IEnumerator DeathPresentation()
        {
            float start = Time.unscaledTime;
            if (pose != null)
            {
                while (Time.unscaledTime - start < DeathSpiralGraphic.Duration + .28f)
                {
                    float elapsed = Time.unscaledTime - start;
                    var focus = pose.Animate(elapsed);
                    if (cameraView) cameraView.SetDeathFocus(focus);
                    screen.Draw(elapsed);
                    yield return null;
                }
                pose.Release();
                pose = null;
            }
            screen.Draw(DeathSpiralGraphic.Duration + 1);
            while (dead)
            {
                yield return null;
                if (!menuOpen) screen?.Input();
            }
        }

        private void CancelDeathPresentation()
        {
            if (deathRoutine != null) { StopCoroutine(deathRoutine); deathRoutine = null; }
            pose?.Release();
            pose = null;
            if (screen == null) return;
            screen.Close();
            screen = null;
            if (cameraView) cameraView.EndDeathView();
            if (coordinator) coordinator.SetDeathPause(false);
            else if (Time.timeScale == 0f) Time.timeScale = previousTimeScale;
        }

        internal void SetMenuOpen(bool open)
        {
            menuOpen = open;
            screen?.SetVisible(!open);
        }

        public void RespawnNow()
        {
            CancelDeathPresentation();
            bool restoreController = !dead ? controller && controller.enabled : controllerWasEnabled;
            bool restoreWeapon = dead ? weaponWasEquipped : presentation && presentation.Equipped;
            if (controller) controller.enabled = false;
            if(ragdoll)ragdoll.RestoreAnimatedPose();
            Vector3 position = spawnPoint ? spawnPoint.position : initialPosition;
            var grid=WorldNavigationGrid.Instance;var capsule=GetComponent<CapsuleCollider>();
            float size=Mathf.Abs(transform.lossyScale.y),radius=capsule?capsule.radius*size:.5f,height=capsule?capsule.height*size:1.8f;
            if(grid)for(int attempt=0;attempt<64;attempt++){
                if(!grid.TryGetRandomStandPoint(radius,height,out var candidate))break;
                bool clear=true;foreach(var enemy in CharacterHealth.ActiveMonsters)if(enemy&&enemy.IsTargetable&&(enemy.transform.position-candidate).sqrMagnitude<(radius+2)*(radius+2)){clear=false;break;}
                if(clear){position=candidate+Vector3.up*.03f;break;}
            }
            if (grid && CoopRoom.HasPartner)
            {
                Vector3 partner = CoopRoom.Partner;
                for (int i = 0; i < 8; i++)
                {
                    var around = partner + Quaternion.Euler(0,i * 45f,0) * Vector3.right * 2f;
                    if (!grid.TryGetGroundPoint(around, out var foot) || !grid.IsSpawnPlacementClear(foot,radius,height)) continue;
                    position = foot + Vector3.up * .03f;
                    break;
                }
            }
            if (grid) position = grid.ResolvePortalSpawn(position, radius, height);
            Quaternion rotation = spawnPoint ? spawnPoint.rotation : initialRotation;
            var body = GetComponent<Rigidbody>();
            transform.SetPositionAndRotation(position, rotation);
            if (body) { body.position = position; body.rotation = rotation; body.linearVelocity = body.angularVelocity = Vector3.zero; }
            controller?.ResetMotion();
            health.Respawn(); GetComponent<AnimationRunMana>()?.Refill(); GetComponent<PistolShooting>()?.ResetState();
            dead = false;
            if (panel) panel.SetActive(false);
            if (controller) controller.enabled = restoreController;
            var ui = FindAnyObjectByType<UiPanelCoordinator>();
            bool modalOpen = ui && ui.BlocksGameplay;
            if (presentation) { presentation.SetEquipped(restoreWeapon); presentation.SetCursorReleased(modalOpen); }
            Physics.SyncTransforms();
        }
    }
}


