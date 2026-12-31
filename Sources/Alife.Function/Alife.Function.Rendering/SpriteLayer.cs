using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.Rendering;

public enum PointerKind { Down, Move, Up, Cancel }

public readonly record struct SpritePointer(string Id, PointerKind Kind, Point Position, int Button);

public readonly record struct Sprite(string Id, SpriteTexture Texture, Rectangle Bounds,
    int Z = 0, Rectangle? HitBox = null, Rectangle? Source = null, bool FlipX = false)
{
    internal bool Contains(Point point) => Bounds.Contains(point) &&
        (HitBox == null || HitBox.Value.Contains(point.X - Bounds.X, point.Y - Bounds.Y));
}

public sealed class SpriteLayer : IAsyncDisposable
{
    /// <summary>一帧新增了原生窗口。需要覆盖在精灵之上的界面可据此恢复层级。</summary>
    public static event Action? WindowsAdded;
    public event Action<SpritePointer>? Pointer;
#if WINDOWS
    public event Action<string, string>? FileDropped;

    internal bool AcceptsDrop => FileDropped != null;
    internal void Drop(string id, string path) => FileDropped?.Invoke(id, path);
#endif

    public Task PresentAsync(params Sprite[] sprites) => SubmitAsync(sprites, false);

    public ValueTask DisposeAsync() => new(SubmitAsync([], true));

    internal static void NotifyWindowsAdded() => WindowsAdded?.Invoke();
    internal void Send(SpritePointer input) => Pointer?.Invoke(input);

    static readonly SemaphoreSlim Gate = new(1);
    static readonly List<SpriteLayer> Layers = [];
    static readonly List<DrawItem> Scene = [];
    static RenderSurface? surface;

    Sprite[] current = [];
    int[] versions = [];
    bool disposed;

    async Task SubmitAsync(Sprite[] sprites, bool dispose)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (dispose && disposed) return;
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Unchanged(sprites) == false)
                await RenderSurface.DispatchAsync(() => Apply(sprites)).ConfigureAwait(false);
            disposed = dispose;
        }
        finally
        {
            Gate.Release();
        }
    }

    bool Unchanged(Sprite[] sprites)
    {
        if (current.Length != sprites.Length) return false;
        for (int index = 0; index < current.Length; index++)
            if (sprites[index] != current[index] || sprites[index].Texture.Version != versions[index]) return false;
        return true;
    }

    void Apply(Sprite[] sprites)
    {
        surface ??= new RenderSurface();
        if (current.Length == 0) Layers.Add(this);
        if (sprites.Length == 0) Layers.Remove(this);
        if (current.Length != sprites.Length)
        {
            current = new Sprite[sprites.Length];
            versions = new int[sprites.Length];
        }
        sprites.CopyTo(current, 0);
        for (int index = 0; index < current.Length; index++)
            versions[index] = current[index].Texture.Version;

        Scene.Clear();
        foreach (SpriteLayer layer in Layers)
            foreach (Sprite sprite in layer.current)
                Scene.Add(new(layer, sprite, Scene.Count));
        if (Scene.Count == 0)
        {
            surface.Dispose();
            surface = null;
#if WINDOWS
            RenderSurface.Stop();
#endif
            return;
        }
        Scene.Sort(static (left, right) => left.Sprite.Z == right.Sprite.Z ?
            left.Order.CompareTo(right.Order) : left.Sprite.Z.CompareTo(right.Sprite.Z));
        surface.Draw(Scene);
    }
}

readonly record struct DrawItem(SpriteLayer Layer, Sprite Sprite, int Order)
{
    public void Send(PointerKind kind, Point point, int button) =>
        Layer.Send(new(Sprite.Id, kind, point, button));
}
