using System;
using System.Drawing;
using System.Numerics;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.DeskPet;

internal sealed class PosePlayback
{
    public sealed class Session(VideoDeskPetPack.Pose clip, Vector2 origin, Size size, Rectangle hit,
        RectangleF bounds, string background, string foreground)
    {
        public Vector2 Origin => origin;
        public Size Size => size;
        public Rectangle Hit => hit;
        public RectangleF Bounds => bounds;
        public string Background => background;
        public string Foreground => foreground;
        public string Key { get; set; } = "#" + clip.Enter;
        public string Loop { get; } = "#" + clip.Loop;
        public string Exit { get; } = "#" + clip.Exit;
        public TaskCompletionSource<bool> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Session? Current { get; private set; }

    public Task<bool> Begin(VideoDeskPetPack pack, string name, RectangleF bounds,
        string background, string foreground, Action interrupted)
    {
        if (pack.Poses.TryGetValue(name, out VideoDeskPetPack.Pose? clip) == false ||
            bounds.Width <= 0 || bounds.Height <= 0) return Task.FromResult(false);

        // 以图层高度定标，按原图比例居中，允许不同宽度的场景复用同一段动画。
        VideoDeskPetPack.CanvasSize canvas = pack.Size;
        float scale = bounds.Height / clip.Height;
        Size size = new((int)MathF.Round(canvas.Width * scale), (int)MathF.Round(canvas.Height * scale));
        Vector2 origin = new(bounds.Left + (bounds.Width - size.Width) / 2, bounds.Top - clip.Top * scale);
        Rectangle hit = Rectangle.Ceiling(new RectangleF(clip.Hitbox[0] * scale, clip.Hitbox[1] * scale,
            clip.Hitbox[2] * scale, clip.Hitbox[3] * scale));
        Session session = new(clip, origin, size, hit, bounds, background, foreground);
        Current = session;
        _ = AlifeUtility.SafeInvokeAsync(async () => {
            if (await session.Finished.Task) interrupted();
        });
        return session.Ready.Task;
    }

    public Task End()
    {
        if (Current is not { } session) return Task.CompletedTask;
        if (session.Ready.Task.IsCompleted) session.Key = session.Exit;
        else Finish(false);
        return session.Finished.Task;
    }

    public void Advance(Session shown, string key, bool failed)
    {
        if (shown != Current) return;
        if (failed || key == shown.Exit) Finish(failed);
        else if (shown.Key == key) shown.Key = shown.Loop;
    }

    public void Finish(bool interrupted)
    {
        if (Current is not { } session) return;
        Current = null;
        bool pending = session.Ready.TrySetResult(false);
        session.Finished.TrySetResult(interrupted && pending == false);
    }
}
