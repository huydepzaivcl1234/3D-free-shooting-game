#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class CombatPresentationTests
{
    private const System.Reflection.BindingFlags Private =
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

    [Test]
    public void DamageDoesNotCreateLabelsOrAnIgniteEffect()
    {
        var victim = new GameObject("Burn and hit target");
        victim.SetActive(false);
        try
        {
            var hp = victim.AddComponent<CharacterHealth>();
            hp.ConfigureSpawnHealth(100);
            hp.ApplyBurn(4f, .25f, 3f);
            hp.DealDamage(5f, CombatDamageType.True, null);
            Assert.That(hp.Health, Is.EqualTo(95f));
            Assert.That(victim.transform.childCount, Is.Zero);
            Assert.IsNull(typeof(CharacterHealth).Assembly.GetType("MiningSimulator.Ores.FloatingDamagePoolManager"));
        }
        finally { Object.DestroyImmediate(victim); }
    }

    [TestCase(100f, 45f)]
    [TestCase(18f, 18f)]
    public void MixedHitAppliesPhysicalAndTrueDamageOnce(float health, float expected)
    {
        var victim = new GameObject("Mixed damage victim");
        victim.SetActive(false);
        try
        {
            var hp = victim.AddComponent<CharacterHealth>();
            typeof(CharacterHealth).GetField("combatOwner", Private).SetValue(hp, victim.AddComponent<MushroomMonster>());
            hp.ConfigureSpawnHealth(health);
            hp.ConfigureDefenses(100f, 100f);
            Assert.That(hp.DealDamageWithTrueBonus(60f, CombatDamageType.Physical, null, 15f), Is.EqualTo(expected));
            Assert.That(hp.Health, Is.EqualTo(health - expected));
        }
        finally { Object.DestroyImmediate(victim); }
    }

    [TestCase(2)]
    [TestCase(12)]
    [TestCase(128)]
    public void SingleTargetOrbVolleyFansAcrossThePlayersSilhouette(int count)
    {
        var muzzle = typeof(GameData.Player.Script.SurvivorAutoCombat).GetMethod("SingleTargetOrbMuzzle",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var center = new Vector3(4f, .9f, 6f);
        var target = center + Vector3.forward * 3f;
        var starts = new HashSet<Vector3>();
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            var start = (Vector3)muzzle.Invoke(null, new object[] { center, target, i, count, 0, .75f, .14f });
            Assert.That(starts.Add(start), Is.True, "No duplicate muzzle within a volley");
            Assert.That(start.y, Is.GreaterThan(center.y), "The arc clears the player instead of firing at foot level");
            minX = Mathf.Min(minX, start.x); maxX = Mathf.Max(maxX, start.x);
            minZ = Mathf.Min(minZ, start.z); maxZ = Mathf.Max(maxZ, start.z);
        }
        Assert.That(minX, Is.LessThan(center.x));
        Assert.That(maxX, Is.GreaterThan(center.x));
        Assert.That(maxZ, Is.EqualTo(center.z).Within(.0001f), "Front row stays in the player's plane");
        if (count > 28) Assert.That(minZ, Is.LessThan(center.z), "Additional bands create room for large volleys");
        else Assert.That(minZ, Is.EqualTo(center.z).Within(.0001f));
        var nextStart = (Vector3)muzzle.Invoke(null, new object[] { center, target, 0, count, 1, .75f, .14f });
        Assert.That(starts.Contains(nextStart), Is.False, "The next volley rotates its muzzle pattern");
    }

    [Test]
    public void PeriodicContextSurvivesNestedDirectDamageAndDoesNotLeak()
    {
        var root = new GameObject("Periodic context test"); root.SetActive(false);
        var health = root.AddComponent<CharacterHealth>(); health.Respawn();
        bool nested = false; var events = new List<bool>();
        System.Action listener = () => { if (!nested) { nested = true; health.DealDamage(1, CombatDamageType.True, null); } };
        System.Action<CharacterHealth, float, GameObject, bool, CombatDamageType> observer = (victim, amount, source, basic, type) => { if (victim == health) events.Add(victim.IsPeriodicDamage); };
        try
        {
            health.Damaged += listener; CharacterHealth.AnyDamaged += observer;
            health.DealPeriodicDamage(2, CombatDamageType.True, null);
            Assert.That(events, Is.EqualTo(new[] { false, true }));
            Assert.That(health.IsPeriodicDamage, Is.False);
            // Respawn initialized the live HP accumulator in this fixture.
            Assert.That(health.Health, Is.EqualTo(97f));
        }
        finally { health.Damaged -= listener; CharacterHealth.AnyDamaged -= observer; Object.DestroyImmediate(root); }
    }
    [Test]
    public void PeriodicContextRestoresWhenObserverThrows()
    {
        var root = new GameObject("Periodic exception test"); root.SetActive(false);
        var health = root.AddComponent<CharacterHealth>(); health.Respawn();
        System.Action listener = () => throw new System.InvalidOperationException("Test listener");
        try
        {
            health.Damaged += listener;
            Assert.Throws<System.InvalidOperationException>(() => health.DealPeriodicDamage(1, CombatDamageType.True, null));
            Assert.That(health.IsPeriodicDamage, Is.False);
        }
        finally { health.Damaged -= listener; Object.DestroyImmediate(root); }
    }
    [Test]
    public void OnlyGunBasicHitsCarryGunContextAndNestedEffectsDoNotInheritIt()
    {
        var target = new GameObject("Gun context target"); target.SetActive(false);
        var source = new GameObject("Gun context source"); source.SetActive(false);
        var health = target.AddComponent<CharacterHealth>(); health.ConfigureSpawnHealth(1000);
        source.AddComponent<GameData.Player.Script.PistolShooting>();
        var values = new List<bool>(); bool nested = false;
        System.Action listener = () =>
        {
            values.Add(health.IsGunShot);
            if (health.IsGunShot && !nested) { nested = true; health.DealDamage(1, CombatDamageType.True, source); values.Add(health.IsGunShot); }
        };
        try
        {
            health.Damaged += listener;
            health.DealDamageWithTrueBonus(1, CombatDamageType.Physical, source, 0, true);
            health.DealPeriodicDamage(1, CombatDamageType.Magic, source);
            health.DealDamageWithTrueBonus(1, CombatDamageType.Physical, null, 0, true);
            Assert.That(values, Is.EqualTo(new[] { true, false, true, false, false }));
            Assert.That(health.IsGunShot, Is.False);
        }
        finally { health.Damaged -= listener; Object.DestroyImmediate(target); Object.DestroyImmediate(source); }
    }
}
#endif
