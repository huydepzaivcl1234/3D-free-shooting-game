#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MiningSimulator.Ores;
using NUnit.Framework;
using UnityEngine;

public sealed class GemShopTransactionTests
{
    private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo TestStore = typeof(GameSave).GetField("testStore", BindingFlags.Static | BindingFlags.NonPublic);
    private GameObject owner;
    private PlayerWallet wallet;
    private MiningItemSystem inventory;
    private GemShopPanel panel;
    private MiningShopData shop;
    private MiningItemData rewardItem;
    private object previousStore;
    private string directory, savePath;
    private UnityEngine.Random.State previousRandom;

    [SetUp]
    public void Setup()
    {
        previousRandom = UnityEngine.Random.state;
        previousStore = TestStore.GetValue(null);
        directory = Path.Combine(Path.GetTempPath(), "JustSurvival-WheelTest-" + Guid.NewGuid().ToString("N"));
        savePath = Path.Combine(directory, "profile.json");
        var store = new GameSaveStore(savePath);
        Assert.That(store.Reset(), Is.True, "Isolated profile with no legacy PlayerPrefs import");
        TestStore.SetValue(null, store);

        owner = new GameObject("Isolated wheel and wallet test");
        owner.SetActive(false);
        wallet = owner.AddComponent<PlayerWallet>();
        wallet.SetMoney(100f);
        wallet.SetGems(50f);
        inventory = owner.AddComponent<MiningItemSystem>();
        panel = owner.AddComponent<GemShopPanel>();
        shop = ScriptableObject.CreateInstance<MiningShopData>();
        Set(panel, "data", shop);
        Set(panel, "wallet", wallet);
        Set(panel, "itemSystem", inventory);
    }

    [TearDown]
    public void Cleanup()
    {
        if (owner) UnityEngine.Object.DestroyImmediate(owner);
        if (shop) UnityEngine.Object.DestroyImmediate(shop);
        if (rewardItem) UnityEngine.Object.DestroyImmediate(rewardItem);
        TestStore.SetValue(null, previousStore);
        UnityEngine.Random.state = previousRandom;
        if (Directory.Exists(directory))
        {
            foreach (string path in new[] { savePath, savePath + ".bak", savePath + ".tmp" })
                if (File.Exists(path)) File.Delete(path);
            Directory.Delete(directory);
        }
    }

