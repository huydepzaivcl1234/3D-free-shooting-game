using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal static partial class StoneSettings
    {
        private static readonly Sprite Catalog = Load("CatalogWall");
        private static readonly Sprite Details = Load("DetailWall");
        private static readonly Sprite Market = Load("ShopWall");
        private static readonly Sprite Tablet = Load("MenuTablet");
        private static readonly Sprite Primary = Load("MenuStart");

        internal static void StylePage(CanvasGroup page, Button primary, Button daily = null, Button weekly = null)
        {
            if (!page) return;
            foreach (var image in page.GetComponentsInChildren<Image>(true))
            {
                switch (image.name)
                {
                    case "Skin catalog": Trim(image, Finish.Velvet); break;
                    case "Mission list": Surface(image, Catalog); break;
                    case "Skin details": Trim(image, Finish.Velvet); break;
                    case "Unlock dialog":
                    case "Quest details": Surface(image, Details); break;
                    case "Portrait slot": image.color=Color.clear; break;
                    case "Progress track": Surface(image, Track); break;
                    case "Progress fill": image.color = Selected; break;
                    case "Teal outline":
                    case "Selected row outline":
                    case "Divider": image.color = Gold; break;
                    case "Top bevel":
                    case "Bottom bevel": image.enabled = false; break;
                }
            }
            foreach (var button in page.GetComponentsInChildren<Button>(true))
            {
                StyleButton(button, punch: false);
                if (button.targetGraphic is not Image face) continue;
                if (button == primary)
                {
                    Trim(face, Finish.Brass);
                    foreach (var label in button.GetComponentsInChildren<TMP_Text>(true)) label.color = Ink;
                }
                else if (button == daily || button == weekly)
                {
                    var colors = button.colors;
                    colors.disabledColor = Selected;
                    button.colors = colors;
                }
                else if (face.rectTransform.rect.width < 1.6f * face.rectTransform.rect.height)
                    Trim(face, Finish.Patch);
            }
        }

        internal static void StyleShop(RectTransform root)
        {
            var shop = root ? root.Find("Shop Card") : null;
            if (!shop || shop.GetComponent<Image>()?.sprite == Market) return;
            Surface(shop.GetComponent<Image>(), Market);
            foreach (var image in shop.GetComponentsInChildren<Image>(true))
            {
                switch (image.name)
                {
                    case "Header": Surface(image, Stone); break;
                    case "ShopStyledWheelBackground":
                    case "ShopStyledGemBalance":
                    case "Viewport":
                    case "SVG Item Icon Frame": Surface(image, Track); break;
                    case "Wheel Result Panel": Surface(image, Details); break;
                    default:
                        if (image.transform.parent.name == "Product Content") Surface(image, Stone);
                        break;
                }
            }
            foreach (var button in shop.GetComponentsInChildren<Button>(true))
            {
                StyleButton(button);
                if (button.name.Contains("Spin") || button.name.Contains("Buy"))
                    Surface(button.targetGraphic as Image, Primary);
            }
            foreach (var label in shop.GetComponentsInChildren<TMP_Text>(true))
                if (label.color.grayscale < .7f) label.color = label.fontSize >= 30 ? Gold : Ink;
        }
    }
}
