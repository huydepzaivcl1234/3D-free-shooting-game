
#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using System.Runtime.Serialization;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Collections;

public sealed class NativeHordeAuditRegressionTests
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type WorldType => typeof(NativeHordeRuntime).Assembly.GetType("MiningSimulator.Ores.HordeDataWorld", true);
    private static Type BurnType => WorldType.GetNestedType("BurnState", BindingFlags.NonPublic);

    private static object NewBurn() => Activator.CreateInstance(BurnType);
    private static bool Apply(object state, float damage, float interval, float duration) =>
        (bool)BurnType.GetMethod("Apply").Invoke(state, new object[] { damage, interval, duration });
    private static int Advance(object state, float dt) =>
        (int)BurnType.GetMethod("Advance").Invoke(state, new object[] { dt });
    private static float Value(object state, string field) => (float)BurnType.GetField(field).GetValue(state);

    [Test]
    public void WeakerBurnExtendsLifetimeWithoutStealingTickDamageOrSource()
    {
        var burn = NewBurn();
        Assert.That(Apply(burn, 8f, 1f, 1f), Is.True);
        Assert.That(Advance(burn, .25f), Is.Zero);
        Assert.That(Apply(burn, 1f, 1f, 3f), Is.False);
        Assert.That(Value(burn, "damage"), Is.EqualTo(8f));
        Assert.That(Value(burn, "remaining"), Is.EqualTo(3f));
        Assert.That(Advance(burn, .75f), Is.EqualTo(1));
        Assert.That(Advance(burn, 2.25f), Is.EqualTo(2));
        Assert.That(Advance(burn, 1f), Is.Zero);
    }

    [Test]
    public void StrongerBurnTakesOwnershipAndPreservesFractionalProgress()
    {
        var burn = NewBurn();
        Assert.That(Apply(burn, 2f, 2f, 5f), Is.True);
        Assert.That(Advance(burn, 1f), Is.Zero);
        Assert.That(Apply(burn, 4f, 1f, 1f), Is.True);
        Assert.That(Value(burn, "remaining"), Is.EqualTo(4f));
        Assert.That(Value(burn, "elapsed"), Is.EqualTo(.5f));
        Assert.That(Advance(burn, .5f), Is.EqualTo(1));
        Assert.That(Value(burn, "damage"), Is.EqualTo(4f));
    }

    [Test]
    public void CatchUpCountsAllTicksOnlyWithinLifetimeAndFreshBurnStartsAtZero()
    {
        var burn = NewBurn();
        Assert.That(Apply(burn, 2f, 1f, 2.5f), Is.True);
        Assert.That(Advance(burn, 10f), Is.EqualTo(2));
        Assert.That(Advance(burn, 10f), Is.Zero);
        Assert.That(Apply(burn, 1f, 1f, 1f), Is.True);
        Assert.That(Advance(burn, .5f), Is.Zero);
        Assert.That(Advance(burn, .5f), Is.EqualTo(1));
    }

    [Test]
    public void InvalidBurnDoesNotClaimOwnershipOrStartTimer()
    {
        var burn = NewBurn();
        Assert.That(Apply(burn, float.NaN, 1f, 2f), Is.False);
        Assert.That(Apply(burn, 1f, float.PositiveInfinity, 2f), Is.False);
        Assert.That(Apply(burn, 1f, 1f, float.NaN), Is.False);
        Assert.That(Advance(burn, 2f), Is.Zero);
    }

    [Test]
    public void CleanupReleasesRenderScratchOnPartiallyConstructedWorldAndCanRunTwice()
    {
        // Only allocate the affected array, simulating a constructor that failed
        // before setting up the remaining containers. No scene, GPU or profile.
        var world = FormatterServices.GetUninitializedObject(WorldType);
        var scratch = WorldType.GetField("renderScratch", InstanceFields);
        scratch.SetValue(world, Activator.CreateInstance(scratch.FieldType,
            new object[] { 1, Allocator.Persistent, NativeArrayOptions.ClearMemory }));
        var isCreated = scratch.FieldType.GetProperty("IsCreated");
        try
        {
            ((IDisposable)world).Dispose();
            Assert.That((bool)isCreated.GetValue(scratch.GetValue(world)), Is.False);
            Assert.DoesNotThrow(() => ((IDisposable)world).Dispose());
        }
        finally
        {
            var current = scratch.GetValue(world);
            if ((bool)isCreated.GetValue(current)) ((IDisposable)current).Dispose();
        }
    }
}
#endif
