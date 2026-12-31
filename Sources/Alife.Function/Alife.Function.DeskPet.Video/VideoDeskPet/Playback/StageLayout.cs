using System;
using System.Drawing;
using System.Numerics;

namespace Alife.Function.DeskPet;

internal sealed record StageLayout(Vector2 Origin, Size Size, Vector2[] Targets)
{
    public static StageLayout? Fit(Size canvas, float scale, RectangleF area, Vector2[] feet, VideoDeskPetPack.Slot[] slots)
    {
        Size size = new(Math.Max(1, (int)Math.Round(canvas.Width * scale)), Math.Max(1, (int)Math.Round(canvas.Height * scale)));
        if (size.Width > area.Width || size.Height > area.Height) return null;
        Vector2 factor = new((float)size.Width / canvas.Width, (float)size.Height / canvas.Height);
        Vector2[] targets = new Vector2[feet.Length];
        Vector2 sumFeet = Vector2.Zero, sumSlots = Vector2.Zero;
        for (int index = 0; index < feet.Length; index++)
        {
            sumFeet += feet[index];
            targets[index] = new Vector2(slots[index].X, slots[index].Y) * factor;
            sumSlots += targets[index];
        }
        Vector2 origin = Vector2.Clamp((sumFeet - sumSlots) / feet.Length,
            new Vector2(area.Left, area.Top), new Vector2(area.Right - size.Width, area.Bottom - size.Height));
        for (int index = 0; index < targets.Length; index++) targets[index] += origin;
        return new(origin, size, targets);
    }

    internal static int[] AssignSlots(Vector2[] feet, Vector2[] anchors, float scale)
    {
        int count = feet.Length;
        Vector2 sumFeet = Vector2.Zero, sumAnchors = Vector2.Zero;
        for (int index = 0; index < count; index++)
        {
            sumFeet += feet[index];
            sumAnchors += anchors[index];
        }
        Vector2 origin = (sumFeet - sumAnchors * scale) / count;
        int[] current = new int[count];
        int[] best = new int[count];
        bool[] used = new bool[count + 1];
        float shortest = float.PositiveInfinity;
        Search(0, 0);
        return best;

        void Search(int index, float distance)
        {
            if (distance >= shortest) return;
            if (index == count)
            {
                shortest = distance;
                best = [.. current];
                return;
            }
            for (int number = 1; number <= count; number++)
            {
                if (used[number]) continue;
                Vector2 target = origin + anchors[number - 1] * scale;
                float next = distance + Vector2.Distance(feet[index], target);
                if (next >= shortest) continue;
                current[index] = number;
                used[number] = true;
                Search(index + 1, next);
                used[number] = false;
            }
        }
    }
}
