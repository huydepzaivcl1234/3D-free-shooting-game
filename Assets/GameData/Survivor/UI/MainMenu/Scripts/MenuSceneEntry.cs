using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    /// <summary>Boots the authored menu without creating any gameplay scene objects.</summary>
    public sealed class MenuSceneEntry : MonoBehaviour
    {
        [SerializeField] private GameObject profilePrefab;
        private void Start()
        {
            if (!profilePrefab || gameObject.scene != SceneManager.GetActiveScene() ||
                SceneManager.GetSceneByPath(MenuSceneHandoff.GameplayScenePath).isLoaded) return;
            if (CoopRoom.Current && !CoopRoom.Current.Away) CoopRoom.Current.Close();
            GameSave.EndRoom();
            if (Lean.Localization.LeanLocalization.Instances.Count == 0)
            {
                var languages = Resources.Load<GameObject>("KiteCourier/MenuLanguages");
                if (languages)
                {
                    var source = Instantiate(languages, transform);
                    source.GetComponent<Lean.Localization.LeanLocalization>().CurrentLanguage = MiningLocalization.CurrentLanguageName;
                    source.SetActive(true);
                    MiningLocalization.InitializeRuntime();
                }
            }
            Instantiate(profilePrefab);
        }
    }

    // Owns one fade across the async cold launch or a warm camera handoff.
    // The persistent fade spans scene unload and checkpoint restoration.
    internal sealed class MenuSceneHandoff : MonoBehaviour
    {
        internal const string GameplayScenePath = "Assets/Scenes/SampleScene.unity";
        private static MenuSceneHandoff active;
        private CanvasGroup cover;
        private bool changeTheme;
        internal static float MusicGain => active && active.changeTheme ? 1f - active.cover.alpha : 1f;
        internal static bool InTransition => active;
        internal static bool ChangingScene => active && active.changeTheme;
        private bool loadingRun;
        internal static bool LoadingRun => active && active.loadingRun;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => active = null;

        internal static bool Warm(Action swap, Func<bool> ready = null, Action timedOut = null)
            => StartHandoff(WhileCovered(swap, ready, timedOut));

        internal static bool Cold(GameObject services, Action<string> failed)
        {
            if (!services || !GameSave.Store.Writable || !Application.CanStreamedLevelBeLoaded(GameplayScenePath)) return false;
            return StartHandoff(LoadGameplay(services, failed), changeTheme: true);
        }

        internal static bool ReturnToMenu(Action<string> failed)
        {
            if (!Application.CanStreamedLevelBeLoaded(MenuDiorama.ScenePath)) return false;
            return StartHandoff(LoadMainMenu(failed), changeTheme: true);
        }

        private static IEnumerator LoadMainMenu(Action<string> failed)
        {
            AsyncOperation load = null;
            try
            {
                if (GameSave.InRoom && CoopRoom.Current) CoopRoom.Current.Park();
                if (GameSave.InRoom || GameSaveHost.SaveBeforeLeavingRun())
                {
                    load = SceneManager.LoadSceneAsync(MenuDiorama.ScenePath, LoadSceneMode.Single);
                }
            }
            catch (Exception ex) { Debug.LogException(ex); }

            if (load == null)
            {
                failed(GameSave.Store.LastError);
                yield break;
            }
            yield return load;
        }

        private static bool StartHandoff(IEnumerator work, bool changeTheme = false)
        {
            if (active) return false;
            var go = new GameObject("Menu scene transition", typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var image = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)image.transform;
            rect.SetParent(go.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.GetComponent<Image>().color = new Color(.012f, .023f, .018f, 1f);
            var state = go.AddComponent<MenuSceneHandoff>();
            active = state;
            state.changeTheme = changeTheme;
            state.cover = go.GetComponent<CanvasGroup>();
            state.cover.alpha = 0f;
            state.cover.interactable = false;
            state.cover.blocksRaycasts = true;
            DontDestroyOnLoad(go);
            state.StartCoroutine(state.Run(work));
            return true;
        }

        private IEnumerator Run(IEnumerator work)
        {
            yield return Fade(0, 1, .18f);
            yield return work;
            if (loadingRun && SceneManager.GetActiveScene().path == GameplayScenePath)
                yield return ScoutArrival.Play(transform);
            yield return UnloadMenuDuringGameplay();
            if (changeTheme) MiningLocalization.InitializeRuntime();
            // Present the new camera once behind the cover before revealing it.
            yield return null;
            yield return Fade(1, 0, .24f);
            Destroy(gameObject);
        }

        private static IEnumerator UnloadMenuDuringGameplay()
        {
            var scene = SceneManager.GetSceneByPath(MenuDiorama.ScenePath);
            if (!scene.isLoaded || SceneManager.GetActiveScene().path != GameplayScenePath ||
                FindAnyObjectByType<GameMainMenu>()) yield break;
            var unload = SceneManager.UnloadSceneAsync(scene);
            if (unload != null) yield return unload;
        }

        private IEnumerator Fade(float from, float to, float duration)
        {
            var audioManager = changeTheme ? FindAnyObjectByType<MiningAudioManager>() : null;
            // Start the new clip at reveal so loading never consumes its opening notes.
            if (audioManager && to == 0f) audioManager.PlayBackgroundMusic();
            float t = 0f;
            while (t < duration)
            {
                cover.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
                if (audioManager) audioManager.RefreshMusicVolume();
                yield return null;
                t += Mathf.Min(Time.unscaledDeltaTime, .05f);
            }
            cover.alpha = to;
            if (audioManager) audioManager.RefreshMusicVolume();
        }

        private static IEnumerator WhileCovered(Action action, Func<bool> ready, Action timedOut)
        {
            action?.Invoke();
            if (ready == null) yield break;
            float end = Time.realtimeSinceStartup + 45f;
            while (!ready() && Time.realtimeSinceStartup < end) yield return null;
            if (!ready()) timedOut?.Invoke();
        }

        private static IEnumerator LoadGameplay(GameObject services, Action<string> failed)
        {
            if (!services) yield break;
            // Unbind settings, inventory, quest and wallet writers before gameplay constructs its profile.
            services.SetActive(false);
            if (CoopRoom.Current && CoopRoom.Current.Away) CoopRoom.Current.Close();
            if (!GameSave.Flush() || !CoopRoom.Playing && !MonsterSpawnZone.PrepareCompletedRunForPlay(GameSave.Store))
            {
                string error = GameSave.Store.LastError;
                services.SetActive(true);
                failed(error);
                yield break;
            }

            Time.timeScale = 1f;
            bool roomLoadStarted = false;
            AsyncOperation load = null;
            try
            {
                active.loadingRun = true;
                if (CoopRoom.Playing)
                {
                    GameSave.BeginRoom();
                    // Already behind an opaque fade. Complete the co-op load in one
                    // transition so native loading jobs don't outlive their frame budget.
                    SceneManager.LoadScene(GameplayScenePath, LoadSceneMode.Single);
                    roomLoadStarted = true;
                }
                else load = SceneManager.LoadSceneAsync(GameplayScenePath, LoadSceneMode.Single);
            }
            catch (Exception ex) { Debug.LogException(ex); }
            if (load == null && !roomLoadStarted)
            {
                GameSave.EndRoom();
                services.SetActive(true);
                failed(null);
                yield break;
            }

            yield return load;
            GameMainMenu gameplayMenu = null;
            float timeout = Time.realtimeSinceStartup + 45f;
            do
            {
                if (!gameplayMenu) gameplayMenu = FindAnyObjectByType<GameMainMenu>();
                if (GameSave.WorldRestoreFailed)
                {
                    if (gameplayMenu) gameplayMenu.RestoreMenuPresentation();
                    yield break;
                }
                if (gameplayMenu && gameplayMenu.IsOpen && gameplayMenu.TryFinishColdHandoff()) yield break;
                yield return null;
            } while (Time.realtimeSinceStartup < timeout);
            // Do not force Play or reset a saved run if the new scene is not ready yet.
            if (gameplayMenu && gameplayMenu.IsOpen)
            {
                gameplayMenu.RestoreMenuPresentation();
                gameplayMenu.ShowWorldWaiting();
            }
        }

        private void OnDestroy()
        {
            if (active == this) active = null;
        }
    }
}
