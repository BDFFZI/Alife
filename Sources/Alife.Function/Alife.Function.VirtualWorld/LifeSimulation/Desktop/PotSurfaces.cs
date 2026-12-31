using System;
using System.Collections.Generic;
using Alife.Function.Rendering;

namespace Alife.Function.LifeSimulation;

internal sealed class PotSurfaces
{
    internal SpriteTexture Get(PotVisual pot)
    {
        bool hydro = pot.Vessel == "hydro";
        int color = hydro ? 0x45c8e6 : pot.Water switch { < 15 => 0xa37b50, > 80 => 0x463223, _ => 0x755037 };
        int level = hydro ? pot.Water : 100;
        if (textures.TryGetValue((color, level), out SpriteTexture? texture)) return texture;

        // 透明边缘也属于花盆的可点区域，保持与桌面摆放占地相同。
        texture = new(58, 46);
        byte[] pixels = new byte[texture.Width * texture.Height * 4];
        int top = hydro ? 20 : 5;
        int height = hydro ? 21 : 6;
        for (int y = 0; y < height; y++)
        {
            int distance = Math.Min(y, height - 1 - y);
            int inset = hydro ? Math.Max(0, 5 - distance) : distance switch { 0 => 4, 1 => 1, _ => 0 };
            int coverage = Math.Clamp(level * height - (height - y - 1) * 100, 0, 100);
            int alpha = hydro ? (136 * coverage + 50) / 100 : 255;
            for (int x = 11 + inset; x < 47 - inset; x++)
            {
                int index = ((top + y) * texture.Width + x) * 4;
                pixels[index] = (byte)(color >> 16);
                pixels[index + 1] = (byte)(color >> 8);
                pixels[index + 2] = (byte)color;
                pixels[index + 3] = (byte)alpha;
            }
        }
        texture.Update(pixels);
        textures.Add((color, level), texture);
        return texture;
    }

    readonly Dictionary<(int Color, int Level), SpriteTexture> textures = [];
}
