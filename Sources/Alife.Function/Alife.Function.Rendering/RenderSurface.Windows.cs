#if WINDOWS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using BitmapInterpolationMode = Vortice.Direct2D1.BitmapInterpolationMode;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace Alife.Function.Rendering;

sealed class RenderSurface : Form
{
    public static async Task DispatchAsync(Action action)
    {
        if (dispatcher == null)
        {
            TaskCompletionSource<Control> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Thread thread = new(() => {
                using Control control = new();
                _ = control.Handle;
                ready.SetResult(control);
                Application.Run();
            }) { IsBackground = true, Name = "Alife rendering" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            dispatcher = await ready.Task.ConfigureAwait(false);
        }
        await dispatcher.InvokeAsync(action).ConfigureAwait(false);
    }

    public static void Stop()
    {
        dispatcher = null;
        Application.ExitThread();
    }

    public RenderSurface()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Bounds = Screen.PrimaryScreen!.Bounds;
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1], out device!, out _, out ID3D11DeviceContext context).CheckError();
        context.Dispose();
        using IDXGIDevice dxgi = device!.QueryInterface<IDXGIDevice>();
        using IDXGIAdapter adapter = dxgi.GetAdapter();
        using IDXGIFactory2 factory = adapter.GetParent<IDXGIFactory2>();
        using ID2D1Device drawing = D2D1.D2D1CreateDevice(dxgi, null);
        canvas = drawing.CreateDeviceContext();
        SwapChainDescription1 description = new((uint)Width, (uint)Height, Format.B8G8R8A8_UNorm,
            false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipSequential, AlphaMode.Premultiplied, SwapChainFlags.None);
        swap = factory.CreateSwapChainForComposition(device, description);
        using IDXGISurface back = swap.GetBuffer<IDXGISurface>(0);
        using ID2D1Bitmap1 bitmap = canvas.CreateBitmapFromDxgiSurface(back,
            new BitmapProperties1(new(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
        canvas.Target = bitmap;
        composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi);
        composition.CreateTargetForHwnd(Handle, true, out target!).CheckError();
        using IDCompositionVisual visual = composition.CreateVisual();
        visual.SetContent(swap).CheckError();
        target.SetRoot(visual).CheckError();
        composition.Commit().CheckError();
        inputTimer.Tick += (_, _) => {
            Point point = Cursor.Position;
            if (point != cursor) UpdateInput(point);
        };
        inputTimer.Start();
    }

    public void Draw(List<DrawItem> items)
    {
        scene = items;
        bool receiveFiles = false;
        bool captured = false;
        used.Clear();
        canvas.BeginDraw();
        canvas.Clear(new Color4(0, 0, 0, 0));
        foreach (DrawItem item in items)
        {
            Sprite sprite = item.Sprite;
            receiveFiles |= item.Layer.AcceptsDrop;
            captured |= pressed is { } down && down.Layer == item.Layer && down.Sprite.Id == sprite.Id;
            SpriteTexture texture = sprite.Texture;
            used.Add(texture);
            if (textures.TryGetValue(texture, out Image? image) == false)
            {
                image = new(canvas.CreateBitmap(new SizeI(texture.Width, texture.Height),
                    new BitmapProperties1(new(Format.R8G8B8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96)));
                textures.Add(texture, image);
            }
            if (image.Version != texture.Version)
            {
                lock (texture.Pixels)
                {
                    image.Bitmap.CopyFromMemory(texture.Pixels, (uint)texture.Width * 4).CheckError();
                    image.Version = texture.Version;
                }
            }
            Rectangle bounds = sprite.Bounds;
            if (sprite.FlipX) canvas.Transform = new Matrix3x2(-1, 0, 0, 1, bounds.Left + bounds.Right, 0);
            canvas.DrawBitmap(image.Bitmap, Rect(bounds), 1, BitmapInterpolationMode.Linear,
                sprite.Source is { } source ? Rect(source) : null);
            if (sprite.FlipX) canvas.Transform = Matrix3x2.Identity;
        }
        canvas.EndDraw().CheckError();
        swap.Present(0, PresentFlags.None).CheckError();
        foreach ((SpriteTexture texture, Image image) in textures)
            if (used.Contains(texture) == false)
            {
                image.Bitmap.Dispose();
                textures.Remove(texture);
            }
        if (captured == false && pressed != null) Capture = false;
        AllowDrop = receiveFiles;
        UpdateInput(Cursor.Position);
        if (Visible == false)
        {
            Show();
            SpriteLayer.NotifyWindowsAdded();
        }

        static RawRectF Rect(Rectangle rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00200000 | 0x80 | 0x80000 | Transparent;
            return parameters;
        }
    }

    const int Transparent = 0x20;
    [DllImport("user32.dll")]
    static extern int GetWindowLong(nint handle, int index);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(nint handle, int index, int value);

    static Control? dispatcher;
    readonly System.Windows.Forms.Timer inputTimer = new() { Interval = 16 };
    Point cursor;
    readonly ID3D11Device device;
    readonly ID2D1DeviceContext canvas;
    readonly IDXGISwapChain1 swap;
    readonly IDCompositionDevice composition;
    readonly IDCompositionTarget target;
    readonly Dictionary<SpriteTexture, Image> textures = [];
    readonly HashSet<SpriteTexture> used = [];
    List<DrawItem> scene = [];
    DrawItem? pressed;
    int button;

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21)
        {
            message.Result = 3;
            return;
        }
        base.WndProc(ref message);
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        if (pressed != null || Hit(args.Location) is not { } item) return;
        pressed = item;
        Capture = true;
        UpdateInput(args.Location);
        button = args.Button == MouseButtons.Right ? 2 : 0;
        item.Send(PointerKind.Down, args.Location, button);
    }

    protected override void OnMouseMove(MouseEventArgs args) =>
        pressed?.Send(PointerKind.Move, args.Location, button);

    protected override void OnMouseUp(MouseEventArgs args)
    {
        DrawItem? item = pressed;
        pressed = null;
        Capture = false;
        UpdateInput(Cursor.Position);
        item?.Send(PointerKind.Up, args.Location, button);
    }

    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        if (Capture) return;
        DrawItem? item = pressed;
        pressed = null;
        item?.Send(PointerKind.Cancel, Cursor.Position, button);
    }

    protected override void OnDragEnter(DragEventArgs args) => OnDragOver(args);

    protected override void OnDragOver(DragEventArgs args) =>
        args.Effect = Hit(new Point(args.X, args.Y))?.Layer.AcceptsDrop == true &&
            args.Data!.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;

    protected override void OnDragDrop(DragEventArgs args)
    {
        if (Hit(new Point(args.X, args.Y)) is { } item && args.Data!.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
            item.Layer.Drop(item.Sprite.Id, paths[0]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && IsDisposed == false)
        {
            inputTimer.Dispose();
            foreach (Image image in textures.Values) image.Bitmap.Dispose();
            target.Dispose();
            composition.Dispose();
            canvas.Dispose();
            swap.Dispose();
            device.Dispose();
        }
        base.Dispose(disposing);
    }

    void UpdateInput(Point point)
    {
        cursor = point;
        int style = GetWindowLong(Handle, -20);
        int next = pressed == null && Hit(point) == null ? style | Transparent : style & ~Transparent;
        if (style != next) SetWindowLong(Handle, -20, next);
    }

    DrawItem? Hit(Point point)
    {
        for (int index = scene.Count - 1; index >= 0; index--)
            if (scene[index].Sprite.Contains(point)) return scene[index];
        return null;
    }

    sealed class Image(ID2D1Bitmap1 bitmap)
    {
        public ID2D1Bitmap1 Bitmap => bitmap;
        public int Version { get; set; } = -1;
    }
}
#endif
