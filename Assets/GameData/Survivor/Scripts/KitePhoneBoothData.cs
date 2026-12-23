using UnityEngine;

namespace GameData.Player.Script
{
    [CreateAssetMenu(menuName = "Just Survival/Kite Phone Booth")]
    public sealed class KitePhoneBoothData : ScriptableObject
    {
        [Header("Island")]
        public GameObject boothPrefab;
        [Range(0, 32)] public int boothsPerMap = 5;
        [Min(1.5f)] public float interactionRange = 3f;
        [Header("Shared price per run (gold, excluding orders)")]
        [Min(0)] public int startingPrice = 5;
        [Min(0)] public int priceStep = 10;
        [Header("Telephone")]
        [Min(.25f)] public float callDuration = 3f;
        public AudioClip ringback;
        public AudioClip declined;

        public int PriceAt(int completedCalls) =>
            (int)System.Math.Min(int.MaxValue, Mathf.Max(0, startingPrice) +
                (long)Mathf.Max(0, completedCalls) * Mathf.Max(0, priceStep));
    }
}
