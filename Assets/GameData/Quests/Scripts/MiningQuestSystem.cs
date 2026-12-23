using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Owns saved daily/weekly quest progress and reward claiming.</summary>
    [DisallowMultipleComponent]
    public sealed class MiningQuestSystem : MonoBehaviour
    {
        [Serializable]
        private sealed class SavedQuestEntry
        {
            public string questId;
            public double progress;
            public bool claimed;
        }

        [Serializable]
        private sealed class SavedQuestState
        {
            public int version = 1;
            public string dailyStamp;
            public string weeklyStamp;
            public List<SavedQuestEntry> entries = new();
        }

        private sealed class RuntimeQuestState
        {
            public double Progress;
            public bool Claimed;
        }

        [Header("References")]
        [SerializeField] private MiningQuestData data;
        [SerializeField] private PlayerWallet wallet;
        [SerializeField] private MiningRebirthSystem rebirthSystem;

        private readonly Dictionary<string, RuntimeQuestState> states = new();
        private string dailyStamp;
        private string weeklyStamp;
        private DateTime checkedDailyPeriod, checkedWeeklyPeriod;
        private bool initialized;
        private bool dirty;

        public MiningQuestData Data => data;
        public event Action QuestsChanged;
        public event Action<MiningQuestDefinition, float> RewardClaimed;

        private void Awake()
        {
            ResolveReferences();
            InitializeState();
        }

        private void OnEnable()
        {
            ResolveReferences();
            InitializeState();
            GameSaveHost.BeforeCheckpoint += SaveProgress;
            Subscribe();
            RefreshPeriods();
        }

        private void OnDisable()
        {
            GameSaveHost.BeforeCheckpoint -= SaveProgress;
            Unsubscribe();
            SaveState(true);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveState(true);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) RefreshPeriods();
        }

        private void OnApplicationQuit()
        {
            SaveState(true);
        }

        public int GetProgress(string questId)
        {
            if (string.IsNullOrWhiteSpace(questId)) return 0;
            RefreshPeriods();
            return states.TryGetValue(questId, out RuntimeQuestState state)
                ? (int)Math.Min(int.MaxValue, state.Progress)
                : 0;
        }

        public bool IsClaimed(string questId)
        {
            if (string.IsNullOrWhiteSpace(questId)) return false;
            RefreshPeriods();
            return states.TryGetValue(questId, out RuntimeQuestState state) && state.Claimed;
        }

        public bool IsComplete(string questId)
        {
            MiningQuestDefinition definition = data != null ? data.GetDefinition(questId) : null;
            return definition != null && GetProgress(questId) >= definition.TargetAmount;
        }

        public bool TryClaimReward(string questId, out float rewardAmount)
        {
            rewardAmount = 0f;
            RefreshPeriods();
            MiningQuestDefinition definition = data != null ? data.GetDefinition(questId) : null;
            if (definition == null || !definition.IsValid || wallet == null ||
                !states.TryGetValue(questId, out RuntimeQuestState state) ||
                state.Claimed || state.Progress < definition.TargetAmount)
            {
                return false;
            }

            rewardAmount = definition.RollReward();
            if (!float.IsFinite(rewardAmount) || rewardAmount < 0f) return false;

            state.Claimed = true;
            wallet.AddMoney(rewardAmount);
            dirty = true;
            SaveState(true);
            RewardClaimed?.Invoke(definition, rewardAmount);
            QuestsChanged?.Invoke();
            return true;
        }

        public void RefreshPeriods()
        {
            InitializeState();
            if (!data) return;
            DateTime now = DateTime.Now;
            DateTime dailyPeriod = data.PeriodStart(MiningQuestPeriod.Daily, now);
            DateTime weeklyPeriod = data.PeriodStart(MiningQuestPeriod.Weekly, now);
            if (dailyPeriod == checkedDailyPeriod && weeklyPeriod == checkedWeeklyPeriod) return;
            checkedDailyPeriod = dailyPeriod;
            checkedWeeklyPeriod = weeklyPeriod;
            string currentDaily = GetStamp(dailyPeriod);
            string currentWeekly = GetStamp(weeklyPeriod);
            bool dailyChanged = !string.Equals(dailyStamp, currentDaily, StringComparison.Ordinal);
            bool weeklyChanged = !string.Equals(weeklyStamp, currentWeekly,
                StringComparison.Ordinal);
            if (!dailyChanged && !weeklyChanged)
            {
                return;
            }

            dailyStamp = currentDaily;
            weeklyStamp = currentWeekly;
            if (data != null)
            {
                foreach (MiningQuestDefinition quest in data.Quests)
                {
                    if (quest == null || !quest.IsValid || !states.TryGetValue(quest.QuestId,
                            out RuntimeQuestState state))
                    {
                        continue;
                    }
                    if ((dailyChanged && quest.Period == MiningQuestPeriod.Daily) ||
                        (weeklyChanged && quest.Period == MiningQuestPeriod.Weekly))
                    {
                        state.Progress = 0;
                        state.Claimed = false;
                    }
                }
            }

            dirty = true;
            SaveState(true);
            QuestsChanged?.Invoke();
        }

        public TimeSpan GetTimeUntilReset(MiningQuestPeriod period)
        {
            DateTime now = DateTime.Now;
            if (!data) return TimeSpan.Zero;
            DateTime reset = data.PeriodStart(period, now).AddDays(period == MiningQuestPeriod.Daily ? 1 : 7);
            return reset > now ? reset - now : TimeSpan.Zero;
        }

        /// <summary>Only called by the Settings full-data reset.</summary>
        public void ResetAllData()
        {
            exhaustedCount = 0;
            if (data != null) GameSave.DeleteKey(data.SaveKey);
            states.Clear();
            initialized = false;
            dirty = false;
            InitializeState();
            SaveState(true);
            QuestsChanged?.Invoke();
        }





        private void HandleRebirthCompleted(int completedCount)
        {
            AddProgress(MiningQuestObjective.Rebirth, 1);
        }

        private void HandleMonsterDefeated(MonsterRewardData species, bool boss) =>
            AddProgress(MiningQuestObjective.KillMonster, 1, species, boss);

        private void HandleXpCollected(float amount) => AddProgress(MiningQuestObjective.CollectXp, amount);

        private int progressFrame = -1;
        private readonly (MonsterRewardData species, bool boss)[] exhausted = new (MonsterRewardData, bool)[32];
        private int exhaustedCount;

        private void SaveProgress() => SaveState(false);

        private void AddProgress(MiningQuestObjective objective, float amount,
            MonsterRewardData species = null, bool boss = false)
        {
            if (!float.IsFinite(amount) || amount <= 0f || data == null) return;
            if (progressFrame != Time.frameCount)
            {
                exhaustedCount = 0;
                progressFrame = Time.frameCount;
                RefreshPeriods();
            }
            // A single blast can alternate species thousands of times in one frame.
            if (species)
                for (int i = 0; i < exhaustedCount; i++)
                    if (ReferenceEquals(species, exhausted[i].species) && boss == exhausted[i].boss) return;
            bool changed = false;
            var quests = data.Quests;
            for (int i = 0; i < quests.Count; i++)
            {
                var quest = quests[i];
                if (quest == null || !quest.IsValid ||
                    !(objective == MiningQuestObjective.KillMonster ? quest.MatchesKill(species, boss) : quest.Objective == objective))
                    continue;
                if (!states.TryGetValue(quest.QuestId, out var state))
                    states.Add(quest.QuestId, state = new RuntimeQuestState());
                if (state.Claimed || state.Progress >= quest.TargetAmount) continue;

                state.Progress = Math.Min(quest.TargetAmount, state.Progress + amount);
                changed = true;
            }
            if (!changed)
            {
                if (species && exhaustedCount < exhausted.Length)
                    exhausted[exhaustedCount++] = (species, boss);
                return;
            }
            dirty = true;
            if (!MonsterSpawnZone.UsesCheckpointSaves) SaveProgress();
            QuestsChanged?.Invoke();
        }

        private void InitializeState()
        {
            if (initialized) return;
            initialized = true;
            checkedDailyPeriod = checkedWeeklyPeriod = default;
            if (!data) return;
            DateTime now = DateTime.Now;
            dailyStamp = GetStamp(data.PeriodStart(MiningQuestPeriod.Daily, now));
            weeklyStamp = GetStamp(data.PeriodStart(MiningQuestPeriod.Weekly, now));
            LoadState();
            EnsureDefinitionStates();
        }

        private void LoadState()
        {
            if (data == null || !GameSave.HasKey(data.SaveKey)) return;
            string json = GameSave.GetString(data.SaveKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json)) return;

            SavedQuestState saved;
            try
            {
                saved = JsonUtility.FromJson<SavedQuestState>(json);
            }
            catch (Exception)
            {
                saved = null;
            }
            if (saved == null) return;

            dailyStamp = string.IsNullOrWhiteSpace(saved.dailyStamp)
                ? dailyStamp
                : saved.dailyStamp;
            weeklyStamp = string.IsNullOrWhiteSpace(saved.weeklyStamp)
                ? weeklyStamp
                : saved.weeklyStamp;
            if (saved.entries == null) return;
            foreach (SavedQuestEntry entry in saved.entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.questId)) continue;
                states[entry.questId] = new RuntimeQuestState
                {
                    Progress = double.IsFinite(entry.progress) ? Math.Max(0, entry.progress) : 0,
                    Claimed = entry.claimed
                };
            }
        }

        private void EnsureDefinitionStates()
        {
            if (data == null) return;
            foreach (MiningQuestDefinition quest in data.Quests)
            {
                if (quest == null || !quest.IsValid) continue;
                if (!states.ContainsKey(quest.QuestId))
                {
                    states.Add(quest.QuestId, new RuntimeQuestState());
                }
            }
        }

        private void SaveState(bool flush)
        {
            if (data == null || (!dirty && !flush)) return;
            var saved = new SavedQuestState
            {
                dailyStamp = dailyStamp,
                weeklyStamp = weeklyStamp
            };
            foreach (MiningQuestDefinition quest in data.Quests)
            {
                if (quest == null || !quest.IsValid || !states.TryGetValue(quest.QuestId,
                        out RuntimeQuestState state))
                {
                    continue;
                }
                saved.entries.Add(new SavedQuestEntry
                {
                    questId = quest.QuestId,
                    progress = state.Progress,
                    claimed = state.Claimed
                });
            }
            GameSave.SetString(data.SaveKey, JsonUtility.ToJson(saved));
            if (flush) GameSave.Save();
            dirty = false;
        }

        private void Subscribe()
        {
            Unsubscribe();
            MonsterKillCredit.Defeated += HandleMonsterDefeated;
            XPGemManager.XpCollected += HandleXpCollected;
            if (rebirthSystem != null) rebirthSystem.RebirthCompleted += HandleRebirthCompleted;
        }

        private void Unsubscribe()
        {
            MonsterKillCredit.Defeated -= HandleMonsterDefeated;
            XPGemManager.XpCollected -= HandleXpCollected;
            if (rebirthSystem != null) rebirthSystem.RebirthCompleted -= HandleRebirthCompleted;
        }

        private void ResolveReferences()
        {
            wallet ??= FindAnyObjectByType<PlayerWallet>(FindObjectsInactive.Include);
            rebirthSystem ??= FindAnyObjectByType<MiningRebirthSystem>(
                FindObjectsInactive.Include);
        }

        private static string GetStamp(DateTime periodStart) =>
            periodStart.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
    }
}
