using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal static partial class StoneSettings
    {
        internal static void Inset(Image image)
        {
            Surface(image, Track);
            image.color = new Color32(255, 255, 255, 232);
        }

        internal static void HudStone(Image image)
        {
            Surface(image, Stone);
            image.color = new Color32(124, 139, 143, 255);
        }

        internal static Material CreateHudOutline(Material source)
        {
            var material = new Material(source);
            material.EnableKeyword("OUTLINE_ON");
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, .22f);
            material.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(9, 12, 20, 255));
            return material;
        }

        internal static void StyleCombatBar(Image xp, TMP_Text level, TMP_Text timer, TMP_Text stage, TMP_Text enemies, TMP_Text gold)
        {
            var track = xp.transform.parent.GetComponent<Image>();
            Inset(track);
            xp.rectTransform.offsetMin = new Vector2(3, 3);
            xp.rectTransform.offsetMax = new Vector2(-3, -3);
            xp.color = Selected;

            var badge = (RectTransform)level.transform.parent;
            badge.anchoredPosition = new Vector2(-18, -21);
            badge.sizeDelta = new Vector2(146, 42);
            badge.GetComponent<Image>().enabled = false;
            level.alignment = TextAlignmentOptions.Center;
            level.color = Gold;

            timer.rectTransform.anchoredPosition = new Vector2(0, -22);
            timer.color = Ink;

            var counters = (RectTransform)stage.transform.parent;
            counters.anchoredPosition = new Vector2(0, -77);
            counters.sizeDelta = new Vector2(530, 36);
            counters.GetComponent<Image>().enabled = false;
            stage.color = Gold;
            enemies.color = Ink;
            gold.color = Gold;
            stage.rectTransform.anchoredPosition = new Vector2(-188, -3);
            enemies.rectTransform.anchoredPosition = new Vector2(-5, -3);
            gold.rectTransform.anchoredPosition = new Vector2(209, -3);
            gold.rectTransform.sizeDelta = new Vector2(110, 29);
        }
    }
}
