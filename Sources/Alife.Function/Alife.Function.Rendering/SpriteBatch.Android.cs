#if ANDROID
using System.Collections.Generic;
using System.Drawing;

namespace Alife.Function.Rendering;

readonly record struct SpriteBatch(Rectangle Bounds, int Start, int Count)
{
    // 仅合并层序相邻且并集恰为矩形的精灵，窗口不能覆盖两实体间的空隙。
    public static void Append(List<SpriteBatch> batches, Rectangle bounds, int index)
    {
        int start = index;
        while (batches.Count > 0)
        {
            SpriteBatch previous = batches[^1];
            Rectangle union = Rectangle.Union(previous.Bounds, bounds);
            if (Area(union) != Area(previous.Bounds) + Area(bounds) - Area(Rectangle.Intersect(previous.Bounds, bounds))) break;
            bounds = union;
            start = previous.Start;
            batches.RemoveAt(batches.Count - 1);
        }
        batches.Add(new(bounds, start, index - start + 1));

        static long Area(Rectangle rectangle) => (long)rectangle.Width * rectangle.Height;
    }
}
#endif
