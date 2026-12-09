using System;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Owns the player's runtime money balance.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWallet : MonoBehaviour
    {
        [Header("Game Data")]
        [SerializeField] private GameEconomyData gameData;

        [Header("Money")]
        [Tooltip("The single authoritative balance. You can change it in the Inspector during Play Mode.")]
        [Min(0f), SerializeField] private float currentMoney = 100f;

        [Header("Gem")]
        [Tooltip("The saved secondary currency. Its earning and spending uses can be added later.")]
        [Min(0f), SerializeField] private float currentGems;

        public float CurrentMoney => currentMoney;
        public float CurrentGems => currentGems;
        public GameEconomyData GameData => gameData;
        internal bool GoldFromQuestsOnly => gameData && gameData.GoldFromQuestsOnly;
        public event Action<float> MoneyChanged;
        internal event Action<float> MoneyEarned;
        public event Action<float> MoneySpent;
        public event Action<float> GemsChanged;
        public event Action<float> GemsSpent;

        private void Awake()
        {
            currentMoney = SafeBalance(GameSave.GetFloat(MoneySaveKey, currentMoney));
            MoneyChanged += PersistMoney;
            currentGems = LoadGems();
            MoneyChanged?.Invoke(currentMoney);
            GemsChanged?.Invoke(currentGems);
        }

        private void OnValidate()
        {
            currentMoney = SafeBalance(currentMoney);
            currentGems = SafeBalance(currentGems);
            if (Application.isPlaying)
            {
                MoneyChanged?.Invoke(currentMoney);
                GemsChanged?.Invoke(currentGems);
            }
        }

        public void AddMoney(float amount)
        {
            if (!float.IsFinite(amount) || amount <= 0f)
            {
                return;
            }

            float previous = currentMoney;
            currentMoney = Mathf.Min(float.MaxValue, currentMoney + amount);
            MoneyChanged?.Invoke(currentMoney);
            if (currentMoney > previous) MoneyEarned?.Invoke(currentMoney - previous);
        }

        public bool TrySpend(float amount)
        {
            if (!TryDebit(currentMoney, amount, out float remaining)) return false;

            currentMoney = remaining;
            MoneyChanged?.Invoke(currentMoney);
            if (amount > 0f)
            {
                MoneySpent?.Invoke(amount);
            }
            return true;
        }

        /// <summary>Theft changes the balance, but is not a purchase/quest MoneySpent event.</summary>
        public float TakeStolenMoney(float requested)
        {
            if (!float.IsFinite(requested) || requested <= 0f) return 0f;
            float taken = Mathf.Min(requested, currentMoney);
            if (taken <= 0f) return 0f;
            currentMoney -= taken;
            MoneyChanged?.Invoke(currentMoney);
            return taken;
        }

        public void SetMoney(float amount)
        {
            if (!IsValidBalance(amount) || currentMoney == amount) return;

            currentMoney = amount;
            MoneyChanged?.Invoke(currentMoney);
        }

        public void ResetMoney()
        {
            if (currentMoney == 0f)
            {
                PersistMoney(0f);
                return;
            }

            SetMoney(0f);
        }

        public void AddGems(float amount)
        {
            if (!float.IsFinite(amount) || amount <= 0f)
            {
                return;
            }

            SetGems(Mathf.Min(float.MaxValue, currentGems + amount));
        }

        public bool TrySpendGems(float amount)
        {
            if (!TryDebit(currentGems, amount, out float remaining)) return false;

            SetGems(remaining);
            if (amount > 0f)
            {
                GemsSpent?.Invoke(amount);
            }
            return true;
        }

        public void SetGems(float amount)
        {
            if (!IsValidBalance(amount) || currentGems == amount) return;

            currentGems = amount;
            SaveGems();
            GemsChanged?.Invoke(currentGems);
        }

        /// <summary>Clears Gem only during a full data reset. A normal Rebirth keeps Gem.</summary>
        public void ResetGems()
        {
            GameSave.DeleteKey(GemSaveKey);
            currentGems = SafeBalance(gameData != null ? gameData.StartingGems : 0f);
            GameSave.Save();
            GemsChanged?.Invoke(currentGems);
        }

        private string GemSaveKey => gameData != null
            ? gameData.GemSaveKey
            : GameEconomyData.DefaultGemSaveKey;

        private float LoadGems()
        {
            float startingAmount = gameData != null ? gameData.StartingGems : 0f;
            return SafeBalance(GameSave.GetFloat(GemSaveKey, startingAmount));
        }

        private static bool IsValidBalance(float amount) => float.IsFinite(amount) && amount >= 0f;

        private static float SafeBalance(float amount) => IsValidBalance(amount) ? amount : 0f;

        private static bool TryDebit(float balance, float amount, out float remaining)
        {
            remaining = balance;
            if (!IsValidBalance(balance) || !IsValidBalance(amount) || amount > balance) return false;
            remaining = balance - amount;
            // A tiny positive price may round away at very large balances; never report a free debit.
            return amount == 0f || remaining < balance;
        }

        private void SaveGems()
        {
            GameSave.SetFloat(GemSaveKey, currentGems);
            GameSave.Save();
        }

        public const string MoneySaveKey = "ChestDefense.Wallet.Money.v1";
        private void PersistMoney(float amount)
        {
            if (!Application.isPlaying) return;
            GameSave.SetFloat(MoneySaveKey, amount);
            GameSave.Save();
        }
        private void OnDisable()
        {
            if (!Application.isPlaying) return;
            PersistMoney(currentMoney);
            SaveGems();
        }
    }
}
