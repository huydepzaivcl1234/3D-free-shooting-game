using GameData.Player.Script;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(80)]
    public sealed partial class MainMenuSkinUIController : MonoBehaviour
    {
        private enum Page { MainMenu, SkinSelect, Quests, Settings, Gameplay, Shop }

        [SerializeField] private UIStyle style;
        [SerializeField] private CharacterSkinCatalog skinCatalog;
        private CharacterSkinData[] skins => skinCatalog ? skinCatalog.skins : System.Array.Empty<CharacterSkinData>();
        [SerializeField] private Material mainMaterial;
        [SerializeField] private Camera view;
        [SerializeField] private bool standalone;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private TopDownSurvivor follow;
        [SerializeField] private TerrainGenerator terrain;
        [SerializeField] private RectTransform statsShortcut;

        private Page page = Page.Gameplay;
        private CharacterSkinManager collection;
        internal CharacterSkinManager ShopCollection => collection;
        internal CharacterSkinData[] ShopSkins => skins;
        internal MenuForestStage Market => diorama.Forest;
        internal float Approach;
        private Vector3 approachStart;
        private Quaternion approachRotation;
        internal void BeginApproach()
        {
            Approach=0;
            approachStart=view.transform.position;
            approachRotation=view.transform.rotation;
        }
        internal Transform ShopAvatar => diorama ? diorama.Avatar : null;
        internal Sprite ShopCurrency(bool gems) => gems ? gemIcon : goldIcon;
        internal UIStyle ShopStyle => style;
        internal static string ShopCost(CharacterSkinData skin) => Cost(skin);
        internal static string ShopText(CharacterSkinData skin, bool description) =>
            MiningLocalization.TextKey(SkinKey(skin, description ? "DESCRIPTION" : "NAME"),
                description ? skin.description : skin.displayName);
        private CharacterSkinData selected;
        private MenuDiorama diorama;
        private Renderer[] menuRenderers;
        private AsyncOperation sceneLoad;
        private Coroutine stageBinding;
        internal bool IsPresentationReady => diorama && diorama.gameObject.activeInHierarchy;
        internal bool UsesForest => diorama && diorama.HasForest;
        internal bool StartupPrepared => standalone || startupPrepared || !followWasEnabled;
        private Renderer[] playerRenderers;
        private PlayerInput input;
        private Vector3 savedPosition, cameraVelocity;
        private Quaternion savedRotation;
        private float oldFov;
        private int oldMask;
        private bool followWasEnabled, inputWasActive;
        private bool ready, snapCamera, restoreFocus, statsWasVisible;
        [SerializeField] private CharacterTurntableRotator rotator;

        internal bool Initialize(GameMainMenu menu)
        {
            if (ready) return true;
            if (!style || skins == null || skins.Length == 0 || !mainMaterial ||
                !view || !wallet || !frame || !standalone && (!follow || !terrain))
            {
                Debug.LogWarning("Capsule Bonk menu is missing scene references. Run Survivor > Menu > Auto-Bind Scene References.", this);
                return false;
            }

            input = follow ? follow.GetComponent<PlayerInput>() : null;
            if (follow) ScoutPose.Attach(follow.transform);
            playerRenderers = follow ? follow.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            collection = new CharacterSkinManager(skins, wallet, mainMaterial);
            collection.ApplySkin(collection.Equipped, playerRenderers);
            BindLayout(menu);
            BindMenuPages(menu.SharedSettings);
            ready = true;
            return true;
        }

        private void OnEnable()
        {
            if (ready) BeginMenu();
        }

        private void Start()
        {
            if (ready && page == Page.Gameplay) BeginMenu();
        }

        private void BeginMenu()
        {
            page = Page.MainMenu;
            gameplayViewRestored = false;
            selected = collection.Equipped;
            wallet.MoneyChanged += WalletChanged;
            wallet.GemsChanged += WalletChanged;
            MiningLocalization.LanguageChanged += RefreshSkin;
            collection.OnEquippedChanged += ApplyEquipped;
            savedPosition = view.transform.position;
            savedRotation = view.transform.rotation;
            oldFov = view.fieldOfView;
            oldMask = view.cullingMask;
            followWasEnabled = follow && follow.enabled;
            inputWasActive = input && input.inputIsActive;
            if (follow) follow.enabled = false;
            if (inputWasActive) input.DeactivateInput();
            statsWasVisible = statsShortcut && statsShortcut.gameObject.activeSelf;
            if (statsWasVisible) statsShortcut.gameObject.SetActive(false);
            view.cullingMask = LayerMask.GetMask(MenuDiorama.LayerName, "UI");
            if (standalone || !MenuSceneHandoff.LoadingRun) stageBinding = StartCoroutine(BindStage());
            ShowPage(false, true);
            if (!standalone && MenuSceneHandoff.LoadingRun) frame.gameObject.SetActive(false);
            SetPlayLabel(false);
            RefreshWallet();
            restoreFocus = true;
            snapCamera = true;
            if (!standalone && !startupPrepared) startupPreparation = StartCoroutine(PrepareStartupWorld());
        }

        internal void RestorePresentation()
        {
            frame.gameObject.SetActive(true);
            if (isActiveAndEnabled && stageBinding==null && !diorama)
                stageBinding=StartCoroutine(BindStage());
        }

        private IEnumerator BindStage()
        {
            var scene = SceneManager.GetSceneByPath(MenuDiorama.ScenePath);
            if (!scene.isLoaded)
            {
                sceneLoad ??= SceneManager.LoadSceneAsync(MenuDiorama.ScenePath, LoadSceneMode.Additive);
                yield return sceneLoad;
                sceneLoad = null;
                scene = SceneManager.GetSceneByPath(MenuDiorama.ScenePath);
            }

            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent(out diorama)) break;

            if (!diorama || !diorama.IsBound || !diorama.Avatar)
            {
                Debug.LogError("MainMenu scene is missing its menu stage or CapsuleBoy rig.", this);
                yield break;
            }

            ScoutPose.Attach(diorama.Avatar);
            menuRenderers = diorama.Avatar.GetComponentsInChildren<Renderer>(true);
            collection.ApplySkin(selected, menuRenderers);
            diorama.Begin(view);
            rotator.Turntable = diorama.Turntable;
            snapCamera = true;
        }

        private void OnDisable()
        {
            if (!ready || page == Page.Gameplay) return;
            if (stageBinding != null) StopCoroutine(stageBinding);
            stageBinding = null;
            StopStartupTransition();
            returningPage = null;
            catalogEntrance.Finish();
            detailsEntrance.Finish();
            if (startupPreparation != null) StopCoroutine(startupPreparation);
            startupPreparation = null;
            CloseMenuPages();
            page = Page.Gameplay;
            wallet.MoneyChanged -= WalletChanged;
            wallet.GemsChanged -= WalletChanged;
            MiningLocalization.LanguageChanged -= RefreshSkin;
            collection.OnEquippedChanged -= ApplyEquipped;
            collection.ApplySkin(collection.Equipped, playerRenderers);
            RestoreGameplayView(true);
            diorama = null;
            menuRenderers = null;
            if (follow) follow.enabled = followWasEnabled;
            if (inputWasActive && input) input.ActivateInput();
            if (statsWasVisible && statsShortcut) statsShortcut.gameObject.SetActive(true);
            CloseConfirmation();
        }

        private void OnDestroy()
        {
            ReleaseArt();
        }

        internal bool HandleEscape()
        {
            if (roomPanel && roomPanel.activeSelf) { CloseRooms(); return true; }
            if (page == Page.Quests) { ExitMenuPage(questButton); return true; }
            if (page == Page.Settings) { menuSettings.CloseFromMenu(); return true; }
            if (page != Page.SkinSelect) return false;
            if (confirmation.gameObject.activeSelf) CloseConfirmation();
            else ExitSkins();
            return true;
        }

        private void EnterSkins()
        {
            if (!IsPresentationReady) return;
            page = Page.SkinSelect;
            Choose(collection.Equipped);
            ShowPage(true);
            Focus(backButton);
        }

        private void ExitSkins()
        {
            BeginReturn(selector);
        }

        private void FinishSkins()
        {
            page = Page.MainMenu;
            collection.ApplySkin(collection.Equipped, menuRenderers);
            rotator.ResetTurn();
            ShowPage(false);
            Focus(skinsButton);
        }

        private void LateUpdate()
        {
            if (roomPanel && roomPanel.activeSelf) RefreshRoom();
            if (!ready || page == Page.Gameplay || startupTransition != null || !frame.gameObject.activeSelf) return;
            FitAndFade();
            if (page == Page.SkinSelect && !UsesForest) rotator.Step();
            if (page == Page.Quests) TickQuestPage();
            if (restoreFocus) { restoreFocus = false; Focus(playButton); }

            if (!IsPresentationReady) return;
            bool isSkins = page == Page.SkinSelect;
            if (diorama.SetForestPage(page.ToString())) rotator.SetBaseRotation(diorama.Turntable.localRotation);
            if (isSkins && UsesForest) rotator.Step();
            var bounds = ((RectTransform)transform).rect;
            float scale = bounds.height / Mathf.Max(1f, 1080f * frame.localScale.y);
            float shift = page is Page.MainMenu or Page.Settings or Page.Shop ? 430f * frame.localScale.x / Mathf.Max(1f, bounds.width) : 0f;
            diorama.CameraPose(isSkins, view.aspect, scale, shift,
                out var goal, out var rotation, out float fov, out float distance);
            float drift = Mathf.Sin(Time.unscaledTime * .31f);
            if (!UsesForest) rotation *= Quaternion.Euler(drift * .22f, drift * .35f, 0f);
            float dt = Time.unscaledDeltaTime;
            view.fieldOfView = fov;
            if (page == Page.Shop && UsesForest)
            {
                // At full travel the 1920 x 1080 interface and shelf fronts share a focal plane.
                float distanceToShelf = Mathf.Max(1, (16f/9f)/view.aspect) * 1.08f / Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
                var scene = Market.transform;
                var destination = scene.TransformPoint(MenuForestStage.Counter + new Vector3(-.596f,.84f,-distanceToShelf));
                view.transform.SetPositionAndRotation(Vector3.Lerp(approachStart,destination,Approach),
                    Quaternion.Slerp(approachRotation,scene.rotation,Approach));
                cameraVelocity=Vector3.zero;
            }
            else view.transform.SetPositionAndRotation(
                snapCamera ? goal : Vector3.SmoothDamp(view.transform.position, goal, ref cameraVelocity, .12f, Mathf.Infinity, dt),
                snapCamera ? rotation : Quaternion.Slerp(view.transform.rotation, rotation, 1f - Mathf.Exp(-16f * dt)));
            snapCamera = false;
            diorama.Tick(distance);
        }

        private void ApplyEquipped(CharacterSkinData skin)
        {
            collection.ApplySkin(skin, playerRenderers);
            collection.ApplySkin(skin, menuRenderers);
            if (page == Page.SkinSelect && diorama) diorama.Punch();
            RefreshSkin();
        }

        private void WalletChanged(float _) { RefreshWallet(); RefreshSkin(); }

        private static void Focus(Button button)
        {
            if (button && button.isActiveAndEnabled && EventSystem.current)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }
    }
}
