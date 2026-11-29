using UnityEngine;

namespace GameData.Player.Script
{
    internal static class DraftRarity
    {
        private static readonly Color32[] Colors = {
            new(156,163,175,255), new(34,197,94,255), new(59,130,246,255), new(168,85,247,255), new(245,158,11,255)
        };

        internal static Color32 Color(int tier) => Colors[Mathf.Clamp(tier, 0, 4)];
        internal static float Multiplier(int tier) => tier switch { 1 => 1.2f, 2 => 1.4f, 3 => 1.6f, 4 => 2f, _ => 1f };
        internal static int Roll(float luck, float unit)
        {
            float l = Mathf.Max(0f, luck);
            float uncommon = 25f * (1f + .6f * l);
            float rare = 10f * (1f + 1.2f * l);
            float epic = 4f * (1f + 1.8f * l);
            float legendary = 1f + 2.5f * l;
            float roll = unit * (60f + uncommon + rare + epic + legendary);
            if (roll < legendary) return 4;
            if (roll < legendary + epic) return 3;
            if (roll < legendary + epic + rare) return 2;
            return roll < legendary + epic + rare + uncommon ? 1 : 0;
        }
    }
}
