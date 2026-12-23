#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using GameData.Player.Script;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class AbilityDraftRerollTests
{
    private static SurvivorUpgradeData AuthoredDeck() =>
        AssetDatabase.LoadAssetAtPath<SurvivorUpgradeData>("Assets/GameData/Survivor/SurvivorUpgradeData.asset");

    [TestCase(true)]
    [TestCase(false)]
    public void WeaponAndBlessingRerollAvoidsLastSetWhenThreeNewOffersAreAvailable(bool includeBlessings)
    {
        const BindingFlags instanceField = BindingFlags.Instance | BindingFlags.NonPublic;
        var authored = AssetDatabase.LoadAssetAtPath<SurvivorCombatData>("Assets/GameData/Survivor/SurvivorCombat.asset");
        Assert.That(authored, Is.Not.Null);
        var combat = Object.Instantiate(authored);
        var host = new GameObject(nameof(AbilityDraftRerollTests));
        var originalRandom = Random.state;
        try
        {
            host.SetActive(false);
            if (!includeBlessings) combat.blessings = null;
            var player = host.AddComponent<PlayerStats>();
            typeof(PlayerStats).GetField("coreData", instanceField).SetValue(player, combat);
            var cards = host.AddComponent<MiningCardSystem>();
            typeof(MiningCardSystem).GetField("player", instanceField).SetValue(cards, player);
            var roll = typeof(MiningCardSystem).GetMethod("RollOrbDraft", instanceField);
            var offers = (List<SurvivorUpgradeData.Offer>)typeof(MiningCardSystem)
                .GetField("orbOffers", instanceField).GetValue(cards);
            roll.Invoke(cards, new object[] { false });
            var previous = offers.Select(offer => offer.item).ToArray();
            Assert.That(previous.Distinct().Count(), Is.EqualTo(3));

            roll.Invoke(cards, new object[] { true });
            Assert.That(offers.Select(offer => offer.item).Distinct().Count(), Is.EqualTo(3));
            Assert.That(offers.Any(offer => previous.Contains(offer.item)), Is.EqualTo(!includeBlessings));
        }
        finally
        {
            Random.state = originalRandom;
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(combat);
        }
    }

    [Test]
    public void EverySetStaysFullAcrossAllThreeRerollsAndMayRepeatPreviousOffers()
    {
        var deck = AuthoredDeck();
        Assert.That(deck, Is.Not.Null);
        bool repeated = false;
        var originalRandom = Random.state;
        try
        {
            for (int seed = 0; seed < 256; seed++)
            {
                Random.InitState(seed);
                var previous = deck.Roll(null);
                Assert.That(previous.Select(o => o.id).Distinct().Count(), Is.EqualTo(3));
                for (int reroll = 1; reroll <= 3; reroll++)
                {
                    var next = deck.Roll(null);
                    Assert.That(next.Count, Is.EqualTo(3), $"Seed {seed}, reroll {reroll}");
                    Assert.That(next.Select(o => o.id).Distinct().Count(), Is.EqualTo(3));
                    repeated |= next.Any(n => previous.Any(p => p.id == n.id));
                    previous = next;
                }
            }
            Assert.That(repeated, Is.True);
        }
        finally { Random.state = originalRandom; }
    }

    [Test]
    public void GoldenMultiplierStillDealsThreeLegendaryAbilities()
    {
        var deck = AuthoredDeck();
        Assert.That(deck, Is.Not.Null);
        var originalRandom = Random.state;
        try
        {
            Random.InitState(0);
            var offers = deck.Roll(null, rarityMultiplier: 1000f);
            Assert.That(offers.Count, Is.EqualTo(3));
            Assert.That(offers.All(o => o.rarity == 4), Is.True);
        }
        finally { Random.state = originalRandom; }
    }
}
#endif
