using System.Collections.Generic;
using System.Drawing;

namespace Alife.Function.GameCompanion;

/// <summary>颜色匹配辅助方法，供颜色内容/颜色触发/颜色开关复用。</summary>
static class ColorMatchHelper
{
    public static string? FindMatch(ScreenFrame? frame, PixelCollectorConfig config, out string? debugColor)
    {
        debugColor = null;
        if (frame == null)
            return null;

        foreach (Color pixel in frame.GetShapePixels(config.Region))
        {
            string? match = MatchColor(pixel, config.ColorOptions);
            if (match == null && config.Region.IsPoint == false)
                continue;
            debugColor = $"#{pixel.R:X2}{pixel.G:X2}{pixel.B:X2}";
            return match;
        }
        return null;
    }

    static string? MatchColor(Color pixel, List<NamedColor>? options)
    {
        if (options == null || options.Count == 0)
            return null;
        string? bestName = null;
        long bestDistance = long.MaxValue;
        foreach (NamedColor opt in options)
        {
            if (string.IsNullOrWhiteSpace(opt.Name))
                continue;
            (byte r, byte g, byte b) = opt.Rgb;
            long dr = r - pixel.R, dg = g - pixel.G, db = b - pixel.B;
            long distance = dr * dr + dg * dg + db * db;
            int tolerance = System.Math.Max(0, opt.Tolerance);
            if (distance <= (long)tolerance * tolerance && distance < bestDistance)
            {
                bestDistance = distance;
                bestName = opt.Name;
            }
        }
        return bestName;
    }
}
