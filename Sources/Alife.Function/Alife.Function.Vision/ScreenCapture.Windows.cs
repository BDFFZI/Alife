#if WINDOWS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Alife.Function.Vision;

public static partial class ScreenCapture
{
    static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    static readonly Guid IID_ID3D11Texture2D = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    const int SW_SHOWNOACTIVATE = 4;
    const int SW_MINIMIZE = 6;
    const uint MONITOR_DEFAULTTOPRIMARY = 1;

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT point, uint flags);

    [DllImport("d3d11.dll", PreserveSig = false)]
    static extern void CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll", PreserveSig = false)]
    static extern void RoGetActivationFactory(IntPtr activatableClassId, [In] ref Guid iid, out IntPtr factory);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string source, int length, out IntPtr hstring);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int WindowsDeleteString(IntPtr hstring);

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int X;
        public int Y;
    }

    public static partial async Task<SKBitmap> CaptureScreenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDevice();
        IntPtr monitor = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
        GraphicsCaptureItem item = CreateItemForMonitor(monitor);
        return await CaptureItemAsync(item);
    }

    public static partial async Task<SKBitmap> CaptureWindowAsync(long handle, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureDevice();
        IntPtr hwnd = new(handle);

        bool wasMinimized = IsIconic(hwnd);
        if (wasMinimized)
        {
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
            await Task.Delay(200, cancellationToken);
        }

        try
        {
            GraphicsCaptureItem item = CreateItemForWindow(hwnd);
            return await CaptureItemAsync(item);
        }
        finally
        {
            if (wasMinimized)
                ShowWindow(hwnd, SW_MINIMIZE);
        }
    }

    public static partial Task<IReadOnlyList<ScreenWindow>> ListWindowsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<ScreenWindow> windows = new();
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) == false)
                return true;
            int length = GetWindowTextLength(hwnd);
            if (length == 0)
                return true;
            StringBuilder title = new(length + 1);
            GetWindowText(hwnd, title, title.Capacity);
            if (string.IsNullOrWhiteSpace(title.ToString()))
                return true;
            GetWindowRect(hwnd, out RECT rect);
            windows.Add(new ScreenWindow(
                hwnd.ToInt64(),
                title.ToString(),
                Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)));
            return true;
        }, IntPtr.Zero);
        return Task.FromResult<IReadOnlyList<ScreenWindow>>(windows);
    }

    public static partial Task<string?> GetForegroundTitleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IntPtr hwnd = GetForegroundWindow();
        int length = GetWindowTextLength(hwnd);
        if (length == 0)
            return Task.FromResult<string?>(null);
        StringBuilder title = new(length + 1);
        GetWindowText(hwnd, title, title.Capacity);
        return Task.FromResult<string?>(title.ToString());
    }

    static ID3D11Device? device;
    static ID3D11DeviceContext? context;
    static IDirect3DDevice? winRtDevice;
    static readonly object deviceLock = new();

    static void EnsureDevice()
    {
        if (device != null)
            return;
        lock (deviceLock)
        {
            if (device != null)
                return;

            D3D11.D3D11CreateDevice(
                null,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1],
                out device!,
                out _,
                out context!);

            using IDXGIDevice dxgiDevice = device.QueryInterface<IDXGIDevice>();
            CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out IntPtr winRtPointer);
            winRtDevice = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(winRtPointer);
            Marshal.Release(winRtPointer);
        }
    }

    static async Task<SKBitmap> CaptureItemAsync(GraphicsCaptureItem item, int timeoutMilliseconds = 5000)
    {
        SizeInt32 size = item.Size;
        using Direct3D11CaptureFramePool framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            winRtDevice!,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            2,
            size);
        using GraphicsCaptureSession session = framePool.CreateCaptureSession(item);
        TrySetSessionProperty(session, "IsBorderRequired", false);
        TrySetSessionProperty(session, "IsCursorCaptureEnabled", false);

        TaskCompletionSource<Direct3D11CaptureFrame?> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        framePool.FrameArrived += (pool, _) =>
        {
            if (received.Task.IsCompleted)
                return;
            Direct3D11CaptureFrame? frame = pool.TryGetNextFrame();
            if (received.TrySetResult(frame) == false)
                frame?.Dispose();
        };
        session.StartCapture();

        using CancellationTokenSource timeout = new(timeoutMilliseconds);
        timeout.Token.Register(() => received.TrySetCanceled(timeout.Token));
        using Direct3D11CaptureFrame? captured = await received.Task;
        if (captured == null)
            throw new TimeoutException("WGC 捕获超时，未收到帧");
        return ConvertFrameToBitmap(captured, size);

        static void TrySetSessionProperty(GraphicsCaptureSession captureSession, string name, bool value)
        {
            System.Reflection.PropertyInfo? property = captureSession.GetType().GetProperty(name);
            if (property is { CanWrite: true })
                property.SetValue(captureSession, value);
        }
    }

    static unsafe SKBitmap ConvertFrameToBitmap(Direct3D11CaptureFrame frame, SizeInt32 size)
    {
        IntPtr surfacePointer = WinRT.MarshalInterface<IDirect3DSurface>.FromManaged(frame.Surface);
        Guid dxgiGuid = IID_IDirect3DDxgiInterfaceAccess;
        int result = Marshal.QueryInterface(surfacePointer, dxgiGuid, out IntPtr dxgiAccessPointer);
        Marshal.Release(surfacePointer);
        Marshal.ThrowExceptionForHR(result);

        IDirect3DDxgiInterfaceAccess dxgiAccess = (IDirect3DDxgiInterfaceAccess)Marshal.GetObjectForIUnknown(dxgiAccessPointer);
        Marshal.Release(dxgiAccessPointer);

        Guid textureGuid = IID_ID3D11Texture2D;
        result = dxgiAccess.GetInterface(ref textureGuid, out IntPtr texturePointer);
        Marshal.ThrowExceptionForHR(result);
        using ID3D11Texture2D sourceTexture = new(texturePointer);

        Texture2DDescription description = sourceTexture.Description;
        Texture2DDescription stagingDescription = new()
        {
            Width = description.Width,
            Height = description.Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = description.Format,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None
        };
        using ID3D11Texture2D stagingTexture = device!.CreateTexture2D(stagingDescription);
        context!.CopyResource(stagingTexture, sourceTexture);

        MappedSubresource mapped = context.Map(stagingTexture, 0, MapMode.Read);
        try
        {
            SKBitmap bitmap = new(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
            try
            {
                byte* destination = (byte*)bitmap.GetPixels();
                int rowBytes = size.Width * 4;
                for (int y = 0; y < size.Height; y++)
                {
                    void* source = (void*)(mapped.DataPointer + (nint)(y * mapped.RowPitch));
                    NativeMemory.Copy(source, destination + (nint)(y * bitmap.RowBytes), (nuint)rowBytes);
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
        finally
        {
            context.Unmap(stagingTexture, 0);
        }
    }

    static GraphicsCaptureItem CreateItemForWindow(IntPtr hwnd)
    {
        Guid itemGuid = IID_IGraphicsCaptureItem;
        int result = GetCaptureItemInterop().CreateForWindow(hwnd, ref itemGuid, out IntPtr itemPointer);
        Marshal.ThrowExceptionForHR(result);
        GraphicsCaptureItem item = WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPointer);
        Marshal.Release(itemPointer);
        return item;
    }

    static GraphicsCaptureItem CreateItemForMonitor(IntPtr monitor)
    {
        Guid itemGuid = IID_IGraphicsCaptureItem;
        int result = GetCaptureItemInterop().CreateForMonitor(monitor, ref itemGuid, out IntPtr itemPointer);
        Marshal.ThrowExceptionForHR(result);
        GraphicsCaptureItem item = WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPointer);
        Marshal.Release(itemPointer);
        return item;
    }

    static readonly Lazy<IGraphicsCaptureItemInterop> interopFactory = new(() =>
    {
        string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
        WindowsCreateString(className, className.Length, out IntPtr hstring);
        try
        {
            Guid interopGuid = IID_IGraphicsCaptureItemInterop;
            RoGetActivationFactory(hstring, ref interopGuid, out IntPtr factoryPointer);
            try
            {
                return (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(factoryPointer);
            }
            finally
            {
                Marshal.Release(factoryPointer);
            }
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    });

    static IGraphicsCaptureItemInterop GetCaptureItemInterop() => interopFactory.Value;
}

[ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IGraphicsCaptureItemInterop
{
    [PreserveSig] int CreateForWindow(IntPtr hwnd, [In] ref Guid iid, out IntPtr item);
    [PreserveSig] int CreateForMonitor(IntPtr monitor, [In] ref Guid iid, out IntPtr item);
}

[ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDirect3DDxgiInterfaceAccess
{
    [PreserveSig] int GetInterface([In] ref Guid iid, out IntPtr value);
}
#endif
