#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class WorldTerraceMovementTests
{
    private const BindingFlags StaticMethod = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags InstanceMember = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type EnvironmentGrid =
        typeof(NativeHordeRuntime).Assembly.GetType("MiningSimulator.Ores.HordeEnvironmentGrid", true);

    [Test]
    public void HordeRampHeightStaysContinuousAcrossCellBoundaries()
    {
        using var samples = new NativeArray<float>(new[] { .125f, .375f, 5f }, Allocator.Temp);
        float3 slope = math.normalize(new float3(-.5f, 1f, 0f));
        using var normals = new NativeArray<float3>(new[] { slope, slope, math.up() }, Allocator.Temp);
        var sample = EnvironmentGrid.GetMethod("HeightOnCell", StaticMethod);
        float Height(float x) => (float)sample.Invoke(null, new object[]
        {
            new float3(x, 0f, .25f), (int)(x * 2f), float2.zero, 3, samples, normals
        });

        for (float x = .1f; x < .99f; x += .037f)
            Assert.That(Height(x), Is.EqualTo(.5f * x).Within(.00001f), "x=" + x);
        Assert.That(Height(.998f), Is.EqualTo(.499f).Within(.00001f));
        Assert.That(Height(1.002f), Is.EqualTo(5f).Within(.00001f), "Real cliff must not become a ramp.");
    }

    [Test]
    public void GroundedMonstersFollowDownhillButDoNotSnapToCliffsOrOutOfAir()
    {
        var follow = EnvironmentGrid.GetMethod("CanFollowRamp", StaticMethod);
        float3 slope = math.normalize(new float3(-.5f, 1f, 0f));
        float3 from = new(.5f, .25f, 0f), to = new(.4f, .25f, 0f);
        bool Follows(float3 position, float finalFloor, float3 finalNormal) =>
            (bool)follow.Invoke(null, new object[] { position, to, .25f, finalFloor, slope, finalNormal });
        Assert.That(Follows(from, .2f, slope), Is.True);
        Assert.That(Follows(from, .22f, math.up()), Is.True, "Ramp to flat join");
        Assert.That(Follows(from, -1f, math.up()), Is.False, "Cliff edge");
        Assert.That(Follows(from + new float3(0f, .15f, 0f), .2f, slope), Is.False, "Airborne");
    }

    [Test]
    public void World1FlattensTerraceTopsForSameSeedButKeepsTerracesAndRamps()
    {
        var settings = AssetDatabase.LoadAssetAtPath<SurvivorIslandSettings>(
            "Assets/GameData/Maps/World1/Survivor Island Settings.asset");
        Assert.That(settings, Is.Not.Null);
        Assert.That(settings.layout.flattenTerraceSurfaces, Is.True);
        var copy = Object.Instantiate(settings);
        var world = new GameObject("World 1 test terrain");
        world.SetActive(false);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader);
        var terrain = world.AddComponent<TerrainGenerator>();
        try
        {
            var type = typeof(TerrainGenerator);
            type.GetField("islandSettings", InstanceMember).SetValue(terrain, copy);
            type.GetField("blockSurfaceMaterial", InstanceMember).SetValue(terrain, material);
            type.GetField("navigation", InstanceMember).SetValue(terrain, world.AddComponent<WorldNavigationGrid>());
            copy.layout.flattenTerraceSurfaces = false;
            const int seed = -589774603;
            terrain.Generate(seed);
            Assert.That(terrain.HasLayout, Is.True);
            var tierField = type.GetField("blockTiers", InstanceMember);
            var slopeField = type.GetField("blockSlopes", InstanceMember);
            var reliefField = type.GetField("blockRelief", InstanceMember);
            var oldTiers = (int[,])tierField.GetValue(terrain);
            var oldSlopes = (int[,])slopeField.GetValue(terrain);
            var oldRelief = (float[,])reliefField.GetValue(terrain);
            bool hadBumps = false;
            foreach (float amount in oldRelief) hadBumps |= amount > .01f;
            Assert.That(hadBumps, Is.True, "Baseline comparable to reported bumps.");

            copy.layout.flattenTerraceSurfaces = true;
            terrain.Generate(seed);
            Assert.That(reliefField.GetValue(terrain), Is.Null);
            var tiers = (int[,])tierField.GetValue(terrain);
            var slopes = (int[,])slopeField.GetValue(terrain);
            CollectionAssert.AreEqual(oldTiers, tiers);
            CollectionAssert.AreEqual(oldSlopes, slopes);
            float size = copy.layout.worldSize / copy.layout.tilesPerSide;
            float tierHeight = copy.layout.maxHeight / (copy.layout.terraceSteps - 1);
            int checkedFlats = 0, checkedRamps = 0;
            for (int z = 0; z < tiers.GetLength(0); z++)
            for (int x = 0; x < tiers.GetLength(1); x++)
            {
                var low = world.transform.position + new Vector3((x + .2f) * size, 0f, (z + .2f) * size);
                var high = world.transform.position + new Vector3((x + .8f) * size, 0f, (z + .8f) * size);
                Assert.That(terrain.TrySample(low, out var a, out var n), Is.True);
                Assert.That(terrain.TrySample(high, out var b, out _), Is.True);
                if (slopes[z, x] < 0)
                {
                    Assert.That(a.y, Is.EqualTo(tiers[z, x] * tierHeight).Within(.001f));
                    Assert.That(b.y, Is.EqualTo(a.y).Within(.001f));
                    checkedFlats++;
                }
                else
                {
                    Assert.That(Mathf.Abs(b.y - a.y), Is.GreaterThan(1f));
                    Assert.That(n.y, Is.LessThan(1f));
                    checkedRamps++;
                }
            }
            Assert.That(checkedFlats, Is.GreaterThan(0));
            Assert.That(checkedRamps, Is.GreaterThan(0));
        }
        finally
        {
            Object.DestroyImmediate(world);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(copy);
        }
    }
}
#endif
