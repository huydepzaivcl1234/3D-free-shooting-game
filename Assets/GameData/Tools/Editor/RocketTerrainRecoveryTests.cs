#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using GameData.Player.Script;
using MiningSimulator.Ores;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class RocketTerrainRecoveryTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [TestCase(1f / 60f)]
    [TestCase(1f / 400f)]
    public void TerrainClimbKeepsVerticalProgressBesideHighMapProp(float dt)
    {
        var origin = new Vector3(4096f, 0f, 4096f);
        var owner = new GameObject("Rocket terrain test player");
        owner.SetActive(false);
        var obstacle = new GameObject("Tall map prop", typeof(BoxCollider));
        obstacle.layer = 31;
        obstacle.transform.position = origin + new Vector3(.75f, 3f, .25f);
        obstacle.GetComponent<BoxCollider>().size = new Vector3(1.5f, 6f, 1.5f);
        var settings = ScriptableObject.CreateInstance<RocketWeaponData>();
        var native = owner.AddComponent<NativeHordeRuntime>();
        var stats = owner.AddComponent<PlayerStats>();
        IDisposable system = null;
        try
        {
            var runtimeType = typeof(NativeHordeRuntime);
            var field = runtimeType.GetField("environment", Fields);
            var grid = field.FieldType.GetMethod("Bake", BindingFlags.Static | BindingFlags.NonPublic);
            field.SetValue(native, grid.Invoke(null, new object[]
            {
                new Bounds(origin + Vector3.up * 3f, new Vector3(16f, 12f, 8f)), 1 << obstacle.layer
            }));
            var species = Resources.Load<HordeSpeciesData>("Native Horde Mushroom");
            Assert.That(species, Is.Not.Null);
            var enemiesField = runtimeType.GetField("enemies", Fields);
            var ghostSettings = typeof(MonsterSpawnZone).GetField("DefaultGhostSettings", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            enemiesField.SetValue(native, Activator.CreateInstance(enemiesField.FieldType, species, 16, null, ghostSettings.GetValue(null)));
            var enemy = native.Spawn(origin + new Vector3(5, 0, .25f));
            Assert.That(native.TryHitCenter(enemy, out _), Is.True);

            var type = runtimeType.Assembly.GetType("GameData.Player.Script.HomingRocketSystem", true);
            system = (IDisposable)Activator.CreateInstance(type, settings, stats, owner);
            type.GetField("runtime", Fields).SetValue(system, native);
            type.GetField("ready", Fields).SetValue(system, float.PositiveInfinity);
            type.GetField("live", Fields).SetValue(system, 1);
            var locks = (Array)type.GetField("locks", Fields).GetValue(system);
            var target = Activator.CreateInstance(locks.GetType().GetElementType());
            target.GetType().GetField("handle", Fields).SetValue(target, enemy);
            locks.SetValue(target, 0);

            var flights = type.GetField("flights", Fields).GetValue(system);
            var indexer = flights.GetType().GetProperty("Item");
            var args = new object[] { 0 };
            var shot = indexer.GetValue(flights, args);
            var shotType = shot.GetType();
            var point = (float3)(origin + new Vector3(.25f, 1.1f, .25f));
            shotType.GetField("point", Fields).SetValue(shot, point);
            shotType.GetField("previous", Fields).SetValue(shot, point);
            shotType.GetField("direction", Fields).SetValue(shot, new float3(1f, 0f, 0f));
            shotType.GetField("climbHeight", Fields).SetValue(shot, float.NegativeInfinity);
            shotType.GetField("speed", Fields).SetValue(shot, settings.speed);
            shotType.GetField("turn", Fields).SetValue(shot, settings.turnRate);
            shotType.GetField("radius", Fields).SetValue(shot, settings.impactRadius);
            indexer.SetValue(flights, shot, args);

            var tick = type.GetMethod("Tick");
            var values = new object[] { native, origin, 1f, 1f, dt };
            tick.Invoke(system, values); // Begin recovery where the next position hits the obstacle column.
            var recover = indexer.GetValue(flights, args);
            Assert.That((float)shotType.GetField("climbHeight", Fields).GetValue(recover), Is.GreaterThan(6f));
            Assert.That((float3)shotType.GetField("point", Fields).GetValue(recover), Is.EqualTo(point));
            for (int i = 0; i < 3; i++) tick.Invoke(system, values);
            var moved = (float3)shotType.GetField("point", Fields).GetValue(indexer.GetValue(flights, args));
            Assert.That(moved.y, Is.GreaterThan(point.y + dt * settings.speed));
            Assert.That(moved.x, Is.EqualTo(point.x).Within(.001f));
            Assert.That(moved.z, Is.EqualTo(point.z).Within(.001f));

            float highest = moved.y;
            for (int i = 0; i < Mathf.CeilToInt(.5f / dt) && highest < 6.5f; i++)
            {
                tick.Invoke(system, values);
                var next = (float3)shotType.GetField("point", Fields).GetValue(indexer.GetValue(flights, args));
                highest = Mathf.Max(highest, next.y);
            }
            Assert.That(highest, Is.GreaterThanOrEqualTo(6.5f), "Clears the prop during recovery.");
        }
        finally
        {
            if (system != null) DestroyOwnedGraphics(system.GetType().GetField("effects", Fields).GetValue(system));
            var world = typeof(NativeHordeRuntime).GetField("enemies", Fields).GetValue(native);
            if (world != null)
            {
                var worldType = world.GetType();
                DestroyOwnedGraphics(worldType.GetField("contactWarnings", Fields).GetValue(world));
                var bars = worldType.GetField("healthBars", Fields).GetValue(world);
                if (bars != null)
                {
                    var barsType = bars.GetType();
                    if (barsType.GetField("mesh", Fields).GetValue(bars) is Mesh mesh && mesh)
                        Object.DestroyImmediate(mesh);
                    if (barsType.GetField("material", Fields).GetValue(bars) is Material material && material)
                        Object.DestroyImmediate(material);
                }
            }
            if (world != null && world.GetType().GetField("renderers", Fields).GetValue(world) is Array renderers)
                foreach (var renderer in renderers) DestroyOwnedGraphics(renderer);
            system?.Dispose();
            typeof(NativeHordeRuntime).GetMethod("DisposeRun", Fields).Invoke(native, null);
            Object.DestroyImmediate(obstacle);
            Object.DestroyImmediate(owner);
            Object.DestroyImmediate(settings);
        }
    }

    // Game rendering normally disposes materials/owned meshes with Destroy in Play Mode.
    private static void DestroyOwnedGraphics(object batch)
    {
        if (batch == null) return;
        var type = batch.GetType();
        if (type.GetField("materials", Fields).GetValue(batch) is Material[] materials)
            foreach (var material in materials)
                if (material) Object.DestroyImmediate(material);
        if ((bool)type.GetField("ownMesh", Fields).GetValue(batch) &&
            type.GetField("mesh", Fields).GetValue(batch) is Mesh mesh && mesh)
            Object.DestroyImmediate(mesh);
    }
}
#endif
