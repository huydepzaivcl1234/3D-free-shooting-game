using System;
using UnityEditor;
using UnityEngine;

// The original equipment paintings include their old inventory tiles.
// Build alpha once at import so all UI consumers can use the same sprites.
sealed class SurvivorIconImporter : AssetPostprocessor
{
    const string Root = "Assets/GameData/Survivor/";
    const string Cards = "Assets/GameData/Cards/Resources/DraftRelics.png";
    enum Matte { None, Weapon, Bless, Support, Square, Coin }

    Matte Layout()
    {
        if (!assetPath.StartsWith(Root, StringComparison.Ordinal) || !assetPath.EndsWith(".png", StringComparison.Ordinal))
            return Matte.None;
        var path = assetPath.Substring(Root.Length);
        if (path == "Abilities/MoneyMoney.png") return Matte.Coin;
        if (path is "Abilities/ToxicGas.png" or "Resources/SupportUpgrades/Icons/WeaponOfMaster.png") return Matte.Square;
        if (path.StartsWith("Resources/SupportUpgrades/Icons/", StringComparison.Ordinal) &&
            System.IO.Path.GetFileNameWithoutExtension(path) is "Armor" or "ExtraLootBox" or "GiantProjectile"
            or "Healing" or "HurtSprint" or "ItemDrop" or "LowHealthShield" or "MagicArmor" or "MissingHealth"
            or "Overtime" or "ProjectileCrit" or "ProjectileKnockback" or "RepeatAbility" or "ReviveAlly" or "ShieldBurst")
            return Matte.Support;
        if (path is "UI/Icons/AttackSpeedBless.png" or "UI/Icons/ChaosBless.png" or "UI/Icons/CurseBless.png"
            or "UI/Icons/LifeStealBless.png" or "UI/Icons/LuckBless.png" or "UI/Icons/PrecisionBless.png"
            or "UI/Icons/QuantityBless.png" or "UI/Icons/StrengthBless.png") return Matte.Bless;
        return path is "UI/Icons/Aura.png" or "UI/Icons/MagicRapier.png" or "UI/Icons/EnergyOrb.png"
            or "UI/Icons/Rocket.png" or "OrbitalRobotIcon.png" ? Matte.Weapon : Matte.None;
    }

    void OnPreprocessTexture()
    {
        if (Layout() == Matte.None) return;
        var importer = (TextureImporter)assetImporter;
        // The RGB originals have no alpha channel. Reserve one for the silhouette.
        importer.alphaSource = TextureImporterAlphaSource.FromGrayScale;
        importer.alphaIsTransparency = false;
    }

    void OnPostprocessTexture(Texture2D texture)
    {
        var layout = Layout();
        if (layout == Matte.None && assetPath != Cards) return;
        int w = texture.width, h = texture.height;
        var pixels = texture.GetPixels32();
        if (assetPath == Cards)
        {
            // Keep each rarity's outer trim and use its own plain lower fabric in place of the medallion.
            if (w != 900 || h != 280) return;
            for (int y = 35; y < 120; y++)
                for (int x = 0; x < w; x++)
                    if (x % 180 >= 21 && x % 180 < 159)
                        pixels[(h-1-y)*w+x] = pixels[(h-1-y-105)*w+x];
        }
        else
        {
            Mask(pixels, w, h, layout);
        }
        texture.SetPixels32(pixels);
        texture.Apply();
    }

    void Mask(Color32[] pixels, int w, int h, Matte layout)
    {
        bool wide = layout == Matte.Support;
        float margin = layout switch {
            Matte.Support => .062f, Matte.Square => .081f, Matte.Coin => .247f,
            Matte.Bless => .057f, _ => .051f
        };
        int dx = Mathf.CeilToInt(w * margin), dy = Mathf.CeilToInt(h * (wide ? .094f : margin));
        int left = dx, right = w - dx - 1, bottom = dy, top = h - dy - 1;
        var queue = new int[pixels.Length];
        int head = 0, tail = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % w, y = i / w;
            bool outside = x < left || x > right || y < bottom || y > top;
            pixels[i].a = outside ? (byte)0 : (byte)255;
            if (!outside && (x == left || x == right || y == bottom || y == top))
                Visit(i);
        }
        // Only erase edge-connected matte. Dark details enclosed by the artwork stay opaque.
        while (head < tail)
        {
            int i = queue[head++];
            Visit(i-1);
            Visit(i+1);
            Visit(i-w);
            Visit(i+w);
        }

        // Hide the corner maker's mark and feather artwork that ran into the old tile edges.
        bool burst = assetPath.EndsWith("/AttackSpeedBless.png", StringComparison.Ordinal);
        bool rocket = assetPath.EndsWith("/Rocket.png", StringComparison.Ordinal);
        for (int y = bottom; y <= top; y++)
            for (int x = left; x <= right; x++)
            {
                int i = y*w+x;
                if (pixels[i].a == 0) continue;
                float u = (x+.5f)/w, v = (y+.5f)/h;
                float opacity = 1f;
                if (layout is Matte.Weapon or Matte.Bless && u > .84f && v < .16f)
                    opacity = 0;
                else if (burst || layout == Matte.Coin)
                {
                    float radius = Mathf.Sqrt((u-.5f)*(u-.5f)+(v-.5f)*(v-.5f));
                    opacity = burst ? Mathf.InverseLerp(.45f, .38f, radius) : Mathf.InverseLerp(.254f, .225f, radius);
                }
                else if (rocket && u < .55f && v < .55f)
                    opacity = Mathf.InverseLerp(.054f, .21f, Mathf.Min(u,v));
                else if (layout == Matte.Square)
                    opacity = Mathf.InverseLerp(.082f, .16f, Mathf.Min(Mathf.Min(u,1-u), Mathf.Min(v,1-v)));
                pixels[i].a = (byte)Mathf.RoundToInt(255f * opacity);
            }

        void Visit(int i)
        {
            var c = pixels[i];
            if (c.a == 0) return;
            int r = c.r, g = c.g, b = c.b;
            bool background = wide
                ? r <= 32 && g <= 40 && b <= 53 && b >= r + 6
                : r <= 53 && g <= 62 && b <= 75 && b >= r && g <= b + 6;
            if (!background) return;
            pixels[i].a = 0;
            queue[tail++] = i;
        }
    }
}
