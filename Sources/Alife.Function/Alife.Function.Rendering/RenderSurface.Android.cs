#if ANDROID
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using Android.Content;
using Android.Opengl;
using Android.OS;
using Android.Runtime;
using Android.Views;
using static Android.Opengl.EGL14;

namespace Alife.Function.Rendering;

sealed class RenderSurface : IDisposable
{
    public static Task DispatchAsync(Action action)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Main.Post(() => {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        return completion.Task;
    }

    public RenderSurface()
    {
        if (Android.Provider.Settings.CanDrawOverlays(Context) == false)
            throw new UnauthorizedAccessException("请先允许 Alife 显示在其他应用上层。");
        manager = Context.GetSystemService(Android.Content.Context.WindowService)!.JavaCast<IWindowManager>();
        display = EglGetDisplay(0)!;
        Check(EglInitialize(display, null, 0, null, 0));
        EGLConfig[] configs = new EGLConfig[1];
        int[] count = new int[1];
        Check(EglChooseConfig(display, [EglSurfaceType, EglWindowBit, EglRenderableType, EglOpenglEs2Bit,
            EglRedSize, 8, EglGreenSize, 8, EglBlueSize, 8, EglAlphaSize, 8, EglNone],
            0, configs, 0, 1, count, 0) && count[0] > 0);
        config = configs[0];
        context = EglCreateContext(display, config, EglNoContext, [EglContextClientVersion, 2, EglNone], 0)!;
        Check(context.Equals(EglNoContext) == false);
    }

    public void Draw(List<DrawItem> items)
    {
        batches.Clear();
        used.Clear();
        for (int index = 0; index < items.Count; index++)
        {
            Sprite sprite = items[index].Sprite;
            used.Add(sprite.Texture);
            SpriteBatch.Append(batches, sprite.Bounds, index);
        }
        while (windows.Count > batches.Count)
        {
            int index = windows.FindLastIndex(static window => window.Pressed == false);
            if (index < 0) index = windows.Count - 1;
            windows[index].Dispose();
            windows.RemoveAt(index);
        }
        bool adding = windows.Count < batches.Count;
        for (int index = 0; index < batches.Count; index++)
        {
            if (index == windows.Count) windows.Add(new(this, batches[index], items));
            else windows[index].Update(batches[index], items);
        }
        if (adding) SpriteLayer.NotifyWindowsAdded();
        if (graphics != null && windows.Find(window => window.Surface != null) is { } active)
        {
            Bind(active.Surface!);
            graphics.ReleaseUnused(used);
            Unbind();
        }
    }

    public void Dispose()
    {
        foreach (SpriteWindow window in windows) window.Dispose();
        graphics?.Dispose();
        EglDestroyContext(display, context);
        EglTerminate(display);
        context.Dispose();
        config.Dispose();
        display.Dispose();
    }

    static readonly Handler Main = new(Looper.MainLooper!);
    static readonly Context Context = Android.App.Application.Context;
    readonly IWindowManager manager;
    readonly EGLDisplay display;
    readonly EGLConfig config;
    readonly EGLContext context;
    readonly List<SpriteWindow> windows = [];
    readonly List<SpriteBatch> batches = [];
    readonly HashSet<SpriteTexture> used = [];
    SpriteGraphics? graphics;

    static void Check(bool success)
    {
        if (success == false) throw new InvalidOperationException($"EGL error 0x{EglGetError():X}");
    }

    void Bind(EGLSurface surface) => Check(EglMakeCurrent(display, surface, surface, context));
    void Unbind() => Check(EglMakeCurrent(display, EglNoSurface, EglNoSurface, EglNoContext));

    void Render(EGLSurface surface, Rectangle bounds, List<(DrawItem Item, int Version)> sprites)
    {
        Bind(surface);
        try
        {
            graphics ??= new();
            GLES20.GlClear(GLES20.GlColorBufferBit);
            foreach ((DrawItem item, _) in sprites) graphics.Draw(item.Sprite, bounds);
            Check(EglSwapBuffers(display, surface));
        }
        finally
        {
            Unbind();
        }
    }

    sealed class SpriteWindow : IDisposable
    {
        public EGLSurface? Surface { get; private set; }

        public bool Pressed => pressed != null;

        public SpriteWindow(RenderSurface owner, SpriteBatch batch, List<DrawItem> items)
        {
            this.owner = owner;
            view = new(Context);
            view.SetOpaque(false);
            view.SurfaceTextureAvailable += (_, args) => ResetSurface(args.Surface);
            view.SurfaceTextureSizeChanged += (_, args) => ResetSurface(args.Surface);
            view.SurfaceTextureDestroyed += (_, args) => {
                Release();
                args.Handled = true;
            };
            view.Touch += OnTouch;
            layout = new(WindowManagerTypes.ApplicationOverlay,
                WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal | WindowManagerFlags.LayoutInScreen |
                WindowManagerFlags.LayoutNoLimits | WindowManagerFlags.HardwareAccelerated, Android.Graphics.Format.Translucent)
            {
                Gravity = GravityFlags.Top | GravityFlags.Left
            };
            if (OperatingSystem.IsAndroidVersionAtLeast(30)) layout.FitInsetsTypes = 0;
            if (OperatingSystem.IsAndroidVersionAtLeast(28)) layout.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
            SetSprites(batch, items);
            SetLayout();
            owner.manager.AddView(view, layout);
        }

        public void Update(SpriteBatch batch, List<DrawItem> items)
        {
            Rectangle previous = bounds;
            bool wasTouchable = touchable;
            if (SetSprites(batch, items) == false) return;
            if (previous != bounds || wasTouchable != touchable)
            {
                SetLayout();
                owner.manager.UpdateViewLayout(view, layout);
            }
            if (Surface != null && previous.Size == bounds.Size) Paint();
        }

        public void Dispose()
        {
            if (pressed != null) Finish(PointerKind.Cancel, lastPosition);
            owner.manager.RemoveViewImmediate(view);
            view.Dispose();
            layout.Dispose();
        }

        readonly RenderSurface owner;
        readonly TextureView view;
        readonly WindowManagerLayoutParams layout;
        readonly List<(DrawItem Item, int Version)> sprites = [];
        Rectangle bounds;
        bool touchable;
        DrawItem? pressed;
        Point lastPosition;

        bool SetSprites(SpriteBatch batch, List<DrawItem> items)
        {
            bool changed = sprites.Count != batch.Count;
            touchable = false;
            for (int index = 0; index < batch.Count; index++)
            {
                DrawItem item = items[batch.Start + index];
                Sprite sprite = item.Sprite;
                int version = sprite.Texture.Version;
                touchable |= sprite.HitBox != Rectangle.Empty;
                if (index == sprites.Count) sprites.Add((item, version));
                else
                {
                    (DrawItem previous, int oldVersion) = sprites[index];
                    if (previous.Layer == item.Layer && previous.Sprite == sprite && oldVersion == version) continue;
                    changed = true;
                    sprites[index] = (item, version);
                }
            }
            if (sprites.Count > batch.Count) sprites.RemoveRange(batch.Count, sprites.Count - batch.Count);
            bounds = batch.Bounds;
            return changed;
        }

        void SetLayout()
        {
            layout.X = bounds.X;
            layout.Y = bounds.Y;
            layout.Width = bounds.Width;
            layout.Height = bounds.Height;
            if (touchable) layout.Flags &= ~WindowManagerFlags.NotTouchable;
            else layout.Flags |= WindowManagerFlags.NotTouchable;
        }

        void ResetSurface(Android.Graphics.SurfaceTexture texture)
        {
            // 尺寸变化后 EGL 仍可能持有旧尺寸的后缓冲，静态图层只绘制一次就会一直被拉伸。
            Release();
            Surface = EglCreateWindowSurface(owner.display, owner.config, texture, [EglNone], 0)!;
            Check(Surface.Equals(EglNoSurface) == false);
            Paint();
        }

        void Paint() => owner.Render(Surface!, bounds, sprites);

        void Release()
        {
            if (Surface == null) return;
            EglDestroySurface(owner.display, Surface);
            Surface.Dispose();
            Surface = null;
        }

        void OnTouch(object? sender, View.TouchEventArgs args)
        {
            MotionEvent motion = args.Event!;
            lastPosition = new((int)motion.RawX, (int)motion.RawY);
            if (motion.ActionMasked == MotionEventActions.Down)
            {
                for (int index = sprites.Count - 1; index >= 0; index--)
                {
                    DrawItem item = sprites[index].Item;
                    if (item.Sprite.Contains(lastPosition) == false) continue;
                    pressed = item;
                    item.Send(PointerKind.Down, lastPosition, 0);
                    break;
                }
            }
            args.Handled = pressed != null;
            if (motion.ActionMasked == MotionEventActions.Move) pressed?.Send(PointerKind.Move, lastPosition, 0);
            if (motion.ActionMasked == MotionEventActions.Up) Finish(PointerKind.Up, lastPosition);
            if (motion.ActionMasked == MotionEventActions.Cancel) Finish(PointerKind.Cancel, lastPosition);
        }

        void Finish(PointerKind kind, Point point)
        {
            DrawItem? receiver = pressed;
            pressed = null;
            receiver?.Send(kind, point, 0);
        }
    }
}
#endif
