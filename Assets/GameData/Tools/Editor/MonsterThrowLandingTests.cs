#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class MonsterThrowLandingTests
{
    private static readonly Vector3 Origin = new(4012f, 100f, 4012f);
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Type Landing = typeof(CharacterHealth).Assembly.GetType("MiningSimulator.Ores.MonsterThrowLanding", true);
    private GameObject floor, actor, obstacle;
    private CharacterHealth player;

    [SetUp]
    public void Prepare()
    {
        floor = new GameObject("Isolated throw floor") { layer = LayerMask.NameToLayer("Ground") };
        floor.transform.position = Origin - Vector3.up * .5f;
        floor.AddComponent<BoxCollider>().size = new Vector3(4f, 1f, 4f);
        actor = new GameObject("Isolated throw target");
        actor.transform.position = Origin;
        var capsule = actor.AddComponent<CapsuleCollider>();
        capsule.radius = .35f;
        capsule.height = 1.8f;
        capsule.center = Vector3.up * .9f;
        player = actor.AddComponent<CharacterHealth>();
        player.ConfigureSpawnHealth(100);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void Cleanup()
    {
        if (obstacle) Object.DestroyImmediate(obstacle);
        if (actor) Object.DestroyImmediate(actor);
        if (floor) Object.DestroyImmediate(floor);
    }

    private object Lock()
    {
        object[] args = { player, null };
        Assert.That(Landing.GetMethod("TryLock", Any).Invoke(null, args), Is.True);
        return args[1];
    }

    private bool Contains(object landing) => (bool)Landing.GetMethod("Contains", Any).Invoke(landing, new object[]{player});

    [TestCase(0f, 0f, true)]
    [TestCase(.80f, 0f, true)]
    [TestCase(.90f, 0f, false)]
    [TestCase(.30f, .80f, false)]
    [TestCase(.30f, -1f, false)]
    public void ImpactMatchesLockedFootprint(float strafe, float jump, bool expected)
    {
        var landing = Lock();
        actor.transform.position += new Vector3(strafe, jump, 0);
        Physics.SyncTransforms();
        Assert.That((Vector3)Landing.GetField("Center", Any).GetValue(landing), Is.EqualTo(Origin));
        Assert.That(Contains(landing), Is.EqualTo(expected));
    }

    [Test]
    public void MissingGroundDoesNotCreateAnUnmarkedAttack()
    {
        actor.transform.position += Vector3.right * 8f;
        Physics.SyncTransforms();
        Assert.That(Landing.GetMethod("TryLock", Any).Invoke(null, new object[]{player, null}), Is.False);
    }

    [Test]
    public void WallStopsFlightAndSeparatesBlastFromPlayer()
    {
        var landing = Lock();
        obstacle = new GameObject("Isolated throw wall") { layer = LayerMask.NameToLayer("Wall") };
        obstacle.transform.position = Origin + new Vector3(.3f, .6f, 0);
        obstacle.AddComponent<BoxCollider>().size = new Vector3(.10f, 1.2f, 1f);
        actor.transform.position += Vector3.right * .6f;
        Physics.SyncTransforms();
        Assert.That(Landing.GetMethod("Blocked", Any).Invoke(null, new object[]
        {
            Origin + new Vector3(1f, .4f, 0f), Origin + new Vector3(0f, .12f, 0f)
        }), Is.True);
        Assert.That(Contains(landing), Is.False);
    }

    [Test]
    public void LandingUsesTheWalkableSlopeNotTheActorsHead()
    {
        floor.transform.rotation = Quaternion.Euler(0, 0, 22f);
        floor.transform.position = Origin - floor.transform.up * .5f;
        Physics.SyncTransforms();
        var landing = Lock();
        var normal = (Vector3)Landing.GetField("Normal", Any).GetValue(landing);
        Assert.That(Vector3.Dot(normal, floor.transform.up), Is.GreaterThan(.999f));
        actor.transform.position += floor.transform.right * .8f;
        Physics.SyncTransforms();
        Assert.That(Contains(landing), Is.True);
    }
}
#endif
