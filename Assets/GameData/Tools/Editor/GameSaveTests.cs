#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using NUnit.Framework;

namespace MiningSimulator.Ores.Tests
{
    public sealed class GameSaveTests
    {
        private string directory, path;
        [SetUp] public void Setup()
        {
            directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ChestDefense-SaveTest-" + Guid.NewGuid().ToString("N"));
            path = System.IO.Path.Combine(directory, "profile.json");
        }
        [TearDown] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        private static bool PreparePlay(GameSaveStore store)
        {
            var prepare = typeof(MonsterSpawnZone).GetMethod("PrepareCompletedRunForPlay",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            return (bool)prepare.Invoke(null, new object[] { store });
        }

        private const string FirstWorld = "Survivor.WorldMonsters.v2/world-1";
        private const string LegacyWorld = "Survivor.WorldMonsters.v1/Assets/Scenes/SampleScene.unity/Map/Mushroom Spawn Zone";
        private const string PlayerRun = "MiningSimulator.PlayerProgress.v1";
        private const string Archive = "Survivor.LastCompletedRun.v1";

        [TestCase(FirstWorld)]
        [TestCase(LegacyWorld)]
        public void PlayArchivesAVictoryAndStartsFreshWithoutClearingAccountData(string winningKey)
        {
            var save = new GameSaveStore(path);
            const string victory = "{\"version\":1,\"elapsed\":1815,\"skullDefeated\":true}";
            var progress = new System.Collections.Generic.Dictionary<string, string>
            {
                {"Survivor.CapsuleBoy.Skins.v1", "equipped-and-owned"},
                {"MiningSimulator.Quests.v1", "daily-and-achievement-progress"},
                {"MiningSimulator.Inventory.v1", "owned-items"},
                {"MiningSimulator.Gems.v1", "28"},
                {"Mining.Language", "1"},
                {"Future.Profile.Section", "unknown"}
            };
            foreach(var field in progress) save.Set(field.Key, field.Value);
            save.Set(winningKey, victory);
            save.Set(PlayerWallet.MoneySaveKey, "12345");
            save.Set("Survivor.WorldMonsters.v2/world-2", "{\"version\":1}");
            save.Set("Survivor.SupportUpgrades.v1", "old-support");
            save.Set("Survivor.DailyLoot.v1", "old-chest-positions");
            save.Set("Survivor.UnityTerrain.TileSeed/Assets/Scenes/SampleScene.unity", "789");
            save.Set("ChestDefense.PlacedTowers.v1", "old-towers");
            save.Set(PlayerRun, "{\"level\":42}");
            Assert.IsTrue(save.Flush());

            Assert.IsTrue(PreparePlay(save));
            var next = new GameSaveStore(path);
            foreach(var field in progress) Assert.AreEqual(field.Value, next.Get(field.Key, ""));
            foreach(string key in new [] { FirstWorld, LegacyWorld, "Survivor.WorldMonsters.v2/world-2",
                "Survivor.SupportUpgrades.v1", "Survivor.DailyLoot.v1", "ChestDefense.PlacedTowers.v1",
                PlayerRun, PlayerWallet.MoneySaveKey, "Survivor.UnityTerrain.TileSeed/Assets/Scenes/SampleScene.unity" })
            {
                Assert.IsFalse(next.Contains(key), key);
                Assert.IsTrue(next.IsKnown(key), "Tombstone blocks legacy migration: " + key);
            }
            var archive = next.Get(Archive, "");
            StringAssert.Contains(winningKey, archive);
            StringAssert.Contains("1815", archive);
            StringAssert.Contains(PlayerRun, archive);
            StringAssert.Contains(PlayerWallet.MoneySaveKey, archive);
            StringAssert.Contains("12345", archive);
            Assert.IsTrue(PreparePlay(next));
            Assert.AreEqual(archive, next.Get(Archive, ""), "A second Play must not reset or rewrite the archive.");
        }

        [TestCase("{\"version\":1,\"elapsed\":931,\"skullDefeated\":false}")]
        [TestCase("{\"version\":99,\"skullDefeated\":true}")]
        [TestCase("invalid world")]
        public void PlayPreservesAnUnfinishedUnknownOrUnreadableStableCheckpoint(string stable)
        {
            var save = new GameSaveStore(path);
            save.Set(FirstWorld, stable);
            save.Set(LegacyWorld, "{\"version\":1,\"skullDefeated\":true}");
            save.Set(PlayerRun, "keep-normal-resume");
            save.Set(PlayerWallet.MoneySaveKey, "77");
            Assert.IsTrue(save.Flush());

            Assert.IsTrue(PreparePlay(save));
            Assert.AreEqual(stable, save.Get(FirstWorld, ""));
            Assert.AreEqual("keep-normal-resume", save.Get(PlayerRun, ""));
            Assert.AreEqual("77", save.Get(PlayerWallet.MoneySaveKey, ""));
            Assert.IsFalse(save.Contains(Archive));
        }

        [Test]
        public void FailedFreshRunWritePreservesTheVictoryAndCanRetry()
        {
            var save = new GameSaveStore(path);
            const string won = "{\"version\":1,\"skullDefeated\":true}";
            save.Set(FirstWorld, won);
            save.Set(PlayerRun, "old-run-level");
            save.Set(PlayerWallet.MoneySaveKey, "777");
            Assert.IsTrue(save.Flush());
            Directory.CreateDirectory(path + ".tmp");
            Assert.IsFalse(PreparePlay(save));
            Assert.AreEqual(won, save.Get(FirstWorld, ""));
            Assert.AreEqual(won, new GameSaveStore(path).Get(FirstWorld, ""));
            Assert.AreEqual("old-run-level", save.Get(PlayerRun, ""));
            Assert.AreEqual("777", new GameSaveStore(path).Get(PlayerWallet.MoneySaveKey, ""));
            Assert.IsFalse(save.Contains(Archive));
            Directory.Delete(path + ".tmp");
            Assert.IsTrue(PreparePlay(save));
            Assert.IsFalse(new GameSaveStore(path).Contains(FirstWorld));
        }

        [Test]
        public void KiteKeepsFirstQuoteAcrossReopenAndSaveReload()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var storeField = typeof(GameSave).GetField("testStore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var oldStore = storeField.GetValue(null);
            var random = UnityEngine.Random.state;
            var owner = new UnityEngine.GameObject("Kite quote test");
            owner.SetActive(false);
            var data = UnityEngine.ScriptableObject.CreateInstance<GameData.Player.Script.SurvivorLootData>();
            try
            {
                var save = new GameSaveStore(path);
                save.Set("Survivor.DailyLoot.v1", "{\"version\":5,\"day\":1,\"boxes\":[],\"paidOpenCount\":2}");
                storeField.SetValue(null, save);
                var loot = owner.AddComponent<GameData.Player.Script.SurvivorDailyLoot>();
                loot.data = data;
                var type = loot.GetType();
                var load = type.GetMethod("Load", flags);
                var quote = type.GetMethod("EnsureCourierQuote", flags);
                var count = type.GetProperty("offerCount", flags);
                var total = type.GetProperty("offerCost", flags);
                load.Invoke(loot, null);
                quote.Invoke(loot, new object[] { 5 });
                int size = (int)count.GetValue(loot);
                Assert.That(size, Is.InRange(1, 5));
                Assert.AreEqual(2053 * size / 100f, (float)total.GetValue(loot));
                Assert.IsTrue(save.Flush());
                storeField.SetValue(null, new GameSaveStore(path));
                type.GetMethod("ResetCourier", flags).Invoke(loot, null);
                type.GetField("progress", flags).SetValue(loot, null);
                load.Invoke(loot, null);
                // Later prices and stock changes must not roll a replacement quote.
                data.startingChestGoldPrice = 50f;
                quote.Invoke(loot, new object[] { 1 });
                Assert.AreEqual(size, count.GetValue(loot));
                Assert.AreEqual(2053 * size / 100f, (float)total.GetValue(loot));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(data);
                storeField.SetValue(null, oldStore);
                UnityEngine.Random.state = random;
            }
        }

        [Test]
        public void FreshRunWalletUsesItsStartingGoldAndKeepsAccountGems()
        {
            const System.Reflection.BindingFlags nonpublic = System.Reflection.BindingFlags.NonPublic;
            var testStore = typeof(GameSave).GetField("testStore", nonpublic | System.Reflection.BindingFlags.Static);
            object previous = testStore.GetValue(null);
            var save = new GameSaveStore(path);
            save.Set(FirstWorld, "{\"version\":1,\"skullDefeated\":true}");
            save.Set(PlayerWallet.MoneySaveKey, "12345");
            save.Set(GameEconomyData.DefaultGemSaveKey, "28");
            Assert.IsTrue(save.Flush());
            Assert.IsTrue(PreparePlay(save));

            var root = new UnityEngine.GameObject("Fresh run wallet fixture");
            root.SetActive(false);
            try
            {
                testStore.SetValue(null, new GameSaveStore(path));
                var wallet = root.AddComponent<PlayerWallet>();
                var flags = nonpublic | System.Reflection.BindingFlags.Instance;
                typeof(PlayerWallet).GetField("currentMoney", flags).SetValue(wallet, 25f);
                typeof(PlayerWallet).GetMethod("Awake", flags).Invoke(wallet, null);
                Assert.AreEqual(25f, wallet.CurrentMoney);
                Assert.AreEqual(28f, wallet.CurrentGems);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                testStore.SetValue(null, previous);
            }
        }

        [Test] public void WorldMigrationPrefersStableKeyThenLegacyPaths()
        {
            var resolve = typeof(MonsterSpawnZone).GetMethod("ResolveWorldSaveKey",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.IsNotNull(resolve);
            var keys = new System.Collections.Generic.HashSet<string> { "shipped-legacy" };
            string ReadKey() => (string)resolve.Invoke(null, new object[]
                { "stable", "current-legacy", "shipped-legacy", new Func<string, bool>(keys.Contains) });
            Assert.AreEqual("shipped-legacy", ReadKey());
            keys.Add("current-legacy");
            Assert.AreEqual("current-legacy", ReadKey());
            keys.Add("stable");
            Assert.AreEqual("stable", ReadKey());
            keys.Clear();
            Assert.AreEqual("stable", ReadKey());
        }

        [Test] public void FailedWorldRestorePreservesProfileUntilExplicitReset()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static;
            var testStore = typeof(GameSave).GetField("testStore", flags);
            var block = typeof(GameSave).GetMethod("BlockWorldWrites", flags);
            var failureFlag = typeof(GameSave).GetProperty(nameof(GameSave.WorldRestoreFailed));
            var priorStore = testStore.GetValue(null);
            bool priorFailure = GameSave.WorldRestoreFailed;
            const string section = "GameSaveTests.world";
            var isolated = new GameSaveStore(path);
            isolated.Set(section, "original");
            Assert.IsTrue(isolated.Flush());
            testStore.SetValue(null, isolated);
            try
            {
                block.Invoke(null, null);
                Assert.IsTrue(GameSave.WorldRestoreFailed);
                GameSave.SetString(section, "partial");
                Assert.IsFalse(GameSave.Flush());
                Assert.AreEqual("original", new GameSaveStore(path).Get(section, ""));
                Assert.IsTrue(GameSave.ResetAll());
                Assert.IsFalse(GameSave.WorldRestoreFailed);
                Assert.IsFalse(new GameSaveStore(path).Contains(section));
            }
            finally
            {
                failureFlag.GetSetMethod(true).Invoke(null, new object[] { priorFailure });
                testStore.SetValue(null, priorStore);
            }
        }

        [Test] public void NewProfileRoundTripsIndependentSections()
        {
            var save = new GameSaveStore(path);
            Assert.IsTrue(save.LegacyAllowed);
            save.Set("wallet", "123.5"); save.Set("inventory", "{\"version\":4,\"items\":[1,2]}");
            Assert.IsTrue(save.Flush());
            var loaded = new GameSaveStore(path);
            Assert.AreEqual("123.5", loaded.Get("wallet", ""));
            Assert.AreEqual(save.Get("inventory", ""), loaded.Get("inventory", ""));
            Assert.IsFalse(loaded.Dirty);
        }
        [Test] public void DeletedSectionDoesNotResurrectLegacyValue()
        {
            var save = new GameSaveStore(path); save.Delete("old-key"); save.Flush();
            var loaded = new GameSaveStore(path);
            Assert.IsTrue(loaded.IsKnown("old-key")); Assert.IsFalse(loaded.Contains("old-key"));
        }
        [Test] public void CorruptPrimaryRecoversPreviousCompleteBackup()
        {
            var save = new GameSaveStore(path); save.Set("gold", "10"); save.Flush();
            save.Set("gold", "20"); save.Flush(); File.WriteAllText(path, "broken");
            var recovered = new GameSaveStore(path);
            Assert.IsTrue(recovered.Writable); Assert.AreEqual("10", recovered.Get("gold", ""));
            Assert.IsTrue(recovered.Flush()); Assert.AreEqual("10", new GameSaveStore(path).Get("gold", ""));
        }
        [Test] public void UnrecoverableCorruptionNeverOverwritesOriginal()
        {
            Directory.CreateDirectory(directory); File.WriteAllText(path, "broken");
            var save = new GameSaveStore(path); save.Set("gold", "100");
            Assert.IsFalse(save.Flush()); Assert.AreEqual("broken", File.ReadAllText(path));
        }
        [Test] public void FutureVersionNeverDowngradesToBackup()
        {
            var save = new GameSaveStore(path); save.Set("a", "1"); save.Flush(); save.Set("a", "2"); save.Flush();
            File.WriteAllText(path, "{\"version\":99}");
            var future = new GameSaveStore(path);
            Assert.IsFalse(future.Writable); Assert.IsFalse(future.Flush());
            Assert.AreEqual("{\"version\":99}", File.ReadAllText(path));
        }
        [Test] public void UnknownSectionsSurviveKnownSectionUpdates()
        {
            var save = new GameSaveStore(path); save.Set("future-monster", "opaque-data"); save.Flush();
            var loaded = new GameSaveStore(path); loaded.Set("wallet", "7"); loaded.Flush();
            Assert.AreEqual("opaque-data", new GameSaveStore(path).Get("future-monster", ""));
        }
        [Test] public void ExplicitResetArchivesAndDisablesLegacyMigration()
        {
            var save = new GameSaveStore(path); save.Set("gold", "10"); save.Flush();
            Assert.IsTrue(save.Reset());
            var reset = new GameSaveStore(path);
            Assert.IsFalse(reset.LegacyAllowed); Assert.IsFalse(reset.Contains("gold"));
            Assert.AreEqual(1, Directory.GetFiles(directory, "*.reset-*").Length);
        }
        [Test] public void FailedExplicitResetPreservesOldProfileAndPendingChanges()
        {
            var save = new GameSaveStore(path);
            save.Set("gold", "11");
            Assert.IsTrue(save.Flush());
            save.Set("gold", "22");
            Assert.IsTrue(save.Flush());
            save.Set("gold", "33");
            Directory.CreateDirectory(path + ".tmp");

            Assert.IsFalse(save.Reset());
            Assert.IsNotEmpty(save.LastError);
            Assert.IsTrue(File.Exists(path));
            Assert.AreEqual("22", new GameSaveStore(path).Get("gold", ""));
            Assert.IsTrue(File.Exists(path + ".bak"));
            Assert.AreEqual("33", save.Get("gold", ""));
            Assert.IsTrue(save.Dirty);
            Assert.IsTrue(save.Writable);

            Directory.Delete(path + ".tmp");
            Assert.IsTrue(save.Flush());
            Assert.AreEqual("33", new GameSaveStore(path).Get("gold", ""));
        }

        [Test] public void InterruptedFirstWriteRecoversValidatedTemp()
        {
            var save = new GameSaveStore(path); save.Set("gold", "42"); save.Flush(); File.Move(path, path + ".tmp");
            var loaded = new GameSaveStore(path);
            Assert.AreEqual("42", loaded.Get("gold", "")); Assert.IsTrue(loaded.Flush()); Assert.IsTrue(File.Exists(path));
        }
        [Test] public void WriteFailureRetainsDirtyDataForRetry()
        {
            Directory.CreateDirectory(directory); File.WriteAllText(System.IO.Path.Combine(directory, "blocker"), "file");
            var save = new GameSaveStore(System.IO.Path.Combine(directory, "blocker", "profile.json"));
            save.Set("gold", "55"); Assert.IsFalse(save.Flush()); Assert.IsTrue(save.Dirty);
        }
        [Test] public void LegacyPrefsMigrateWithoutDeletingOriginalAndTombstonesWin()
        {
            string prefix = "SaveTests." + Guid.NewGuid().ToString("N");
            var field = typeof(GameSave).GetField("testStore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            try
            {
                UnityEngine.PlayerPrefs.SetInt(prefix + ".int", 12);
                UnityEngine.PlayerPrefs.SetFloat(prefix + ".float", 3.5f);
                UnityEngine.PlayerPrefs.SetString(prefix + ".json", "{\"version\":4}");
                var isolated = new GameSaveStore(path); field.SetValue(null, isolated);
                Assert.AreEqual(12, GameSave.GetInt(prefix + ".int"));
                Assert.AreEqual(3.5f, GameSave.GetFloat(prefix + ".float"));
                Assert.AreEqual("{\"version\":4}", GameSave.GetString(prefix + ".json"));
                Assert.IsTrue(GameSave.Flush());
                Assert.IsTrue(UnityEngine.PlayerPrefs.HasKey(prefix + ".int"));
                GameSave.DeleteKey(prefix + ".int"); GameSave.Flush();
                field.SetValue(null, new GameSaveStore(path));
                Assert.IsFalse(GameSave.HasKey(prefix + ".int"));
                Assert.AreEqual(0, GameSave.GetInt(prefix + ".int"));
                Assert.IsTrue(GameSave.ResetAll());
                Assert.AreEqual(0, GameSave.GetFloat(prefix + ".float"));
            }
            finally
            {
                field.SetValue(null, null);
                foreach (string suffix in new[] { ".int", ".float", ".json" }) UnityEngine.PlayerPrefs.DeleteKey(prefix + suffix);
            }
        }
    }
}
#endif
