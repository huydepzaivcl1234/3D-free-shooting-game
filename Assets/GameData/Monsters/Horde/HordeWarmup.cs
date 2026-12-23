#if ENABLE_MONO && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Reflection;
using GameData.Player.Script;

namespace MiningSimulator.Ores
{
    // Mono compiles these callbacks lazily. Resolve them during terrain setup, without
    // simulating kills, dispatching reward events or advancing the random stream.
    internal static class HordeWarmup
    {
        private static bool ready;

        internal static void Prepare()
        {
            if (ready) return;
            ready = true;
            _ = MonsterLootSettings.Current;

            Compile(typeof(NativeHordeRuntime), "DamageArea", "OnDefeated");
            Compile(typeof(HordeDataWorld), "Damage", "Remove", "RemoveHealthBar");
            Compile(typeof(MonsterSpawnZone), "HandleNativeHordeDefeat", "GrantRewardsCore",
                "TryRollSupportRevive", "ResolveSupportKillPlayer", "NotifyDefeated",
                "VariantExperience", "ForestBossRewardMultiplier");
            Compile(typeof(MonsterKillCredit), "Notify", "NotifyPlayerKill", "IsPlayerOwned");
            Compile(typeof(MiningQuestSystem), "HandleMonsterDefeated", "HandleXpCollected", "AddProgress");
            Compile(typeof(MiningQuestDefinition), "MatchesKill");
            Compile(typeof(MonsterLootSettings), "DropsFor", "RewardsFor");
            Compile(typeof(MiningCardSystem), "TryDrop", "DropChances");
            Compile(typeof(SurvivorAbilities), "OnAppetiteKill");
            Compile(typeof(PlayerStats), "RecordAppetiteKill", "AddExperience");
            Compile(typeof(XPGemManager), "DropRewards", "DropPickup", "MagnetizeAllGems");
            Compile(typeof(PickupManager), "Spawn", "TryMergePair", "Step", "Remove", "Draw");
        }

        private static void Compile(Type owner, params string[] names)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var name in names)
                owner.GetMethod(name, flags)?.MethodHandle.GetFunctionPointer();
        }
    }
}
#endif
