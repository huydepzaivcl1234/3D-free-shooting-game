#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class FreeSupportChestTests
{
    private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.NonPublic;
    private GameObject owner;
    private XPGemManager gems;

    [SetUp]
    public void SetUp()
    {
        owner = new GameObject("Isolated free support chest test") { hideFlags = HideFlags.HideAndDontSave };
        owner.SetActive(false);
        gems = owner.AddComponent<XPGemManager>();
    }

    [TearDown]
    public void TearDown()
    {
        if (owner) UnityEngine.Object.DestroyImmediate(owner);
    }

    private object Invoke(string method, params object[] args) =>
        typeof(XPGemManager).GetMethod(method, Methods).Invoke(gems, args);

    private List<XPGemManager.Gem> Capture() => (List<XPGemManager.Gem>)Invoke("Capture");

    [Test]
    public void RetainsEachChestBeyondPreviousGpuCapacityThroughRestore()
    {
        const int drops = 70;
        for (int i = 0; i < drops; i++)
            Assert.That(Invoke("DropPickup", PickupType.FreeChest, Vector3.right * i, 1f), Is.EqualTo(true));

        var snapshot = Capture();
        Assert.That(snapshot, Has.Count.EqualTo(drops));
        Invoke("Restore", snapshot);
        var restored = Capture();
        Assert.That(restored, Has.Count.EqualTo(drops));
        for (int i = 0; i < drops; i++)
        {
            Assert.That(restored[i].position, Is.EqualTo(Vector3.right * i));
            Assert.That(restored[i].xp, Is.EqualTo(1f));
        }
    }

    [Test]
    public void LegacyMergedRewardSurvivesDeclineAndCanBeClaimedOnlyOnce()
    {
        Invoke("Restore", new List<XPGemManager.Gem>
        {
            new XPGemManager.Gem
            {
                pickupType = (byte)PickupType.FreeChest, xp = 3f,
                position = Vector3.up * 3f, groundY = .25f, nativeMotion = true, falling = true
            }
        });
        Assert.That(Capture()[0].position.y, Is.EqualTo(.25f));

        int offers = 0;
        Func<int, bool> decline = amount => { offers++; Assert.That(amount, Is.EqualTo(3)); return false; };
        Func<int, bool> accept = amount => { offers++; Assert.That(amount, Is.EqualTo(3)); return true; };
        Assert.That(Invoke("TryConsumeFreeChest", Vector3.right * 10f, decline), Is.EqualTo(false));
        Assert.That(offers, Is.Zero);
        Assert.That(Invoke("TryConsumeFreeChest", Vector3.up * .8f, decline), Is.EqualTo(false));
        Assert.That(Capture(), Has.Count.EqualTo(1));

        Assert.That(Invoke("TryConsumeFreeChest", Vector3.up * .8f, accept), Is.EqualTo(true));
        Assert.That(Capture(), Is.Empty);
        Assert.That(Invoke("TryConsumeFreeChest", Vector3.up * .8f, accept), Is.EqualTo(false));
        Assert.That(offers, Is.EqualTo(2));
    }
}
#endif
