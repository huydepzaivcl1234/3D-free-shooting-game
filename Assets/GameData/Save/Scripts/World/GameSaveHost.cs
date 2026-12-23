using UnityEngine;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(32000)]
    public sealed class GameSaveHost : MonoBehaviour
    {
        internal static event System.Action BeforeCheckpoint;
        private float nextSave;
        private static bool checkpointRequested;
        private string reportedError;

        internal static void RequestCheckpoint()
        {
            if (!GameSave.WorldRestoreFailed) checkpointRequested = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            checkpointRequested = false;
            BeforeCheckpoint = null;
            var host = new GameObject("Game Save System").AddComponent<GameSaveHost>();
            DontDestroyOnLoad(host.gameObject);
        }

        private void Update()
        {
            if (!CanSave()) return;
            if (checkpointRequested)
            {
                SaveCheckpoint();
                return;
            }
            if (MonsterSpawnZone.UsesCheckpointSaves || Time.unscaledTime < nextSave) return;
            nextSave = Time.unscaledTime + 1f;
            MonsterSpawnZone.CaptureWorldsIfDue();
            FlushAndReport(background: true);
        }

        private static bool CanSave() => !GameSave.WorldRestoreFailed &&
            !RunCheckpoint.IsRestoring && !MonsterSpawnZone.HasWorldRestoreInProgress;

        internal static bool SaveBeforeLeavingRun()
        {
            if (!CanSave() || GameSave.SuppressWrites || !GameSave.Store.Writable) return false;
            if (!MonsterSpawnZone.CaptureWorldsIfDue(checkpoint: true)) return false;
            BeforeCheckpoint?.Invoke();
            if (!GameSave.Flush()) return false;
            checkpointRequested = false;
            return true;
        }

        private void SaveCheckpoint(bool stopping = false)
        {
            if (!CanSave()) return;
            checkpointRequested = false;
            MonsterSpawnZone.CaptureWorldsIfDue(stopping: stopping, checkpoint: true);
            BeforeCheckpoint?.Invoke();
            FlushAndReport();
        }

        private void FlushAndReport(bool background = false)
        {
            if (background) GameSave.FlushInBackground();
            else GameSave.Flush();
            string error = GameSave.Store.LastError;
            if (error != null && error != reportedError) Debug.LogError("Game save: " + error);
            reportedError = error;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveCheckpoint();
        }

        private void OnApplicationFocus(bool focused)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!focused) SaveCheckpoint();
#else
            if (!focused && CanSave() && !MonsterSpawnZone.UsesCheckpointSaves) GameSave.FlushInBackground();
#endif
        }

        private void OnApplicationQuit() => SaveCheckpoint(stopping: true);

        private void OnDestroy()
        {
            if (CanSave() && !MonsterSpawnZone.UsesCheckpointSaves) FlushAndReport();
        }
    }
}
