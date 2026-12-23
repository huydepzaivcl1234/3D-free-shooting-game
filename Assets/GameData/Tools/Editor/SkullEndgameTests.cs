#if UNITY_EDITOR
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class SkullEndgameTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static SkullBossData Data() => AssetDatabase.LoadAssetAtPath<SkullBossData>(
        "Assets/GameData/Survivor/Enemies/SkullMonster/Skull Boss.asset");

    [Test]
    public void AuthoredBossUsesFixedStatsAndKeepsBossDefenses()
    {
        var data = Data();
        Assert.That(data.attackSpeed, Is.EqualTo(5f));
        Assert.That(data.physicalDamage, Is.EqualTo(1000f));
        Assert.That(data.biteTrueMaxHealthPercent, Is.EqualTo(5f));
        Assert.That(data.health, Is.EqualTo(10000000f));
        Assert.That(data.controlRampSeconds, Is.EqualTo(600f));
        Assert.That(data.bitesPerWeaken, Is.EqualTo(5));
    }

    [Test]
    public void BiteUsesMaximumNotCurrentHealthAndTruePartBypassesArmor()
    {
        var root = new GameObject("QA Skull mixed bite");
        root.SetActive(false);
        try
        {
            var boss = root.AddComponent<MonsterSpawnZone>();
            var hp = root.AddComponent<CharacterHealth>();
            hp.ConfigureSpawnHealth(4000f);
            hp.RestoreSavedHealth(3000f);
            hp.ConfigureDefenses(100f, 0f);
            var data = Data();
            typeof(MonsterSpawnZone).GetField("skullBoss", PrivateInstance).SetValue(boss, data);
            int damageEvents = 0;
            hp.Damaged += () => damageEvents++;
            float damage = (float)typeof(MonsterSpawnZone).GetMethod("ApplySkullPlayerBite", PrivateInstance)
                .Invoke(boss, new object[] { hp, data.physicalDamage });
            Assert.That(damage, Is.EqualTo(700f).Within(.001f), "500 physical after armor plus 200 true from max HP");
            Assert.That(hp.Health, Is.EqualTo(2300f).Within(.001f));
            Assert.That(damageEvents, Is.EqualTo(1), "A mixed bite should trigger one damage event");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [TestCase(30)]
    [TestCase(59)]
    [TestCase(60)]
    public void FiveBitesPerSecondWithoutBankingAnOutOfRangeBurst(int fps)
    {
        var tick = typeof(MonsterSpawnZone).GetMethod("TickSkullBiteCharge", BindingFlags.Static | BindingFlags.NonPublic);
        var args = new object[] {0f, 1f / fps, Data().attackSpeed, true};
        int hits = 0;
        for (int i = 0; i < fps * 10; i++)
            if ((bool)tick.Invoke(null, args)) hits++;
        Assert.That(hits, Is.EqualTo(50));

        args[3] = false;
        for (int i = 0; i < fps * 2; i++) Assert.That(tick.Invoke(null, args), Is.EqualTo(false));
        Assert.That(args[0], Is.EqualTo(1f));
        args[3] = true;
        Assert.That(tick.Invoke(null, args), Is.EqualTo(true));
        Assert.That(tick.Invoke(null, args), Is.EqualTo(false));
    }
}
#endif
