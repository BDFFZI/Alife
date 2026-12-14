using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace Alife.Function.Vision;

/// <summary>可截图的顶层窗口。</summary>
public readonly record struct ScreenWindow(long Handle, string Title, Rectangle Bounds);

/// <summary>
/// 跨平台屏幕捕获：Windows 使用 Windows.Graphics.Capture，Android 使用 screencap。
/// 截图统一返回物理像素的 BGRA 位图。
/// </summary>
public static partial class ScreenCapture
{
    /// <summary>截取指定窗口；handle 为 -1 时截取主显示器全屏。</summary>
    public static Task<SKBitmap> CaptureAsync(long handle, CancellationToken cancellationToken = default)
    {
        return handle == -1
            ? CaptureScreenAsync(cancellationToken)
            : CaptureWindowAsync(handle, cancellationToken);
    }

    public static partial Task<SKBitmap> CaptureScreenAsync(CancellationToken cancellationToken = default);

    public static partial Task<SKBitmap> CaptureWindowAsync(long handle, CancellationToken cancellationToken = default);

    public static partial Task<IReadOnlyList<ScreenWindow>> ListWindowsAsync(CancellationToken cancellationToken = default);

    public static partial Task<string?> GetForegroundTitleAsync(CancellationToken cancellationToken = default);
}
