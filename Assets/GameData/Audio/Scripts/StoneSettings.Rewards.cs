using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal static partial class StoneSettings
    {
        internal static void RewardWall(Image image, bool narrow = false)
        {
            Surface(image, narrow ? Catalog : Market);
        }

        internal static void RewardBanner(Image image) => Inset(image);

        internal static void RewardButton(Button button, bool primary = false, bool destructive = false)
        {
            StyleButton(button);
            if (button.targetGraphic is not Image face) return;
            if (primary) Surface(face, Primary);
            else if (destructive) face.color = new Color32(255, 117, 107, 255);
        }
    }
}
