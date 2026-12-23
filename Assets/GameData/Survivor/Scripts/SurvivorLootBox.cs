using UnityEngine;
using MiningSimulator.Ores;
namespace GameData.Player.Script
{
    [DisallowMultipleComponent]
    public sealed partial class SurvivorLootBox : MonoBehaviour
    {
        public GameObject shinyEffects;
        private float readyAt;
        private GameObject animeStars;
        public bool Shiny{get;private set;}
        public void Configure(SurvivorDailyLoot system,bool shiny){Shiny=shiny;if(shiny&&system.data.shinyVfx&&!animeStars){if(shinyEffects)shinyEffects.SetActive(false);animeStars=Instantiate(system.data.shinyVfx,transform);animeStars.name="Anime star sparkles";animeStars.transform.localPosition=system.data.shinyVfxOffset;animeStars.transform.localScale=Vector3.one*system.data.shinyVfxScale;shinyEffects=animeStars;}readyAt=Time.time+system.data.pickupDelay;if(shinyEffects)shinyEffects.SetActive(shiny);if(shiny){var properties=new MaterialPropertyBlock();foreach(var renderer in GetComponentsInChildren<MeshRenderer>()){if(!renderer.sharedMaterial||!renderer.sharedMaterial.HasProperty("_EmissionColor"))continue;properties.SetColor("_EmissionColor",renderer.sharedMaterial.GetColor("_EmissionColor")*3);renderer.SetPropertyBlock(properties);}}}
        internal bool ChestOpened { get; private set; }

        internal void MarkChestOpened()
        {
            ChestOpened = true;
            gameObject.SetActive(false);
        }

        internal Shipment Shipping;
        internal bool Prepaid => Shipping == Shipment.Delivered;
        internal bool ReadyToOpen => Shipping != Shipment.Reserved && isActiveAndEnabled && !ChestOpened && Time.time >= readyAt;
    }
}
