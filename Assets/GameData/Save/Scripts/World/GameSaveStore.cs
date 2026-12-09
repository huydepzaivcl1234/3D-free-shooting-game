#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Threading.Tasks;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>One main save object, composed of independently versioned subsystem DTOs.</summary>
    public sealed class GameSaveStore
    {
        [Serializable] public sealed class Entry { public string key, value; public bool deleted; }
        [Serializable] private sealed class Document
        {
            public int version = 1;
            public bool legacyAllowed = true;
            public List<Entry> sections = new List<Entry>();
        }
        [Serializable] private sealed class Envelope
        {
            public int version = 1;
            public string payload, checksum;
        }
        private Document document = new Document();
        private readonly Dictionary<string, Entry> index = new Dictionary<string, Entry>();
        public string Path { get; }
        public bool Writable { get; private set; } = true;
        public bool Dirty { get; private set; }
        public bool LegacyAllowed => document.legacyAllowed;
        public string LastError { get; private set; }
        private bool recovered;
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void JS_FileSystem_Sync();
#else
        private Task<string> pendingWrite;
#endif

        public GameSaveStore(string path)
        {
            Path = path;
            Load();
        }
        public bool Contains(string key) => index.TryGetValue(key, out var entry) && !entry.deleted;
        public bool IsKnown(string key) => index.ContainsKey(key);
        public string Get(string key, string fallback) => Contains(key) ? index[key].value : fallback;
        public void Set(string key, string value)
        {
            if (!Writable) return;
            if (Contains(key) && index[key].value == value) return;
            Put(new Entry { key = key, value = value });
        }
        public void Delete(string key)
        {
            if (!Writable || index.TryGetValue(key, out var old) && old.deleted) return;
            Put(new Entry { key = key, deleted = true });
        }
        internal void BlockWrites() => Writable = false;

        private void Put(Entry entry)
        {
            if (string.IsNullOrEmpty(entry.key)) throw new ArgumentException("Save section requires a key.");
            if (index.TryGetValue(entry.key, out var old)) document.sections.Remove(old);
            document.sections.Add(entry);
            index[entry.key] = entry;
            Dirty = true;
        }
        private static string Digest(string text)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }
        private bool TryRead(string path, out Document result, out bool future)
        {
            result = null; future = false;
            try
            {
                var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
                if (envelope == null) return false;
                future = envelope.version > 1;
                if (future || envelope.version != 1 || string.IsNullOrEmpty(envelope.payload) ||
                    envelope.checksum != Digest(envelope.payload)) return false;
                result = JsonUtility.FromJson<Document>(envelope.payload);
                future = result != null && result.version > 1;
                if (result == null || result.version != 1 || result.sections == null) return false;
                var keys = new HashSet<string>();
                foreach (var entry in result.sections)
                    if (entry == null || string.IsNullOrEmpty(entry.key) || !keys.Add(entry.key) ||
                        !entry.deleted && entry.value == null) return false;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            { LastError = ex.Message; return false; }
        }
        private void Load()
        {
            bool any = false;
            foreach (string candidate in new[] { Path, Path + ".bak", Path + ".tmp" })
            {
                if (!File.Exists(candidate)) continue;
                any = true;
                if (TryRead(candidate, out var loaded, out bool future))
                {
                    document = loaded;
                    foreach (var entry in document.sections) index.Add(entry.key, entry);
                    recovered = candidate != Path;
                    Dirty = recovered;
                    LastError = recovered ? "Recovered save from " + candidate : null;
                    return;
                }
                // Never downgrade a newer save to an older backup.
                if (future) { Writable = false; LastError = "Save belongs to a newer version; writing blocked."; return; }
            }
            if (any) { Writable = false; LastError = "No valid save or backup. Original files preserved; writing blocked."; }
        }
        internal void FlushInBackground()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Flush();
#else
            CompleteWrite(false);
            if (!Writable || !Dirty || pendingWrite != null) return;
            // Entries are replaced, never mutated after insertion.
            var snapshot = new Document
            {
                version = document.version, legacyAllowed = document.legacyAllowed,
                sections = new List<Entry>(document.sections)
            };
            pendingWrite = WriteSnapshotInBackground(snapshot, recovered);
            Dirty = false;
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        private Task<string> WriteSnapshotInBackground(Document snapshot, bool preserveBackup) =>
            Task.Run(() => WriteSnapshot(snapshot, preserveBackup));

        private void CompleteWrite(bool wait)
        {
            if (pendingWrite == null || (!wait && !pendingWrite.IsCompleted)) return;
            string error = pendingWrite.GetAwaiter().GetResult();
            pendingWrite = null;
            LastError = error;
            if (error == null) recovered = false;
            else Dirty = true;
        }
#endif

        public bool Flush()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            CompleteWrite(true);
#endif
            if (!Writable) return false;
            if (!Dirty) return true;
            LastError = WriteSnapshot(document, recovered);
            if (LastError != null) return false;
            recovered = false;
            Dirty = false;
            return true;
        }

        private string WriteSnapshot(Document snapshot, bool preserveBackup)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                string payload = JsonUtility.ToJson(snapshot);
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { payload = payload, checksum = Digest(payload) }, true));
                using (var stream = new FileStream(Path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
#if UNITY_WEBGL && !UNITY_EDITOR
                    stream.Flush();
#else
                    stream.Flush(true);
#endif
                }
#if UNITY_WEBGL && !UNITY_EDITOR
                // Stage the backup before promoting the new file, then request IndexedDB sync.
                if (File.Exists(Path))
                {
                    if (!preserveBackup) File.Copy(Path, Path + ".bak", true);
                    File.Delete(Path);
                }
                File.Move(Path + ".tmp", Path);
                JS_FileSystem_Sync();
#else
                if (File.Exists(Path)) File.Replace(Path + ".tmp", Path, preserveBackup ? null : Path + ".bak");
                else File.Move(Path + ".tmp", Path);
#endif
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            { return ex.Message; }
        }

        /// <summary>Only called by explicit New Game/reset. Archive all old files before replacing them.</summary>
        public bool Reset()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            CompleteWrite(true);
