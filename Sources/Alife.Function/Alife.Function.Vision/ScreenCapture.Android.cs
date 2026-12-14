#if ANDROID
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client.Android;
using SkiaSharp;

namespace Alife.Function.Vision;

public static partial class ScreenCapture
{
    public static partial async Task<SKBitmap> CaptureScreenAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "screencap -p | base64 -w0", cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Android 截图失败：{result.Output.Trim()}");

        string base64 = result.Output.Trim();
        if (base64.Length == 0)
            throw new InvalidOperationException("Android 截图失败：没有返回图片数据");
        SKBitmap decoded = SKBitmap.Decode(Convert.FromBase64String(base64))
                           ?? throw new InvalidOperationException("Android 截图解码失败");
        if (decoded.ColorType == SKColorType.Bgra8888)
            return decoded;
        using (decoded)
            return decoded.Copy(SKColorType.Bgra8888);
    }

    public static partial async Task<SKBitmap> CaptureWindowAsync(long handle, CancellationToken cancellationToken)
    {
        ScreenWindow? target = null;
        foreach (ScreenWindow window in await ListWindowsAsync(cancellationToken))
        {
            if (window.Handle != handle)
                continue;
            target = window;
            break;
        }
        if (target is not ScreenWindow found)
            throw new ArgumentException("hwnd不存在或窗口当前不可见，请先查询", nameof(handle));

        using SKBitmap screen = await CaptureScreenAsync(cancellationToken);
        Rectangle region = Rectangle.Intersect(found.Bounds, new Rectangle(0, 0, screen.Width, screen.Height));
        if (region.Width < 6 || region.Height < 6)
            throw new InvalidOperationException("窗口当前不在屏幕可见范围内");

        SKBitmap bitmap = new(new SKImageInfo(region.Width, region.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using SKCanvas canvas = new(bitmap);
        using SKPaint paint = new() { FilterQuality = SKFilterQuality.None };
        canvas.DrawBitmap(
            screen,
            new SKRect(region.Left, region.Top, region.Right, region.Bottom),
            new SKRect(0, 0, region.Width, region.Height),
            paint);
        return bitmap;
    }

    public static partial async Task<IReadOnlyList<ScreenWindow>> ListWindowsAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window windows | grep -E '^  Window #|^    Frames:|isVisible=true'", cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"读取 Android 窗口失败：{result.Output.Trim()}");

        List<ScreenWindow> windows = new();
        long? handle = null;
        string? title = null;
        Rectangle? bounds = null;
        bool visible = false;
        foreach (string line in result.Output.Split('\n'))
        {
            if (line.StartsWith("  Window #", StringComparison.Ordinal))
            {
                Flush();
                Match header = WindowHeaderPattern.Match(line);
                if (header.Success)
                {
                    handle = long.Parse(header.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    title = header.Groups[2].Value;
                }
                continue;
            }
            if (line.Contains("Frames:", StringComparison.Ordinal))
            {
                Match match = FramePattern.Match(line);
                if (match.Success)
                {
                    bounds = Rectangle.FromLTRB(
                        int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture));
                }
                continue;
            }
            if (line.Contains("isVisible=true", StringComparison.Ordinal))
                visible = true;
        }
        Flush();
        return windows;

        void Flush()
        {
            if (visible && handle is long currentHandle && title != null && bounds is Rectangle currentBounds)
                windows.Add(new ScreenWindow(currentHandle, title, currentBounds));
            handle = null;
            title = null;
            bounds = null;
            visible = false;
        }
    }

    public static partial async Task<string?> GetForegroundTitleAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window | grep -E 'mCurrentFocus|mFocusedApp'", cancellationToken);
        Match match = FocusPattern.Match(result.Output);
        return match.Success ? match.Groups[2].Value : null;
    }

    static readonly Regex WindowHeaderPattern = new(@"Window\{([0-9a-f]+) u\d+ (.+)\}:", RegexOptions.Compiled);
    static readonly Regex FramePattern = new(@"frame=\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]", RegexOptions.Compiled);
    static readonly Regex FocusPattern = new(@"Window\{([0-9a-f]+) u\d+ (.+)\}", RegexOptions.Compiled);
}
#endif
