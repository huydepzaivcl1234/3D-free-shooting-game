#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class ShrineRingAndPotMagnetTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic;

    [TestCase("SurvivorChallengeShrine")]
    [TestCase("SurvivorBossCurseShrine")]
    public void ShrineCueImportsAsOnePositionalChannel(string resource)
    {
        var clip = Resources.Load<AudioClip>(resource);
        Assert.That(clip, Is.Not.Null);
        Assert.That(clip.channels, Is.EqualTo(1));
        Assert.That(clip.length, Is.GreaterThan(.3f));
    }

    [TestCase(true, 4.20f, 1f, 4.20f)]
    [TestCase(true, 4.20f, 0f, 4f)]
    [TestCase(true, 16f, 1f, 4f)]
    [TestCase(true, -3f, 1f, 4f)]
    [TestCase(false, 0f, 1f, 4f)]
    public void ShrineRingFollowsTheLocalFloorOnly(bool sampled, float y, float up, float expected)
    {
        var method = typeof(SupportUpgradePillar).GetMethod("ResolveGroundRingHeight", BindingFlags.Static | Hidden);
        Assert.That((float)method.Invoke(null, new object[] { 4f, sampled, y, up }), Is.EqualTo(expected).Within(.001f));
    }

    [Test]
    public void PickedMagnetPullsDistantNativeXpButNotGold()
    {
        if (!SystemInfo.supportsIndirectArgumentsBuffer) Assert.Ignore("Native pickup renderer unavailable.");
        var type = typeof(XPGemManager).Assembly.GetType("MiningSimulator.Ores.PickupManager", true);
        using var pickups = (IDisposable)Activator.CreateInstance(type, 16, null);
        var spawn = type.GetMethod("Spawn");
        var step = type.GetMethod("Step");
        var capture = type.GetMethod("Capture");
        var player = new Unity.Mathematics.float3(0f, .8f, 0f);
        var distant = new Unity.Mathematics.float3(35f, .8f, 0f);
        var terrain = Activator.CreateInstance(step.GetParameters()[8].ParameterType);
        Assert.That(spawn.Invoke(pickups, new object[] { PickupType.XP, distant, 3f, .8f, false }), Is.True);
        Assert.That(spawn.Invoke(pickups, new object[] { PickupType.Gold, distant, 1f, .8f, false }), Is.True);
        Assert.That(spawn.Invoke(pickups, new object[] { PickupType.MagnetAll, player, 1f, .8f, false }), Is.True);
        object[] args = { .05f, player, 5.5f, 0f, 0f, 0f, false, null, terrain };
        step.Invoke(pickups, args);
        Assert.That(args[6], Is.True);
        var after = (List<XPGemManager.Gem>)capture.Invoke(pickups, null);
        Assert.That(after, Has.Count.EqualTo(2));
        Assert.That(after.Find(g => g.pickupType == (byte)PickupType.XP).magnetized, Is.True);
        Assert.That(after.Find(g => g.pickupType == (byte)PickupType.Gold).magnetized, Is.False);
        for (int i = 0; i < 90; i++)
        {
            args[0] = .05f;
            step.Invoke(pickups, args);
            if ((float)args[3] > 0f)
            {
                Assert.That(args[3], Is.EqualTo(3f));
                Assert.That(args[4], Is.EqualTo(0f));
                return;
            }
        }
        Assert.Fail("The distant XP never reached the player.");
    }


    [Test]
    public void MagnetWakesFallingCpuXpImmediately()
    {
        var owner = new GameObject("isolated XP");
        owner.SetActive(false);
        try
        {
            var manager = owner.AddComponent<XPGemManager>();
            var type = typeof(XPGemManager);
            var gems = (XPGemManager.Gem[])type.GetField("gems", BindingFlags.Instance | Hidden).GetValue(manager);
            gems[0] = new XPGemManager.Gem { xp = 3f, position = new Vector3(60f, 10f, 0f), falling = true };
            type.GetField("count", BindingFlags.Instance | Hidden).SetValue(manager, 1);
            manager.MagnetizeAllGems();
            var result = (List<XPGemManager.Gem>)type.GetMethod("Capture", BindingFlags.Instance | Hidden).Invoke(manager, null);
            Assert.That(result[0].falling, Is.False);
            Assert.That(result[0].pullSpeed, Is.GreaterThan(0f));
            Assert.That(result[0].xp, Is.EqualTo(3f));
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }
}
#endif
