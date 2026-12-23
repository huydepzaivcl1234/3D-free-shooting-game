#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using GameData.Player.Script;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;
using Obj = UnityEngine.Object;

public sealed class MagicRapierFacingTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Type CombatType = typeof(SurvivorAutoCombat);
    private readonly List<CharacterHealth> targets = new();
    private GameObject actor;
    private SurvivorAutoCombat combat;
    private SurvivorCombatData core;
    private MagicRapierWeaponData weapon;
    private HashSet<CharacterHealth> hostiles;

    [SetUp]
    public void Prepare()
    {
        actor = new GameObject("Rapier fixture") { hideFlags = HideFlags.HideAndDontSave };
        actor.SetActive(false);
        actor.transform.SetPositionAndRotation(new Vector3(4000,100,4000), Quaternion.identity);
        var stats = actor.AddComponent<PlayerStats>();
        var playerHealth = actor.AddComponent<CharacterHealth>();
        playerHealth.ConfigureSpawnHealth(50);
        combat = actor.AddComponent<SurvivorAutoCombat>();
        core = ScriptableObject.CreateInstance<SurvivorCombatData>();
        weapon = ScriptableObject.CreateInstance<MagicRapierWeaponData>();
        core.magicRapier = weapon;
        combat.data = core;
        typeof(PlayerStats).GetField("coreData", Any).SetValue(stats, core);
        var levels = (int[])typeof(PlayerStats).GetField("upgradeLevels", Any).GetValue(stats);
        levels[(int)SurvivorUpgradeId.RapierRank] = 1;
        CombatType.GetField("health", Any).SetValue(combat, playerHealth);
        weapon.baseProjectileCount = 4;
        weapon.damage = 1f;
        hostiles = (HashSet<CharacterHealth>)typeof(CharacterHealth).GetProperty("HostileWorldBarActors", Any).GetValue(null);
    }

    [TearDown]
    public void Cleanup()
    {
        foreach (var target in targets)
        {
            hostiles.Remove(target);
            if (target) Obj.DestroyImmediate(target.gameObject);
        }
        targets.Clear();
        if (actor) Obj.DestroyImmediate(actor);
        if (core) Obj.DestroyImmediate(core);
        if (weapon) Obj.DestroyImmediate(weapon);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void FourThrustsUseDistinctTargetsBeforeReusingOne(int count)
    {
        var positions = new[] { Vector3.right * 2f, Vector3.back * 2.25f, Vector3.left * 2.5f, Vector3.forward * 2.75f };
        for (int i = 0; i < count; i++) AddTarget(positions[i]);
        Tick();
        ReleaseQueuedThrusts();
        var live = LiveThrusts();
        Assert.That(LiveCount(), Is.EqualTo(4));
        for (int i = 0; i < 4; i++)
            Assert.That(Vector3.Dot(Direction(live, i), positions[i % count].normalized), Is.GreaterThan(.999f));
        foreach (var enemy in targets) Assert.That(CurrentHealth(enemy), Is.LessThan(100f));
    }

    [Test]
    public void DeadTargetDoesNotWasteTheNextThrust()
    {
        var first = AddTarget(Vector3.right * 2f);
        first.RestoreSavedHealth(.05f);
        var second = AddTarget(Vector3.back * 2.75f);
        Tick();
        Assert.That(first.IsTargetable, Is.False);
        ReleaseQueuedThrusts();
        var live = LiveThrusts();
        Assert.That(LiveCount(), Is.EqualTo(4));
        Assert.That(Vector3.Dot(Direction(live, 0), Vector3.right), Is.GreaterThan(.999f));
        for (int i = 1; i < 4; i++)
            Assert.That(Vector3.Dot(Direction(live, i), Vector3.back), Is.GreaterThan(.999f));
        Assert.That(CurrentHealth(second), Is.LessThan(100f));
    }

    [Test]
    public void EnemyOutsideBladeReachDoesNotStealAThrust()
    {
        var distant = AddTarget(Vector3.right * 6f);
        Tick();
        ReleaseQueuedThrusts();
        var live = LiveThrusts();
        Assert.That(LiveCount(), Is.EqualTo(4));
        for (int i = 0; i < 4; i++)
            Assert.That(Vector3.Dot(Direction(live, i), actor.transform.forward), Is.GreaterThan(.999f));
        Assert.That(CurrentHealth(distant), Is.EqualTo(100f));
    }

    [Test]
    public void EachStraightThrustCanPierceMoreThanItsAssignedTarget()
    {
        weapon.baseProjectileCount = 1;
        var near = AddTarget(Vector3.right * 1.25f);
        var far = AddTarget(Vector3.right * 3f);
        Tick();
        Assert.That(CurrentHealth(near), Is.LessThan(100f));
        Assert.That(CurrentHealth(far), Is.LessThan(100f));
    }

    [Test]
    public void ClearingCombatAlsoClearsThePendingVolley()
    {
        AddTarget(Vector3.right * 2f);
        Tick();
        Assert.That(CombatType.GetField("rapierPending", Any).GetValue(combat), Is.EqualTo(3));
        CombatType.GetMethod("ClearRapier", Any).Invoke(combat, null);
        Assert.That(CombatType.GetField("rapierPending", Any).GetValue(combat), Is.Zero);
        Assert.That(LiveCount(), Is.Zero);
    }

    private CharacterHealth AddTarget(Vector3 fromActor)
    {
        var go = new GameObject("Rapier hostile") { hideFlags = HideFlags.HideAndDontSave };
        go.transform.position = actor.transform.position + fromActor;
        var enemy = go.AddComponent<CharacterHealth>();
        enemy.ConfigureSpawnHealth(100);
        hostiles.Add(enemy);
        targets.Add(enemy);
        return enemy;
    }

    private void Tick() => CombatType.GetMethod("TickRapier", Any).Invoke(combat, new object[]{ null });

    private void ReleaseQueuedThrusts()
    {
        var queue = (Array)CombatType.GetField("rapierQueue", Any).GetValue(combat);
        int head = (int)CombatType.GetField("rapierHead", Any).GetValue(combat);
        int pending = (int)CombatType.GetField("rapierPending", Any).GetValue(combat);
        for (int i = 0; i < pending; i++)
        {
            int index = (head + i) % queue.Length;
            var line = queue.GetValue(index);
            line.GetType().GetField("time", Any).SetValue(line, Time.time);
            queue.SetValue(line, index);
        }
        Tick();
    }

    // CharacterHealth.Health returns MaxHealth in Edit Mode.
    private static float CurrentHealth(CharacterHealth enemy) =>
        (float)typeof(CharacterHealth).GetField("health", Any).GetValue(enemy);

    private Array LiveThrusts() => (Array)CombatType.GetField("liveRapiers", Any).GetValue(combat);
    private int LiveCount() => (int)CombatType.GetField("rapierLive", Any).GetValue(combat);
    private static Vector3 Direction(Array lines, int index)
    {
        object line = lines.GetValue(index);
        return (Vector3)line.GetType().GetField("direction", Any).GetValue(line);
    }
}
#endif