    [Test]
    public void ExchangeUsesWalletOnlyAndRejectsDuplicateOrInvalidSpend()
    {
        var live = UnityEditor.AssetDatabase.LoadAssetAtPath<MiningShopData>("Assets/GameData/Shop/MiningShopData.asset");
        Set(panel, "data", live);
        Set(panel, "itemSystem", null);
        var buy = typeof(GemShopPanel).GetMethod("BuyProduct", InstancePrivate);
        var pack = live.CoinPacks[0];
        Assert.That(pack.IsValid, Is.True);
        wallet.SetGems(pack.GemCost);
        int events = 0;
        wallet.GemsSpent += _ => { events++; buy.Invoke(panel, new object[] { 0 }); };
        foreach (int i in new[] { -1, live.CoinPacks.Count, 0, 0 }) buy.Invoke(panel, new object[] { i });
        Assert.That(events, Is.EqualTo(1));
        Assert.That(wallet.CurrentMoney, Is.EqualTo(100f + pack.Coins));
        Assert.That(wallet.CurrentGems, Is.Zero);
        Assert.That(GameSave.GetFloat(PlayerWallet.MoneySaveKey, -1), Is.EqualTo(wallet.CurrentMoney));
    }

    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(float.NegativeInfinity)]
    [TestCase(-1f)]
    public void InvalidWalletInputsDoNotChangeEitherBalanceOrSendEvents(float amount)
    {
        int changed = 0, spent = 0;
        wallet.MoneyChanged += _ => changed++;
        wallet.GemsChanged += _ => changed++;
        wallet.MoneySpent += _ => spent++;
        wallet.GemsSpent += _ => spent++;

        wallet.AddMoney(amount); wallet.AddGems(amount);
        wallet.SetMoney(amount); wallet.SetGems(amount);
        Assert.That(wallet.TrySpend(amount), Is.False);
        Assert.That(wallet.TrySpendGems(amount), Is.False);
        Assert.That(wallet.CurrentMoney, Is.EqualTo(100f));
        Assert.That(wallet.CurrentGems, Is.EqualTo(50f));
        Assert.That(changed, Is.Zero);
        Assert.That(spent, Is.Zero);
        AssertSavedGems(50f);
    }

    [Test]
    public void LargeWalletDebitsNeverReportSuccessWithoutChangingBalance()
    {
        wallet.SetMoney(1_000_000_000f);
        wallet.SetGems(1_000_000_000f);
        Assert.That(wallet.TrySpendGems(128f), Is.True);
        Assert.That(wallet.CurrentGems, Is.EqualTo(999_999_872f));
        Assert.That(wallet.TrySpendGems(1f), Is.False);
        Assert.That(wallet.TrySpend(1f), Is.False);
        Assert.That(wallet.CurrentMoney, Is.EqualTo(1_000_000_000f));
        AssertSavedGems(999_999_872f);
    }

    [Test]
    public void InterruptingBeforeTweenKeepsPaidRewardAndCannotChargeOrGrantAgain()
    {
        SetReward(MiningShopWheelRewardType.Gems, 4f);
        RectTransform wheel = new GameObject("Isolated wheel visual", typeof(RectTransform)).GetComponent<RectTransform>();
        wheel.SetParent(owner.transform, false);
        Set(panel, "wheelRoot", wheel);
        int paid = 0;
        wallet.GemsSpent += _ =>
        {
            paid++;
            Call("OnDisable");
            if (paid == 1) panel.SpinOnce(); // Simulate re-entry from a listener during the debit.
        };

        panel.SpinOnce();
        Assert.That(wallet.CurrentGems, Is.EqualTo(44f), "50 - 10 purchase + 4 reward");
        Assert.That(paid, Is.EqualTo(1));
        Call("CompleteCurrentWheelSpin"); // A stale presentation callback should have no economic effect.
        Call("OnDisable");
        Assert.That(wallet.CurrentGems, Is.EqualTo(44f));
        AssertSavedGems(44f);
    }

    [Test]
    public void UnaffordableOrInvalidWheelDoesNotChargeOrGrant()
    {
        SetReward(MiningShopWheelRewardType.Gems, 4f);
        wallet.SetGems(5f);
        panel.SpinOnce();
        AssertSavedGems(5f);

        wallet.SetGems(50f);
        SetReward(MiningShopWheelRewardType.Gems, float.PositiveInfinity);
        panel.SpinOnce();
        Assert.That(wallet.CurrentGems, Is.EqualTo(50f));
        AssertSavedGems(50f);
    }

    [Test]
    public void MultiSpinRefundsTheShareOfEachUndeliverableItemOnce()
    {
        rewardItem = ScriptableObject.CreateInstance<MiningItemData>();
        SetReward(MiningShopWheelRewardType.Item, 0f, rewardItem, int.MaxValue);
        Set(shop, "multiSpinCount", 3);
        Set(shop, "multiSpinGemCost", 30f);
        int paid = 0;
        wallet.GemsSpent += amount => { paid++; Assert.That(amount, Is.EqualTo(30f)); };

        panel.SpinTen();
        Call("OnDisable");
        Call("CompleteCurrentWheelSpin");
        Assert.That(paid, Is.EqualTo(1));
        Assert.That(inventory.GetItemCount(rewardItem), Is.Zero);
        Assert.That((int)typeof(GemShopPanel).GetField("refundedItemRewards", InstancePrivate).GetValue(panel), Is.EqualTo(3));
        Assert.That(wallet.CurrentGems, Is.EqualTo(50f));
        AssertSavedGems(50f);
    }

    private void SetReward(MiningShopWheelRewardType type, float amount, MiningItemData item = null, int itemAmount = 1)
    {
        var reward = new MiningShopWheelReward();
        Set(reward, "rewardType", type);
        Set(reward, "currencyAmount", amount);
        Set(reward, "item", item);
        Set(reward, "itemAmount", itemAmount);
        Set(shop, "wheelRewards", new List<MiningShopWheelReward> { reward });
    }

    private void AssertSavedGems(float expected)
    {
        Assert.That(GameSave.Flush(), Is.True);
        var reloaded = new GameSaveStore(savePath);
        Assert.That(float.Parse(reloaded.Get(GameEconomyData.DefaultGemSaveKey, "-1"),
            System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }

    private void Call(string method) => typeof(GemShopPanel).GetMethod(method, InstancePrivate).Invoke(panel, null);

    private static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, InstancePrivate).SetValue(target, value);
}
#endif
