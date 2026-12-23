#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using GameData.Player.Script;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class StaminaPotionTests
{
    private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.NonPublic;
    private GameObject owner;
    private XPGemManager pickups;
    private AnimationRunMana stamina;

    [SetUp]
    public void SetUp()
    {
        owner = new GameObject("Isolated stamina potion fixture") { hideFlags = HideFlags.HideAndDontSave };
        owner.SetActive(false);
        pickups = owner.AddComponent<XPGemManager>();
        stamina = owner.AddComponent<AnimationRunMana>();
        typeof(XPGemManager).GetField("stamina", Methods).SetValue(pickups, stamina);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(owner);

    private object Invoke(string method, params object[] args) =>
        typeof(XPGemManager).GetMethod(method, Methods).Invoke(pickups, args);

    private List<XPGemManager.Gem> Capture() => (List<XPGemManager.Gem>)Invoke("Capture");

    private void MoveThroughPotion() => Invoke("StepStaminaPotions", .6f, Vector3.up * .8f);

    private void Spend(float seconds) =>
        typeof(AnimationRunMana).GetMethod("AdvanceMana", Methods).Invoke(stamina, new object[] { seconds, true });

    [Test]
    public void NearbyLootBottlesRetainFullRecoveryAfterStacking()
    {
        for (int i = 0; i < 32; i++) Invoke("DropStaminaPotion", Vector3.right * (20f + i * .02f));
        Invoke("StackExtraDrops", .1f);
        Assert.AreEqual(32, Capture().Count);
        MoveThroughPotion();
        Invoke("StackExtraDrops", .6f);
        var saved = Capture();
        Assert.AreEqual(1, saved.Count);
        Assert.AreEqual(.32f, saved[0].xp, .00001f);
        Invoke("Restore", saved);
        Assert.AreEqual(.32f, Capture()[0].xp, .00001f);
    }

    [Test]
    public void PickupRangeStartsVisiblePullAndCreditRequiresContact()
    {
        stamina.Refill();
        Spend(1f);
        var stats = owner.GetComponent<PlayerStats>();
        typeof(XPGemManager).GetField("stats", Methods).SetValue(pickups, stats);
        var center = Vector3.up * .8f;
        Invoke("DropStaminaPotion", Vector3.right * 6f);
        MoveThroughPotion();
        MoveThroughPotion();
        Assert.That(Capture()[0].position.x, Is.EqualTo(6f));
        var totals = (float[])typeof(PlayerStats).GetField("upgradeTotals", Methods).GetValue(stats);
        totals[(int)SurvivorUpgradeId.ChaosPickupRange] = 20f;
        Invoke("StepStaminaPotions", .1f, center);
        Assert.That(Capture()[0].position.x, Is.InRange(5f, 5.99f));
        Assert.That(stamina.CurrentMana, Is.EqualTo(90f));
        for (int frame = 0; frame < 60; frame++)
            Invoke("StepStaminaPotions", 1f / 60f, center);
        Assert.That(Capture(), Is.Empty);
        Assert.That(stamina.CurrentMana, Is.EqualTo(91f));
    }

    [Test]
    public void GlobalPulseFollowsPlayerAcrossRestoreAndExcludesFutureDrops()
    {
        stamina.Refill();
        Spend(1f);
        var center = Vector3.up * .8f;
        Invoke("DropStaminaPotion", Vector3.right * 24f);
        pickups.MagnetizeAllGems(); // Miniboss's XP-only pulse.
        MoveThroughPotion();
        Assert.That(Capture()[0].position.x, Is.EqualTo(24f));
        Invoke("DropStaminaPotion", Vector3.right * 25f);
        Invoke("MagnetizeStaminaPotions");
        Invoke("DropStaminaPotion", Vector3.right * 26f);
        Invoke("StepStaminaPotions", .1f, center);
        var snapshot = Capture();
        Assert.That(snapshot[0].position.x, Is.LessThan(24f));
        Assert.That(snapshot[1].position.x, Is.LessThan(25f));
        Assert.That(stamina.CurrentMana, Is.EqualTo(90f));
        Invoke("Restore", snapshot);
        center += Vector3.back * 10f;
        Invoke("StepStaminaPotions", .1f, center);
        Assert.That(Capture()[0].position.z, Is.LessThan(0f));
        for (int frame = 0; frame < 150; frame++)
            Invoke("StepStaminaPotions", 1f / 60f, center);
        Assert.That(stamina.CurrentMana, Is.EqualTo(92f));
        Assert.That(Capture(), Has.Count.EqualTo(1));
        Assert.That(Capture()[0].position.x, Is.EqualTo(26f));
    }

    [Test]
    public void FullStaminaBanksWholeStackAcrossIdleAndRestore()
    {
        stamina.Refill();
        Invoke("DropStaminaPotion", Vector3.right * 4f);
        var stack = Capture();
        var bottle = stack[0];
        bottle.xp = .03f;
        stack[0] = bottle;
        Invoke("Restore", stack);
        MoveThroughPotion();
        MoveThroughPotion();
        Assert.That(Capture(), Is.Empty);
        Spend(.025f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(stamina.MaximumMana));
        var saved = RunStateFields.CaptureComponents(owner);
        stamina.Refill();
        RunStateFields.RestoreComponents(owner, saved, new Dictionary<string, CharacterHealth>());
        typeof(AnimationRunMana).GetMethod("AdvanceMana", Methods).Invoke(stamina, new object[] { 30f, false });
        Spend(1f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(92.75f).Within(.0001f));
    }

    [Test]
    public void MultipleBottlesSaveOnlyOverflowAndRefillClearsIt()
    {
        stamina.Refill();
        Spend(.05f);
        Invoke("DropStaminaPotion", Vector3.zero);
        Invoke("DropStaminaPotion", Vector3.zero);
        MoveThroughPotion();
        Assert.That(Capture(), Is.Empty);
        Assert.That(stamina.CurrentMana, Is.EqualTo(100f));
        Spend(.2f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(99.5f).Within(.0001f));
        Invoke("DropStaminaPotion", Vector3.zero);
        MoveThroughPotion();
        stamina.Refill();
        Spend(.1f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(99f));
    }

    [TestCase(false, StageEnemyVariant.Normal, .05f)]
    [TestCase(false, StageEnemyVariant.Elite, .05f)]
    [TestCase(false, StageEnemyVariant.Challenge, .05f)]
    [TestCase(false, StageEnemyVariant.Miniboss, 0f)]
    [TestCase(false, StageEnemyVariant.PortalBoss, 0f)]
    [TestCase(false, StageEnemyVariant.EliteBoss, 0f)]
    [TestCase(true, StageEnemyVariant.Normal, 0f)]
    public void DropChanceOnlyAppliesToNonBossEnemies(bool boss, StageEnemyVariant variant, float chance)
    {
        var method = typeof(MonsterSpawnZone).GetMethod("StaminaPotionChance", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(method.Invoke(null, new object[] { variant, boss }), Is.EqualTo(chance));
    }

    [Test]
    public void NearbyPotionRestoresOnePercentOfCurrentMaximumOnlyOnceAfterRestore()
    {
        typeof(AnimationRunMana).GetField("maximumMana", Methods).SetValue(stamina, 250f);
        stamina.Refill();
        typeof(AnimationRunMana).GetMethod("AdvanceMana", Methods).Invoke(stamina, new object[] { 10f, true });
        Assert.That(stamina.CurrentMana, Is.EqualTo(150f));
        Invoke("DropStaminaPotion", Vector3.zero);
        var snapshot = Capture();
        Assert.That(snapshot, Has.Count.EqualTo(1));
        Assert.That(snapshot[0].pickupType, Is.EqualTo((byte)PickupType.Stamina));
        Assert.That(snapshot[0].xp, Is.EqualTo(.01f));
        Invoke("Restore", snapshot);
        Invoke("StepStaminaPotions", .6f, Vector3.forward * 3f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(150f));
        MoveThroughPotion();
        Assert.That(stamina.CurrentMana, Is.EqualTo(152.5f).Within(.0001f));
        Assert.That(Capture(), Is.Empty);
        MoveThroughPotion();
        Assert.That(stamina.CurrentMana, Is.EqualTo(152.5f).Within(.0001f));
    }

    [Test]
    public void FullStaminaDoesNotWastePotionAndRecoveryNeverOverfills()
    {
        stamina.Refill();
        Invoke("DropStaminaPotion", Vector3.zero);
        MoveThroughPotion();
        Assert.That(Capture(), Is.Empty);
        Spend(.025f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(stamina.MaximumMana));
        Spend(.1f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(99.75f).Within(.0001f));
    }

    [Test]
    public void PotionRespectsSprintRecoveryThreshold()
    {
        stamina.Refill();
        var advance = typeof(AnimationRunMana).GetMethod("AdvanceMana", Methods);
        advance.Invoke(stamina, new object[] { 10f, true });
        Assert.That(stamina.CanRun, Is.False);
        Invoke("DropStaminaPotion", Vector3.zero);
        MoveThroughPotion();
        Assert.That(stamina.CurrentMana, Is.EqualTo(1f));
        Assert.That(stamina.CanRun, Is.False);
        advance.Invoke(stamina, new object[] { 5.375f, false });
        Assert.That(stamina.CanRun, Is.True);
    }

    [Test]
    public void StaminaBatchUsesOneNonInstancedMeshWithoutRuntimeShaderVariants()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var meshField = typeof(XPGemManager).GetField("staminaPotionMesh", flags);
        var materialField = typeof(XPGemManager).GetField("staminaPotionMaterial", flags);
        try
        {
            Invoke("CreateStaminaBillboards");
            var mesh = (Mesh)meshField.GetValue(pickups);
            var material = (Material)materialField.GetValue(pickups);
            Assert.That(mesh.vertexCount, Is.EqualTo(250 * 4));
            Assert.That(mesh.GetIndexCount(0), Is.EqualTo(250 * 6));
            Assert.That(material.enableInstancing, Is.False);
            Assert.That(material.mainTexture, Is.EqualTo(Resources.Load<Texture2D>("SurvivorStaminaPotion")));
        }
        finally
        {
            Object.DestroyImmediate((Mesh)meshField.GetValue(pickups));
            Object.DestroyImmediate((Material)materialField.GetValue(pickups));
        }
    }

    [Test]
    public void SaturatedWorldStillDropsAtKillAndRetainsExistingRecovery()
    {
        stamina.Refill();
        for (int i = 0; i < 250; ++i)
            Invoke("DropStaminaPotion", Vector3.right * (27f + i * .5f));
        Invoke("Restore", Capture());
        Invoke("DropStaminaPotion", Vector3.zero);
        var snapshot = Capture();
        Assert.That(snapshot, Has.Count.EqualTo(250));
        Assert.That(snapshot.FindAll(p => p.position.x < 1f), Has.Count.EqualTo(1));
        float total = 0;
        foreach (var p in snapshot) total += p.xp;
        Assert.That(total, Is.EqualTo(2.51f).Within(.0001f));
        MoveThroughPotion();
        Spend(1f);
        Assert.That(stamina.CurrentMana, Is.EqualTo(91f).Within(.0001f));
        Assert.That(Capture(), Has.Count.EqualTo(249));
    }

    [Test]
    public void LocalOverflowRespectsLandingAndDoesNotKeepRestartingFall()
    {
        Invoke("DropStaminaPotion", Vector3.zero);
        for (int i = 1; i < 250; ++i)
            Invoke("DropStaminaPotion", Vector3.right * (27f + i * .5f));
        Invoke("StepStaminaPotions", .6f, Vector3.forward * 3f);
        Invoke("DropStaminaPotion", Vector3.right * .2f);
        var snapshot = Capture();
        Assert.That(snapshot, Has.Count.EqualTo(250));
        Assert.That(snapshot[0].falling, Is.False);
        Assert.That(snapshot[0].xp, Is.EqualTo(.02f).Within(.0001f));
        Invoke("DropStaminaPotion", Vector3.up * 5f);
        snapshot = Capture();
        Assert.That(snapshot, Has.Count.EqualTo(250));
        Assert.That(snapshot.FindAll(p => p.position.x < 1 && p.groundY > 4), Has.Count.EqualTo(1));
        Assert.That(snapshot[0].xp, Is.EqualTo(.02f).Within(.0001f));
    }

    [Test]
    public void ArtworkAndBillboardShaderAreAvailable()
    {
        var art = Resources.Load<Texture2D>("SurvivorStaminaPotion");
        var shader = Resources.Load<Shader>("SurvivorStaminaPotionBillboard");
        Assert.That(art, Is.Not.Null);
        Assert.That(art.width, Is.EqualTo(1024));
        Assert.That(art.height, Is.EqualTo(1024));
        Assert.That(shader, Is.Not.Null);
        Assert.That(shader.isSupported, Is.True);
        Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
    }
}
#endif
