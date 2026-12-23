#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class PeriodicDamageHealthTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    [Test]
    public void HealthPresentationKeepsDirectDamageImmediateAndReleasesTicksAtDeadline()
    {
        var type = typeof(CharacterHealth).Assembly.GetType("MiningSimulator.Ores.PeriodicBarDamage", true);
        var bar = Activator.CreateInstance(type);
        void Hit(float amount, double now) => type.GetMethod("Record", All).Invoke(bar, new object[]{amount,now});
        float Display(float hp, double now) => (float)type.GetMethod("Display", All).Invoke(bar,new object[]{hp,100f,now});
        Hit(10,1);
        Hit(20,3.9);
        Assert.That(Display(65,3.999), Is.EqualTo(95));
        Assert.That(Display(65,4), Is.EqualTo(65));
        Hit(3,4);
        Assert.That(Display(62,4), Is.EqualTo(65));
        Assert.That(Display(62,7), Is.EqualTo(62));
    }

    [Test]
    public void PeriodicHpCallbacksAndLethalOverkillRemainSynchronous()
    {
        var victim = new GameObject("Legacy QA");
        victim.SetActive(false);
        try
        {
            var hp = victim.AddComponent<CharacterHealth>();
            typeof(CharacterHealth).GetField("combatOwner", All).SetValue(hp, victim.AddComponent<MushroomMonster>());
            hp.ConfigureSpawnHealth(11);
            hp.ConfigureDefenses(0, 0);
            int hits = 0, died = 0;
            hp.Damaged += () => hits++;
            hp.Died += () => died++;
            Assert.That(hp.DealPeriodicDamage(2f, CombatDamageType.Magic, null), Is.EqualTo(2f));
            Assert.That(hp.Health, Is.EqualTo(9f));
            Assert.That(hits, Is.EqualTo(1));
            Assert.That(hp.DealDamage(4f), Is.EqualTo(4f));
            Assert.That(hp.DealPeriodicDamage(123f, CombatDamageType.True, null), Is.EqualTo(5f));
            Assert.That(hits, Is.EqualTo(3));
            Assert.That(died, Is.EqualTo(1));
            Assert.That(hp.Health, Is.EqualTo(0f));
        }
        finally { UnityEngine.Object.DestroyImmediate(victim); }
    }
}
#endif
