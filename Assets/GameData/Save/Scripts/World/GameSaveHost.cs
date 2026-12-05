using UnityEngine;

namespace MiningSimulator.Ores
{
    [DefaultExecutionOrder(32000)]
    public sealed class GameSaveHost : MonoBehaviour
    {
        private float nextSave;
        private static bool checkpointRequested;

        internal static void RequestCheckpoint()
        {
            if (MonsterSpawnZone.UsesCheckpointSaves && !RunCheckpoint.IsRestoring) checkpointRequested = true;
        }
        private string reportedError;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            checkpointRequested = false;
            var host = new GameObject("Game Save System").AddComponent<GameSaveHost>();
            DontDestroyOnLoad(host.gameObject);
        }
        private void Update()
        {
            if (checkpointRequested)
            {
                checkpointRequested = false;
                MonsterSpawnZone.CaptureWorldsIfDue(checkpoint: true);
                FlushAndReport();
                return;
            }
            if (MonsterSpawnZone.UsesCheckpointSaves || Time.unscaledTime < nextSave) return;
            nextSave = Time.unscaledTime + 1f;
            FlushAndReport(background: true);
        }
        private void FlushAndReport(bool background = false)
        {
            MonsterSpawnZone.CaptureWorldsIfDue();
            if (background) GameSave.FlushInBackground();
            else GameSave.Flush();
            string error = GameSave.Store.LastError;
            if (error != null && error != reportedError) Debug.LogError("Game save: " + error);
            reportedError = error;
        }
        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            if (MonsterSpawnZone.UsesCheckpointSaves)
            {
                MonsterSpawnZone.CaptureWorldsIfDue(checkpoint: true);
                FlushAndReport();
                return;
            }
            MonsterSpawnZone.CaptureWorldsIfDue(force: true);
            FlushAndReport(background: true);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && !MonsterSpawnZone.UsesCheckpointSaves) GameSave.FlushInBackground();
        }
        private void OnApplicationQuit() { MonsterSpawnZone.CaptureWorldsIfDue(true);FlushAndReport(); }
        private void OnDestroy() { if (!MonsterSpawnZone.UsesCheckpointSaves) FlushAndReport(); }
    }
}
