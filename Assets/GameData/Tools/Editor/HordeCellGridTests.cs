#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

public sealed class HordeCellGridTests
{
    [Test]
    public void WrappedNegativeCellsKeepExactKeysAndRotatedOrderAfterRebuild()
    {
        const BindingFlags lookup = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = typeof(NativeHordeRuntime).Assembly.GetType("MiningSimulator.Ores.HordeCellGrid", true);
        using var grid = (IDisposable)Activator.CreateInstance(type, lookup, null, new object[] { 5, Allocator.Temp }, null);
        var add = type.GetMethod("Add", lookup);
        var first = type.GetMethod("TryGetFirstValue", lookup);
        var next = type.GetMethod("TryGetNextValue", lookup);
        var key = new int2(-1, -3);
        int[] Read(int2 cell)
        {
            var found = new System.Collections.Generic.List<int>();
            var args = new object[] { cell, 0, null };
            if ((bool)first.Invoke(grid, args))
            {
                found.Add((int)args[1]);
                var more = new object[] { 0, args[2] };
                while ((bool)next.Invoke(grid, more))
                    found.Add((int)more[0]);
            }
            return found.ToArray();
        }
        add.Invoke(grid, new object[] { key, 3 });
        add.Invoke(grid, new object[] { key + new int2(128, 0), 4 });
        add.Invoke(grid, new object[] { key, 0 });
        add.Invoke(grid, new object[] { key + new int2(0, -128), 1 });
        add.Invoke(grid, new object[] { key, 2 });
        CollectionAssert.AreEqual(new[] { 2, 0, 3 }, Read(key));
        CollectionAssert.AreEqual(new[] { 4 }, Read(key + new int2(128, 0)));
        CollectionAssert.AreEqual(new[] { 1 }, Read(key + new int2(0, -128)));
        Assert.IsEmpty(Read(key + 128));
        type.GetMethod("Clear", lookup).Invoke(grid, null);
        Assert.IsEmpty(Read(key));
        add.Invoke(grid, new object[] { key, 0 });
        CollectionAssert.AreEqual(new[] { 0 }, Read(key));
    }
}
#endif
