#if UNITY_INCLUDE_TESTS
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class StageWavePacingTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private GameObject root;
    private MonsterSpawnZone zone;
    private MonsterSpawnSettings settings;

    [SetUp]
    public void CreateZone()
    {
        root = new GameObject("Stage wave pacing fixture");
        root.SetActive(false);
        zone = root.AddComponent<MonsterSpawnZone>();
        typeof(MonsterSpawnZone).GetField("requireTreasureChest", Private).SetValue(zone, false);
        settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<MonsterSpawnSettings>(
            "Assets/GameData/Spawning/MonsterSpawnSettings.asset"));
        typeof(MonsterSpawnZone).GetField("spawnSettings", Private).SetValue(zone, settings);
    }

    [TearDown]
    public void DestroyZone()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(settings);
    }

    [Test]
    public void MinuteSurgeUsesLivePlayerAndNeverReducesDistanceForTerrainOrRetries()
    {
        var actor = root.AddComponent<CharacterHealth>();
        typeof(MonsterSpawnZone).GetField("player", Private).SetValue(zone, actor);
        var sample = typeof(MonsterSpawnZone).GetMethod("SurgeCandidate", Private);
        var valid = typeof(MonsterSpawnZone).GetMethod("IsValidSurgeDistance", Private);
        var state = Random.state;
        try
        {
            Random.InitState(125);
            for (int i = 0; i < 24; ++i)
            {
                actor.transform.position = new Vector3(i * 10f, i, -200f + i);
                var point = (Vector3)sample.Invoke(zone, new object[] { 2.4f, i });
                Assert.That((point - actor.transform.position).magnitude, Is.InRange(25f, 25.01f));
                Assert.IsTrue((bool)valid.Invoke(zone, new object[] { point }));
                actor.transform.position = Vector3.MoveTowards(actor.transform.position, point, 1f);
                Assert.IsFalse((bool)valid.Invoke(zone, new object[] { point + 40f * Vector3.up }));
            }
            Assert.IsTrue((bool)valid.Invoke(zone, new object[] { actor.transform.position + 25f * Vector3.right }));
        }
        finally { Random.state = state; }
    }

    [Test]
    public void MinuteSurgeDoesNotChangeOrdinaryOrGhostRadii()
    {
        Assert.That(zone.SpawnMinimumDistance, Is.EqualTo(10f));
        Assert.That(zone.SpawnMaximumDistance, Is.EqualTo(15f));
        Assert.That(settings.overtimeMinDistance, Is.EqualTo(18f));
        Assert.That(settings.overtimeMaxDistance, Is.EqualTo(35f));
    }

    [TestCase(599.99f, 12.5f)]
    [TestCase(600f, 50f)]
    [TestCase(719.99f, 50f)]
    [TestCase(720f, 6.666667f)]
    [TestCase(839.99f, 23.68253f)]
    [TestCase(840f, 300f)]
    [TestCase(1020f, 405f)]
    [TestCase(1200f, 510f)]
    [TestCase(1500f, 685f)]
    [TestCase(1740f, 825f)]
    public void AuthoredWaveRampsIntoGhosts(float elapsed, float expectedRate)
    {
        SetClock(elapsed);
        Assert.That(zone.IsOvertime, Is.EqualTo(elapsed >= 600f), "HUD/music's original overtime clock is unchanged");
        Assert.That(zone.CurrentSpawnsPerSecond, Is.EqualTo(expectedRate).Within(.001f));
    }

    [TestCase(599f, true)]
    [TestCase(600f, true)]
    [TestCase(731f, true)]
    [TestCase(1799f, true)]
    [TestCase(1800f, false)]
    public void GodShrineSurvivesOvertimeButNotSkullCleanup(float elapsed, bool canSummon)
    {
        var type = typeof(MonsterSpawnZone);
        var skull = AssetDatabase.LoadAssetAtPath<SkullBossData>("Assets/GameData/Survivor/Enemies/SkullMonster/Skull Boss.asset");
        Assert.IsTrue(skull);
        type.GetField("skullBoss", Private).SetValue(zone, skull);
        SetClock(elapsed);
        type.GetField("skullRunSeconds", Private).SetValue(zone, elapsed);
        var window = type.GetProperty("GodShrineWindowOpen", Private);
        Assert.That(window.GetValue(zone), Is.EqualTo(canSummon));
        type.GetField("stageBossShrines", Private).SetValue(zone, true);
        Assert.That(window.GetValue(zone), Is.EqualTo(canSummon), "Foe is independent of portal progression.");
        var tier = ScriptableObject.CreateInstance<FoeBossData>(); // No prefab selects the legacy route for the fixture.
        try
        {
            type.GetField("foeBossData", Private).SetValue(zone, tier);
            Assert.That(window.GetValue(zone), Is.EqualTo(elapsed < 600f), "Unconfigured legacy exit shrines stay unchanged.");
        }
        finally { Object.DestroyImmediate(tier); }
    }

    [TestCase(840f, 30)]
    [TestCase(1500f, 60)]
    public void BlackAndLaterWavesFillTheSharedCapAndRefillAfterKills(float elapsed, int fps)
    {
        int cap = zone.LivingMonsterLimit;
        int live = 0;
        int frame = 0;
        float dt = 1f / fps;
        for (; frame < fps * 12 && live < cap; frame++)
        {
            SetClock(elapsed + frame * dt);
            int count = PlanGhosts(dt, cap - live);
            Assert.That(count, Is.InRange(0, 24));
            live += count;
        }

        Assert.That(live, Is.EqualTo(3000), "A cleared field should refill in under 12 seconds at this frame rate");
        Assert.That(PlanGhosts(dt, cap - live), Is.Zero, "Do not exceed the shared cap");
        live -= 120;
        for (int n = 0; n < fps && live < cap; n++)
        {
            SetClock(elapsed + (frame + n) * dt);
            live += PlanGhosts(dt, cap - live);
        }
        Assert.That(live, Is.EqualTo(cap), "Replace late-wave kills in under a second");
    }

    [Test]
    public void WhiteOpeningKeepsThreeGhostBatchAndOldFrameBudget()
    {
        SetClock(720f);
        Assert.That(PlanGhosts(1f / 60f, 3000), Is.EqualTo(3));
        SetClock(839f);
        Assert.That(PlanGhosts(1f, 3000), Is.EqualTo(4));
    }

    private int PlanGhosts(float dt, int room)
    {
        var flags = typeof(MonsterSpawnZone);
        var args = new object[] { dt, room, 0f };
        int count = (int)flags.GetMethod("PlanOvertimeSpawns", Private).Invoke(zone, args);
        var credit = flags.GetField("overtimeCredit", Private);
        credit.SetValue(zone, Mathf.Max(0f, (float)credit.GetValue(zone) - count * (float)args[2]));
        return count;
    }

    [Test]
    public void OrdinaryRosterLeavesRoomForFirstGhostBatchWithoutIncreasingTotalCap()
    {
        settings.maximumLivingMonsters = 300;
        SetClock(660f);
        var cap = typeof(MonsterSpawnZone).GetProperty("HudEnemyCap", Private);
        Assert.That((int)cap.GetValue(zone), Is.EqualTo(297));
        Assert.That(zone.LivingMonsterLimit, Is.EqualTo(300));
        SetClock(720f);
        Assert.That((int)cap.GetValue(zone), Is.EqualTo(300));
    }

    [Test]
    public void FinalWaveAndGhostsShareThreeThousandSlots()
    {
        Assert.That(zone.LivingMonsterLimit, Is.EqualTo(3000));
        settings.maximumLivingMonsters = 5000;
        Assert.That(zone.LivingMonsterLimit, Is.EqualTo(3000));
        SetClock(485f);
        Assert.That(typeof(MonsterSpawnZone).GetProperty("HudEnemyCap", Private).GetValue(zone), Is.EqualTo(3000));
        SetClock(660f);
        var cap = typeof(MonsterSpawnZone).GetProperty("HudEnemyCap", Private);
        Assert.That((int)cap.GetValue(zone), Is.EqualTo(2997), "Reserve the first three Ghost slots");
        SetClock(720f);
        Assert.That((int)cap.GetValue(zone), Is.EqualTo(3000));
    }

    [Test]
    public void AStageWithoutAGhostEnemyKeepsTheOriginalCutoff()
    {
        settings.overtimeEnemy = null;
        SetClock(600f);
        Assert.That(zone.CurrentSpawnsPerSecond, Is.Zero);
    }

    [TestCase(0f, 1f)]
    [TestCase(.01f, 1.05f)]
    [TestCase(.20f, 2f)]
    [TestCase(.35f, 2.75f)]
    [TestCase(1f, 6f)]
    public void OrdinaryDefenseScalesPerDifficultyPoint(float bonus, float expected)
    {
        zone.AddDifficulty(bonus);
        var defense = typeof(MonsterSpawnZone).GetProperty("OrdinaryEnemyDefense", Private).GetValue(zone);
        Assert.That(defense, Is.EqualTo(expected).Within(.0001f));
    }

    [TestCase("MushroomRewards.asset", 5f)]
    [TestCase("MushranonRewards.asset", 20f)]
    [TestCase("BreadMonster/BreadMonsterData.asset", 30f)]
    [TestCase("PotionMonster/PotionMonsterData.asset", 25f)]
    [TestCase("GolemRewards.asset", 50f)]
    [TestCase("BatRewards.asset", 75f)]
    [TestCase("ForestGolemRewards.asset", 100f)]
    [TestCase("Skullclaw/SkullclawData.asset", 150f)]
    [TestCase("MushnightRewards.asset", 5f)]
    public void OrdinarySpeciesKeepsAuthoredXp(string asset, float xp)
    {
        var species = AssetDatabase.LoadAssetAtPath<MonsterRewardData>("Assets/GameData/Monsters/" + asset);
        Assert.That(MonsterLootSettings.RewardsFor(species).experience, Is.EqualTo(xp));
        Assert.That(RewardOverrides(species, StageEnemyVariant.Elite).xp, Is.Null,
            "Elite continues to use the existing XP multiplier on the species reward");
    }

    [Test]
    public void ScriptedBossXpUsesSeparateAuthoredReward()
    {
        Assert.That(RewardOverrides(settings.firstMiniboss.SpeciesData, StageEnemyVariant.Miniboss).xp, Is.EqualTo(300f));
        Assert.That(RewardOverrides(settings.secondMiniboss.SpeciesData, StageEnemyVariant.Miniboss).xp, Is.EqualTo(350f));
        var portal = RewardOverrides(settings.stageBoss.SpeciesData, StageEnemyVariant.PortalBoss);
        Assert.That(portal.gold, Is.Null, "Keep the existing portal gold and curse multipliers");
        Assert.That(portal.xp, Is.EqualTo(500f));
        typeof(MonsterSpawnZone).GetField("cursedEncounter", Private).SetValue(zone, true);
        Assert.That(RewardOverrides(settings.stageBoss.SpeciesData, StageEnemyVariant.PortalBoss).xp, Is.EqualTo(1000f));
    }

    [TestCase(GhostTier.White, 100f, 200f)]
    [TestCase(GhostTier.Black, 300f, 500f)]
    [TestCase(GhostTier.Red, 1000f, 1500f)]
    [TestCase(GhostTier.Gold, 5000f, 5000f)]
    public void GhostRewardUsesItsSpawnColorNotTheKillClock(GhostTier color, float gold, float xp)
    {
        SetClock(29f * 60f);
        var reward = RewardOverrides(settings.overtimeEnemy.SpeciesData, StageEnemyVariant.Normal, color);
        Assert.That(reward.gold, Is.EqualTo(gold));
        Assert.That(reward.xp, Is.EqualTo(xp));
    }

    private (float? gold, float? xp) RewardOverrides(MonsterRewardData data, StageEnemyVariant variant, GhostTier? color = null) =>
        ((float?, float?))typeof(MonsterSpawnZone).GetMethod("EncounterRewardOverrides", Private)
            .Invoke(zone, new object[] { data, variant, color });

    private void SetClock(float elapsed) =>
        typeof(MonsterSpawnZone).GetField("spawnElapsedSeconds", Private).SetValue(zone, elapsed);
}
#endif
