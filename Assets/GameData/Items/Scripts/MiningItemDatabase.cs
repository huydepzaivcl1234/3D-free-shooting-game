using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiningSimulator.Ores
{
    /// <summary>Drop, pickup, inventory and save tuning shared by all mining items.</summary>
    [CreateAssetMenu(fileName = "MiningItemDatabase", menuName = "Survivor/Game Data/Item Database")]
    public sealed class MiningItemDatabase : ScriptableObject
    {
        public const int InventoryCapacity = 32;

        [SerializeField] private List<MiningItemData> items = new();

        public SequentialRaritySettings rarityChances=new();

        [Header("World Drop")]
        [Min(0f), SerializeField] private float spawnHeight = 0.65f;
        [SerializeField] private Vector2 horizontalImpulseRange = new(0.5f, 1.25f);
        [SerializeField] private Vector2 upwardImpulseRange = new(2.2f, 3.2f);
        [SerializeField] private Vector2 angularSpeedRange = new(80f, 180f);
        [Min(0.01f), SerializeField] private float mass = 0.35f;
        [Min(0f), SerializeField] private float linearDamping = 0.15f;
        [Min(0f), SerializeField] private float angularDamping = 0.4f;
        [Min(0.05f), SerializeField] private float colliderRadius = 0.3f;
        [Range(0, 5), SerializeField] private int bounceCount = 2;
        [Min(0f), SerializeField] private float bounceVelocity = 1.8f;
        [Min(0f), SerializeField] private float autoPickupDelay = 1.6f;
        [Min(1f), SerializeField] private float maximumWorldLifetime = 30f;

        [Header("Persistence")]
        [SerializeField] private string inventorySaveKey = "MiningSimulator.Inventory.v1";

        public IReadOnlyList<MiningItemData> Items => items;
        public float SpawnHeight => spawnHeight;
        public Vector2 HorizontalImpulseRange => horizontalImpulseRange;
        public Vector2 UpwardImpulseRange => upwardImpulseRange;
        public Vector2 AngularSpeedRange => angularSpeedRange;
        public float Mass => mass;
        public float LinearDamping => linearDamping;
        public float AngularDamping => angularDamping;
        public float ColliderRadius => colliderRadius;
        public int BounceCount => bounceCount;
        public float BounceVelocity => bounceVelocity;
        public float AutoPickupDelay => autoPickupDelay;
        public float MaximumWorldLifetime => maximumWorldLifetime;
        public string InventorySaveKey => inventorySaveKey;

        public MiningItemData FindById(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return null;
            }
            foreach (MiningItemData item in items)
            {
                if (item != null && item.ItemId == itemId)
                {
                    return item;
                }
            }
            return null;
        }

        public float ItemSelectionPercent(int index)=>SequentialRarity.DisplayPercent(items,rarityChances,i=>i?i.Rarity:MiningItemRarity.Common,i=>i?i.SelectionWeight:0,index);

        private void OnValidate()
        {
            spawnHeight = Mathf.Max(0f, spawnHeight);
            mass = Mathf.Max(0.01f, mass);
            linearDamping = Mathf.Max(0f, linearDamping);
            angularDamping = Mathf.Max(0f, angularDamping);
            colliderRadius = Mathf.Max(0.05f, colliderRadius);
            bounceCount = Mathf.Clamp(bounceCount, 0, 5);
            bounceVelocity = Mathf.Max(0f, bounceVelocity);
            autoPickupDelay = Mathf.Max(0f, autoPickupDelay);
            maximumWorldLifetime = Mathf.Max(1f, maximumWorldLifetime);
            if (string.IsNullOrWhiteSpace(inventorySaveKey))
            {
                inventorySaveKey = "MiningSimulator.Inventory.v1";
            }
        }
    }
}
