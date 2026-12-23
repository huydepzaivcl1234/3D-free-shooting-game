#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using GameData.Player.Script;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class SupportRewardReelTests
{
    [TestCase(0, 15f)]
    [TestCase(1, 15.26f)]
    [TestCase(4, 16.08f)]
    [TestCase(5, 16.48f)]
    [TestCase(9, 18.19f)]
    [TestCase(24, 26.35f)]
    public void PaidChestPriceUsesAuthoredRatesAndRaisesAfterFifthChest(int previousPurchases, float expected)
    {
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<SurvivorLootData>(
            "Assets/GameData/Survivor/LootBox/DailyLoot.asset");
        Assert.That(data, Is.Not.Null);
        var pricing = typeof(SurvivorDailyLoot).GetMethod("PaidChestGoldPrice",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That((float)pricing.Invoke(null, new object[] { data, previousPurchases }),
            Is.EqualTo(expected).Within(.001f));
    }

    [Test]
    public void EliteChestChanceIsNotOverriddenForTheFirstElite()
    {
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<MonsterSpawnSettings>(
            "Assets/GameData/Spawning/MonsterSpawnSettings.asset");
        Assert.That(data, Is.Not.Null);
        Assert.That(data.eliteFreeChestDropChance, Is.EqualTo(.5f));
        Assert.That(data.firstEliteFreeChestGuaranteed, Is.False);
    }

    [Test]
    public void ChestIconStartsFreeRollWithoutAnOpenOrRollingButton()
    {
        var root = new GameObject("Isolated Support chest", typeof(RectTransform), typeof(Canvas));
        root.SetActive(false);
        try
        {
            var modal = root.AddComponent<SurvivorChestRewardPanel>();
            var loot = root.AddComponent<SurvivorDailyLoot>();
            loot.data = UnityEditor.AssetDatabase.LoadAssetAtPath<SurvivorLootData>(
                "Assets/GameData/Survivor/LootBox/DailyLoot.asset");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = modal.GetType();
            void Call(string name) => type.GetMethod(name, flags).Invoke(modal, null);
            T Field<T>(string name) where T : class => (T)type.GetField(name, flags).GetValue(modal);
            var offer = PlayerSupportUpgrades.Definitions[0];
            var progress = loot.GetType().GetField("progress", flags).GetValue(loot);

            Call("Build");
            type.GetField("loot", flags).SetValue(modal, loot);
            type.GetField("box", flags).SetValue(modal, root.AddComponent<SurvivorLootBox>());
            Call("RefreshText");
            var chest = Field<Button>("chestButton");
            var action = Field<Button>("action");
            var price = Field<TMPro.TMP_Text>("price");
            Assert.That(chest.interactable, Is.False, "A paid chest without sufficient gold cannot roll.");
            Assert.That(action.gameObject.activeSelf, Is.False);
            Assert.That(price.text, Is.Not.Empty);

            type.GetField("box", flags).SetValue(modal, null);
            progress.GetType().GetField("pendingSupportReward").SetValue(progress, (int)offer.Id + 1);
            Call("RefreshText");
            Assert.That(chest.interactable, Is.True);
            Assert.That(action.gameObject.activeSelf, Is.False);
            Assert.That(price.text, Is.Empty);

            chest.onClick.Invoke();
            Assert.That((bool)type.GetField("rolling", flags).GetValue(modal), Is.True);
            Assert.That(chest.gameObject.activeSelf, Is.False);
            Assert.That(action.gameObject.activeSelf, Is.False);
            Assert.That(Field<TMPro.TMP_Text>("heading").text, Is.Empty);

            type.GetField("elapsed", flags).SetValue(modal, 2f);
            Call("TickRoll"); // Reserve the final icon's landing beat.
            type.GetField("elapsed", flags).SetValue(modal, 2f);
            Call("TickRoll");
            Assert.That(action.gameObject.activeSelf, Is.True, "Take returns only after the roll.");
            Assert.That(action.interactable, Is.False, "Take still waits for the reveal.");
            Assert.That(Field<Button>("banish").gameObject.activeSelf, Is.True);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [TestCase(SupportUpgradeRarity.Common)]
    [TestCase(SupportUpgradeRarity.Rare)]
    [TestCase(SupportUpgradeRarity.Epic)]
    [TestCase(SupportUpgradeRarity.Legendary)]
    public void TintAndGlowKeepCyclingUntilTheyLandOnTheAwardedIcon(SupportUpgradeRarity rarity)
    {
        var root = new GameObject("Isolated support reward reel", typeof(RectTransform), typeof(Canvas));
        try
        {
            var modal = new GameObject("Modal");
            modal.transform.SetParent(root.transform, false);
            modal.SetActive(false);
            var panel = modal.AddComponent<SurvivorChestRewardPanel>();
            Image MakeImage(string name)
            {
                var child = new GameObject(name, typeof(RectTransform), typeof(Image));
                child.transform.SetParent(modal.transform, false);
                return child.GetComponent<Image>();
            }

            var icon = MakeImage("Reel icon");
            var expected = Array.Find(PlayerSupportUpgrades.Definitions, d => d.Rarity == rarity && d.Icon);
            Assert.That(expected, Is.Not.Null);
            var tint = rarity switch
            {
                SupportUpgradeRarity.Rare => new Color32(101, 199, 255, 255),
                SupportUpgradeRarity.Epic => new Color32(223, 132, 255, 255),
                SupportUpgradeRarity.Legendary => new Color32(255, 192, 77, 255),
                _ => new Color32(193, 203, 213, 255)
            };

            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(SurvivorChestRewardPanel);
            void Set(string name, object value) => type.GetField(name, Flags).SetValue(panel, value);
            var paint = type.GetMethod("PaintReel", Flags);
            void Paint(float position, float elapsed)
            {
                Set("elapsed", elapsed);
                paint.Invoke(panel, new object[] { position });
            }

            var fx = root.AddComponent<DraftRevealAnimator>();
            var fxType = typeof(DraftRevealAnimator);
            fxType.GetMethod("InitializeSingleChest", Flags).Invoke(fx, new object[] { root.transform, null });
            var halo = (RawImage)fxType.GetField("halo", Flags).GetValue(fx);
            Set("openingFx", fx);
            Set("reward", expected);
            Set("rewardIndex", (int)expected.Id);
            Set("lastReelStep", -1);
            Color CurrentTint() => (Color)type.GetField("reelTint", Flags).GetValue(panel);
            Set("reelIcon", icon);
            var lastStep = (int)type.GetField("ReelSteps", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();

            Paint(0f, 0f);
            fxType.GetMethod("PlaySingleChest", Flags).Invoke(fx, new object[] { RarityTier.Common, CurrentTint() });
            var first = (Color32)halo.color;
            first.a = 255;
            Assert.That(first, Is.EqualTo((Color32)CurrentTint()));
            var previewColors = new HashSet<Color32>();
            for (int i = 0; i < 10; i++)
            {
                Paint(lastStep - 1, .08f + i * .115f); // Keep the same decoy during slowdown.
                previewColors.Add(CurrentTint());
                var rgb = (Color32)halo.color;
                rgb.a = 255;
                Assert.That(rgb, Is.EqualTo((Color32)CurrentTint()));
            }
            Assert.That(previewColors.Count, Is.GreaterThan(3));
            Assert.That(icon.sprite, Is.Not.SameAs(expected.Icon));

            Paint(lastStep, 1.21f);
            Assert.That(icon.sprite, Is.SameAs(expected.Icon));
            Assert.That((Color32)CurrentTint(), Is.EqualTo(tint));
            var locked = (Color32)halo.color;
            locked.a = 255;
            Assert.That(locked, Is.EqualTo(tint));
            Paint(lastStep, 1.43f);
            Assert.That((Color32)CurrentTint(), Is.EqualTo(tint));
            Assert.That(icon.sprite, Is.SameAs(expected.Icon));
        }
        finally { Object.DestroyImmediate(root); }
    }
}
#endif
