#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

public sealed class NearbyLootTests
{
    private static readonly Type Type = typeof(XPGemManager).Assembly.GetType("MiningSimulator.Ores.PickupManager", true);
    private IDisposable manager;
    private Func<PickupType,float3,float,float,bool,bool> spawn;
    private Func<List<XPGemManager.Gem>> capture;
    private MethodInfo step;
    private object terrain;

    [SetUp]
    public void Setup()
    {
        if (!SystemInfo.supportsIndirectArgumentsBuffer) Assert.Ignore("Native pickup renderer unavailable");
        manager = (IDisposable)Activator.CreateInstance(Type,480,null);
        spawn = (Func<PickupType,float3,float,float,bool,bool>)Type.GetMethod("Spawn")
            .CreateDelegate(typeof(Func<PickupType,float3,float,float,bool,bool>),manager);
        capture = (Func<List<XPGemManager.Gem>>)Type.GetMethod("Capture")
            .CreateDelegate(typeof(Func<List<XPGemManager.Gem>>),manager);
        step = Type.GetMethod("Step");
        terrain = Activator.CreateInstance(step.GetParameters()[8].ParameterType);
    }

    [TearDown] public void Cleanup() => manager?.Dispose();

    private object[] Move(float3 player, float dt = .05f)
    {
        object[] args = { dt, player, 0f, 0f, 0f, 0f, false, null, terrain };
        step.Invoke(manager, args);
        return args;
    }

    [Test]
    public void SameIconAcrossCellBoundaryOnlyAfterThreshold()
    {
        var p = new float3(10.48f,0,0);
        for (int i=0;i<23;i++) spawn(PickupType.XP,p,.1f,0,false);
        Move(default);
        Assert.AreEqual(23,capture().Count);
        spawn(PickupType.XP,p+new float3(.1f,0,0),.1f,0,false);
        Move(default);
        var saved=capture();
        Assert.AreEqual(1,saved.Count);
        Assert.AreEqual(2.4f,saved[0].xp,.00001f);
        Type.GetMethod("Restore").Invoke(manager,new object[]{saved});
        Assert.AreEqual(2.4f,(float)Move(p)[3],.00001f);
        Assert.AreEqual(0f,Move(p)[3]);
    }

    [Test]
    public void SeparateTiersFloorsAndMagnets()
    {
        var p = new float3(-12,0,0);
        for (int i=0;i<24;i++) spawn(PickupType.XP,p,.25f,0,false);
        spawn(PickupType.XP,p,12,0,false);
        spawn(PickupType.XP,p,50,0,false);
        spawn(PickupType.XP,p+new float3(0,2,0),1,2,false);
        spawn(PickupType.XP,p+new float3(1.51f,0,0),1,0,false);
        spawn(PickupType.Gold,p,1,0,false);
        spawn(PickupType.Gold,p,1,0,false);
        spawn(PickupType.Gold,p,8,0,false);
        for(int i=0;i<2;i++){
            spawn(PickupType.Heal,p,.125f,0,false);
            spawn(PickupType.MagnetAll,p,1,0,false);
        }
        Move(default);
        Assert.AreEqual(10,capture().Count);
        var a=Move(p);
        Assert.AreEqual(68f,a[3]);
        Assert.AreEqual(10f,a[4]);
        Assert.AreEqual(.25f,a[5]);
        Assert.AreEqual(true,a[6]);
        Assert.AreEqual(2,capture().Count);
    }

    [Test]
    public void BurstPreservesRewardsAfterBounceSaveAndMagnet()
    {
        var p=new float3(20,1,0);
        for(int i=0;i<3000;i++){
            spawn(PickupType.XP,p,2,0,true);
            spawn(PickupType.Gold,p,3,0,true);
        }
        int initial=capture().Count;
        Move(default,.01f);
        Assert.AreEqual(initial,capture().Count);
        for(int i=0;i<50;i++) Move(default);
        var saved=capture();
        Assert.Less(saved.Count,initial/4);
        Type.GetMethod("Restore").Invoke(manager,new object[]{saved});
        Type.GetMethod("MagnetizeAll").Invoke(manager,null);
        float xp=0,gold=0;
        for(int i=0;i<60;i++){
            var a=Move(default);
            xp+=(float)a[3]; gold+=(float)a[4];
        }
        Assert.AreEqual(6000,xp);
        Assert.AreEqual(9000,gold);
        Assert.IsEmpty(capture());
        TestContext.WriteLine($"6000 drops: {initial} airborne -> {saved.Count} landed. XP={xp}, gold={gold}");
    }
}
#endif