#endif
            try
            {
                string suffix = ".reset-" + Guid.NewGuid().ToString("N");
                foreach (string file in new[] { Path, Path + ".bak", Path + ".tmp" })
                    if (File.Exists(file)) File.Move(file, file + suffix);
                document = new Document { legacyAllowed = false };
                index.Clear(); Writable = true; Dirty = true; recovered = false;
                return Flush();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { Writable = false; LastError = ex.Message; return false; }
        }
    }

    /// <summary>Compatibility boundary: gameplay uses JSON; graphics/audio/keybind preferences stay separate.</summary>
    public static class GameSave
    {
        private static GameSaveStore store;
        internal static bool SuppressWrites {get;set;}
        public static bool WorldRestoreFailed { get; private set; }
        public static string WorldRestoreError => MiningLocalization.Text(
            "Could not resume this run. Your save was not overwritten. Restart the game and try again.",
            "Không thể tiếp tục lượt chơi. Tệp lưu chưa bị ghi đè. Hãy mở lại game và thử lại.");
        internal static void BlockWorldWrites()
        {
            WorldRestoreFailed = true;
            ExistingStore?.BlockWrites();
        }
        private static bool WriteBlocked => SuppressWrites || WorldRestoreFailed;
#if UNITY_EDITOR
        // Injected only by isolated Editor tests; never touches the real profile.
        private static GameSaveStore testStore;
        private static bool UseFiles => Application.isPlaying || testStore != null;
        private static GameSaveStore ExistingStore => testStore ?? store;
#else
        private static bool UseFiles => Application.isPlaying;
        private static GameSaveStore ExistingStore => store;
#endif
        public static string FilePath => System.IO.Path.Combine(Application.persistentDataPath, "Saves", "profile.json");
        public static GameSaveStore Store => ExistingStore ?? (store = new GameSaveStore(FilePath));
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearRuntime() { store = null; SuppressWrites=false; WorldRestoreFailed = false; }
        private static bool Legacy(string key) => Store.Writable && Store.LegacyAllowed && !Store.IsKnown(key) && PlayerPrefs.HasKey(key);
        public static bool HasKey(string key) => !UseFiles ? PlayerPrefs.HasKey(key) : Store.Contains(key) || Legacy(key);
        public static string GetString(string key, string fallback = "")
        {
            if (!UseFiles) return PlayerPrefs.GetString(key, fallback);
            if (Legacy(key))
            {
                string legacy = PlayerPrefs.GetString(key, fallback);
                if (!WriteBlocked) Store.Set(key, legacy);
                return legacy;
            }
            return Store.Get(key, fallback);
        }
        public static int GetInt(string key, int fallback = 0)
        {
            if (!UseFiles) return PlayerPrefs.GetInt(key, fallback);
            if (Legacy(key))
            {
                int legacy = PlayerPrefs.GetInt(key, fallback);
                if (!WriteBlocked) Store.Set(key, legacy.ToString(CultureInfo.InvariantCulture));
                return legacy;
            }
            return int.TryParse(Store.Get(key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;
        }
        public static float GetFloat(string key, float fallback = 0)
        {
            if (!UseFiles) return PlayerPrefs.GetFloat(key, fallback);
            if (Legacy(key))
            {
                float legacy = PlayerPrefs.GetFloat(key, fallback);
                if (!float.IsFinite(legacy)) return fallback;
                if (!WriteBlocked) Store.Set(key, legacy.ToString("R", CultureInfo.InvariantCulture));
                return legacy;
            }
            return float.TryParse(Store.Get(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
                !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;
        }
        public static void SetString(string key, string value) { if(WriteBlocked)return; if (UseFiles) Store.Set(key, value); else PlayerPrefs.SetString(key, value); }
        public static void SetInt(string key, int value) { if(WriteBlocked)return; if (UseFiles) Store.Set(key, value.ToString(CultureInfo.InvariantCulture)); else PlayerPrefs.SetInt(key, value); }
        public static void SetFloat(string key, float value)
        {
            if (WriteBlocked || !float.IsFinite(value)) return;
            if (UseFiles) Store.Set(key, value.ToString("R", CultureInfo.InvariantCulture)); else PlayerPrefs.SetFloat(key, value);
        }
        public static void DeleteKey(string key) { if(WriteBlocked)return; if (UseFiles) Store.Delete(key); else PlayerPrefs.DeleteKey(key); }
        // Existing callers request persistence; the host coalesces writes, rather than blocking each transaction.
        public static void Save() { if(WriteBlocked)return; if (!UseFiles) PlayerPrefs.Save(); }
        internal static void FlushInBackground()
        {
            if (!WriteBlocked) ExistingStore?.FlushInBackground();
        }
        public static bool Flush() => !WorldRestoreFailed && (SuppressWrites || ExistingStore == null || ExistingStore.Flush());
        public static bool ResetAll()
        {
            if (UseFiles && !Store.Reset()) return false;
            WorldRestoreFailed = false;
            return true;
        }
    }
}
