#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Mathematics;

public sealed class HordeRewardBatchTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void CappedMergesPreserveNearestTiesOrderAndCapture(bool paired)
    {
        var type = typeof(NativeHordeRuntime).Assembly.GetType("MiningSimulator.Ores.PickupManager", true);
        using var manager = (IDisposable)Activator.CreateInstance(type, 480, null);
        var spawn = (Func<PickupType,float3,float,float,bool,bool>)type.GetMethod("Spawn").CreateDelegate(
            typeof(Func<PickupType,float3,float,float,bool,bool>), manager);
        var merge = (Func<float3,float,float,bool>)type.GetMethod("TryMergePair", BindingFlags.NonPublic | BindingFlags.Instance)
            .CreateDelegate(typeof(Func<float3,float,float,bool>), manager);
        var capture = (Func<List<XPGemManager.Gem>>)type.GetMethod("Capture").CreateDelegate(typeof(Func<List<XPGemManager.Gem>>), manager);
        var scope = type.GetNestedType("RewardScope", BindingFlags.NonPublic);
        for (int i = 0; i < 250; i++)
        {
            var point = new float3(i * 8, 0, 0);
            Assert.IsTrue(spawn(PickupType.XP, point, 1, 0, false));
            if (i < 200) Assert.IsTrue(spawn(PickupType.Gold, point + new float3(0,0,paired ? 0 : 2), 1, 0, false));
        }
        var initial = capture();
        Assert.AreEqual(450, initial.Count);
        void Drop(int i) => merge(new float3((i % 250) * 8 + 4, 0, 0), .1f + i % 7, .3f + i % 13);
        for (int i = 0; i < 3500; i++) Drop(i);
        var expected = capture();
        type.GetMethod("Restore").Invoke(manager, new object[] { initial });
        using ((IDisposable)Activator.CreateInstance(scope, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { manager }, null))
        {
            for (int i = 0; i < 3500; i++)
            {
                Drop(i);
                if (i == 50) Assert.Greater(capture()[0].xp, 1);
            }
        }
        var actual = capture();
        Assert.AreEqual(expected.Count, actual.Count);
        for (int i = 0; i < actual.Count; i++)
            Assert.AreEqual(expected[i].xp, actual[i].xp, "Different credit at slot " + i);
    }
}
#endif
