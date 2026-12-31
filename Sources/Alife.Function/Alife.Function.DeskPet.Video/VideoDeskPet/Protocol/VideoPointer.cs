using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using Alife.Function.Rendering;

namespace Alife.Function.DeskPet;

internal readonly record struct InputSignal(string Type, Vector2 Position, long Time, string? Value = null, int PlaybackId = 0, byte[]? Icon = null);

internal sealed class VideoPointer(VideoLayout layout, ConcurrentQueue<InputSignal> signals)
{
    public void Receive(SpritePointer input)
    {
        if (input.Button != 0) return;
        Vector2 point = new Vector2(input.Position.X, input.Position.Y) / layout.Dpi;
        long now = Stopwatch.GetTimestamp();
        switch (input.Kind)
        {
            case PointerKind.Down:
                signals.Enqueue(new("grab", point, now));
                break;
            case PointerKind.Up:
                signals.Enqueue(new("release", point, now));
                if (Stopwatch.GetElapsedTime(lastTap, now).TotalMilliseconds <= 500 && Vector2.DistanceSquared(point, tap) <= 144)
                {
                    signals.Enqueue(new("poke", point, now));
                    lastTap = 0;
                }
                else
                {
                    tap = point;
                    lastTap = now;
                }
                break;
            case PointerKind.Cancel:
                lastTap = 0;
                signals.Enqueue(new("cancel", point, now));
                break;
#if ANDROID
            case PointerKind.Move:
                signals.Enqueue(new("pointer", point, now));
                break;
#endif
        }
    }

#if WINDOWS
    // 原生图层捕获按下后的移动。悬停抚摸和拖动共用桌面光标坐标。
    public void Hover(Rectangle bounds, Rectangle hit)
    {
        Vector2 point = layout.NativePointer();
        if (System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None ||
            hit.Contains((int)MathF.Floor(point.X * layout.Dpi - bounds.X), (int)MathF.Floor(point.Y * layout.Dpi - bounds.Y)) == false)
        {
            start = direction = null;
            return;
        }
        Sample(point, Stopwatch.GetTimestamp());
    }

    internal void Sample(Vector2 point, long now)
    {
        if (point == previous) return;
        previous = point;
        if (Stopwatch.GetElapsedTime(lastMove, now).TotalMilliseconds > 450) start = direction = null;
        lastMove = now;
        start ??= point;
        Vector2 delta = point - start.Value;
        if (delta.Length() < layout.Hitbox.Width * .25f) return;
        if (direction.HasValue && Vector2.Dot(direction.Value, delta) < 0 &&
            Stopwatch.GetElapsedTime(lastStroke, now).TotalMilliseconds >= 1400)
        {
            signals.Enqueue(new("stroke", point, now));
            lastStroke = now;
        }
        direction = delta;
        start = point;
    }

    Vector2 previous;
    Vector2? start, direction;
    long lastMove, lastStroke;
#endif
    Vector2 tap;
    long lastTap;
}
