using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    [Serializable]
    public sealed class CoinPack
    {
        [Min(1), SerializeField] private int coins = 10;
        [Min(1), SerializeField] private int gemCost = 5;
        [SerializeField] private Sprite icon;

        public int Coins => coins;
        public int GemCost => gemCost;
        public Sprite Icon => icon;
        public bool IsValid => coins > 0 && gemCost > 0 && icon;
        public string DisplayName => string.Format(MiningLocalization.TextKey("KITE_SHOP_COINS_AMOUNT", "{0} COINS"), coins);
        public string Description => string.Format(MiningLocalization.TextKey("KITE_SHOP_EXCHANGE", "Exchange {0} gems for {1} coins."), gemCost, coins);
        public string Price => string.Format(MiningLocalization.TextKey("KITE_SHOP_GEMS", "{0} GEMS"), gemCost);
    }

    public enum MiningShopWheelRewardType
    {
        Money = 0,
        Gems = 1,
        Item = 2
    }

    [Serializable]
    public sealed class MiningShopWheelReward
    {
        [SerializeField] private MiningShopWheelRewardType rewardType;
        [Tooltip("Relative weight. Entries are normalized automatically and do not need to total 100.")]
        [Min(0f), SerializeField] private float weight = 1f;
        [Tooltip("Gold or Gem amount. Ignored for Item rewards.")]
        [Min(0f), SerializeField] private float currencyAmount = 100f;
        [SerializeField] private MiningItemData item;
        [Min(1), SerializeField] private int itemAmount = 1;
        [SerializeField] private string englishName;
        [SerializeField] private string vietnameseName;
        [SerializeField] private Sprite icon;
        [SerializeField] private Color wheelColor = new(0.31f, 0.85f, 1f, 1f);

        public MiningShopWheelRewardType RewardType => rewardType;
        public float Weight => (float)SequentialRarity.Weight(weight);
        [SerializeField] private MiningItemRarity currencyRarity;
        public MiningItemRarity Rarity=>rewardType==MiningShopWheelRewardType.Item&&item?item.Rarity:currencyRarity;
        public float CurrencyAmount => Mathf.Max(0f, currencyAmount);
        public MiningItemData Item => item;
        public int ItemAmount => Mathf.Max(1, itemAmount);
        public Sprite Icon => icon != null ? icon : item != null ? item.InventoryIcon : null;
        public Color WheelColor => wheelColor;
        public bool IsValid => Weight > 0f && (rewardType switch
        {
            MiningShopWheelRewardType.Item => item != null && ItemAmount > 0,
            MiningShopWheelRewardType.Money or MiningShopWheelRewardType.Gems =>
                float.IsFinite(currencyAmount) && currencyAmount > 0f,
            _ => false
        });

        public string GetDisplayName()
        {
            string configured = string.IsNullOrWhiteSpace(englishName) &&
                                string.IsNullOrWhiteSpace(vietnameseName)
                ? string.Empty
                : MiningLocalization.Text(englishName, vietnameseName);
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured;
            }

            return rewardType switch
            {
                MiningShopWheelRewardType.Money => string.Format(
                    MiningLocalization.Text("{0} GOLD"),
                    MiningMoneyFormatter.Format(CurrencyAmount)),
                MiningShopWheelRewardType.Gems => string.Format(
                    MiningLocalization.Text("{0} GEMS"),
                    MiningMoneyFormatter.Format(CurrencyAmount)),
                _ => item != null ? $"{item.DisplayName} x{ItemAmount}" : string.Empty
            };
        }
    }

    /// <summary>Designer-owned products and prices for the Gem shop.</summary>
    [CreateAssetMenu(fileName = "MiningShopData",
        menuName = "Survivor/Game Data/Shop")]
    public sealed class MiningShopData : ScriptableObject
    {
        [Header("Kite • Đổi gem lấy xu")]
        [Tooltip("Thứ tự trên kệ, từ trái sang phải. Mỗi gói cần đủ số xu, giá gem và icon.")]
        [SerializeField] private List<CoinPack> coinPacks = new();

        [Header("Lucky Wheel")]
        public SequentialRaritySettings wheelRarityChances=new();
        [Min(0f), SerializeField] private float singleSpinGemCost = 10f;
        [Range(1, 100), SerializeField] private int multiSpinCount = 10;
        [Min(0f), SerializeField] private float multiSpinGemCost = 100f;
        [Min(0.1f), SerializeField] private float wheelSpinDurationSeconds = 2.4f;
        [Range(1, 12), SerializeField] private int wheelSpinRotations = 6;
        [Tooltip("Weights apply only within each rarity; adding rewards never changes the configured rarity chances.")]
        [SerializeField] private List<MiningShopWheelReward> wheelRewards = new();

        public IReadOnlyList<CoinPack> CoinPacks => coinPacks;

        public float SingleSpinGemCost => Mathf.Max(0f, singleSpinGemCost);
        public int MultiSpinCount => Mathf.Clamp(multiSpinCount, 1, 100);
        public float MultiSpinGemCost => Mathf.Max(0f, multiSpinGemCost);
        public float WheelSpinDurationSeconds => Mathf.Max(0.1f, wheelSpinDurationSeconds);
        public int WheelSpinRotations => Mathf.Clamp(wheelSpinRotations, 1, 12);
        public IReadOnlyList<MiningShopWheelReward> WheelRewards => wheelRewards;

        public bool TryRollWheelReward(out int rewardIndex,out MiningShopWheelReward reward, bool includeMoney = true)
        {
            reward=null;
            if(!SequentialRarity.TryRoll(wheelRewards,wheelRarityChances,r=>r!=null?r.Rarity:MiningItemRarity.Common,r => r != null && r.IsValid && (includeMoney || r.RewardType != MiningShopWheelRewardType.Money) ? r.Weight : 0, out rewardIndex))return false;
            reward=wheelRewards[rewardIndex];return true;
        }
        public float GetWheelRewardDisplayPercent(MiningShopWheelReward reward)=>SequentialRarity.DisplayPercent(wheelRewards,wheelRarityChances,r=>r!=null?r.Rarity:MiningItemRarity.Common,r=>r!=null&&r.IsValid?r.Weight:0,wheelRewards.IndexOf(reward));

        private void OnValidate()
        {
            coinPacks ??= new List<CoinPack>();
            singleSpinGemCost = Mathf.Max(0f, singleSpinGemCost);
            multiSpinCount = Mathf.Clamp(multiSpinCount, 1, 100);
            multiSpinGemCost = Mathf.Max(0f, multiSpinGemCost);
            wheelSpinDurationSeconds = Mathf.Max(0.1f, wheelSpinDurationSeconds);
            wheelSpinRotations = Mathf.Clamp(wheelSpinRotations, 1, 12);
        }
    }
}
