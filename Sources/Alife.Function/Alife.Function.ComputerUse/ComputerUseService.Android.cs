#if ANDROID
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client.Android;
using Alife.Foundation;
using Alife.Function.Language.OpenAI;
using Android.Content;
using Android.Graphics;
using Microsoft.SemanticKernel;
using Bitmap = Android.Graphics.Bitmap;
using Path = System.IO.Path;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace Alife.Function.ComputerUse;

public partial class ComputerUseService
{
    public partial async Task ObserveScreen(int x, int y, int width, int height, int delaySeconds, CancellationToken cancellationToken)
    {
        await Task.Delay(Math.Clamp(delaySeconds, 0, 30) * 1000, cancellationToken);
        using Bitmap screen = await CaptureScreenAsync(cancellationToken);
        Rectangle region = ScreenAnnotation.NormalizeRegion(new Size(screen.Width, screen.Height), x, y, width, height);
        using Bitmap view = ScreenAnnotation.Render(screen, region, null, null);
        string path = SaveImage(view);
        lastViewRegion = region;
        interactor.Poke(ScreenAnnotation.Describe(region));
        AlifeContentQueue.Add(new ImageContent(File.ReadAllBytes(path), "image/jpeg"), true);
        ClearPendingReport();
    }

    public partial async Task MouseClick(
        int x, int y, MouseButton button, int holdMilliseconds, int clickCount, CancellationToken cancellationToken)
    {
        RequirePreciseObservationRegion();
        if (button == MouseButton.Middle)
            throw new NotSupportedException("Android 触摸屏不支持中键点击");
        if (button == MouseButton.None)
            throw new ArgumentOutOfRangeException(nameof(button), "点击按钮不能是 None");
        if (clickCount < 1)
            throw new ArgumentOutOfRangeException(nameof(clickCount), "点击次数至少为 1");

        Size screenSize = alifeApplication.GetScreenSize();
        Point point = RequireScreenPoint(screenSize, x, y, "点击坐标");
        int hold = Math.Clamp(holdMilliseconds, 0, 30000);
        if (button == MouseButton.Right)
            hold = Math.Max(hold, 600);

        (InputWindow? hit, string? focusBeforeName) = await HitTestWindowAsync(point, cancellationToken);
        HashSet<string> windows = await CaptureActionWindowsAsync(cancellationToken);
        for (int index = 0; index < clickCount; index++)
        {
            string command = hold > 200
                ? $"input swipe {point.X} {point.Y} {point.X} {point.Y} {hold}"
                : $"input tap {point.X} {point.Y}";
            await ExecuteAsync(command, cancellationToken);
            if (index < clickCount - 1)
                await Task.Delay(80, cancellationToken);
        }

        string? focusAfterName = await GetFocusNameAsync(cancellationToken);
        WindowHit? windowHit = hit == null
            ? null
            : new WindowHit(hit.Name, hit.Rect, hit.Alpha, IsSameWindow(hit.Name, focusBeforeName));
        string caption = (button == MouseButton.Right
            ? $"已完成 {clickCount} 次长按（右键）。"
            : $"已完成 {clickCount} 次点击。") +
            DescribeClickTarget(windowHit, focusBeforeName, focusAfterName);
        await ReportActionAsync(point, null, caption, windows);
    }

    public partial async Task MouseMove(
        int fromX, int fromY, int toX, int toY,
        MouseButton holdButton, int holdMilliseconds, CancellationToken cancellationToken)
    {
        RequirePreciseObservationRegion();
        if (holdButton is not (MouseButton.None or MouseButton.Left or MouseButton.Right or MouseButton.Middle))
            throw new ArgumentOutOfRangeException(nameof(holdButton));
        if (holdButton == MouseButton.Middle)
            throw new NotSupportedException("Android 触摸屏不支持中键拖拽");

        int duration = Math.Clamp(holdMilliseconds, 0, 30000);
        Size screenSize = alifeApplication.GetScreenSize();
        Point start = RequireScreenPoint(screenSize, fromX, fromY, "移动起点");
        Point end = RequireScreenPoint(screenSize, toX, toY, "移动终点");
        if (holdButton == MouseButton.None)
        {
            await ReportActionAsync(
                null,
                null,
                "Android 触摸屏没有悬停指针，已忽略本次移动。",
                await CaptureActionWindowsAsync(cancellationToken));
            return;
        }

        string? focusBeforeName = await GetFocusNameAsync(cancellationToken);
        HashSet<string> windows = await CaptureActionWindowsAsync(cancellationToken);
        await ExecuteAsync($"input swipe {start.X} {start.Y} {end.X} {end.Y} {Math.Max(1, duration)}", cancellationToken);
        await ReportActionAsync(
            start,
            end,
            "已完成拖拽。" + DescribeFocusChange(focusBeforeName, await GetFocusNameAsync(cancellationToken)),
            windows);
    }

    public partial async Task MouseScroll(
        int x, int y, int down, int right, CancellationToken cancellationToken)
    {
        RequirePreciseObservationRegion();
        Size screenSize = alifeApplication.GetScreenSize();
        Point point = RequireScreenPoint(screenSize, x, y, "滚动位置");
        int vertical = Math.Clamp(down, -20, 20);
        int horizontal = Math.Clamp(right, -20, 20);
        if (vertical == 0 && horizontal == 0)
            return;

        HashSet<string> windows = await CaptureActionWindowsAsync(cancellationToken);
        if (vertical != 0)
        {
            int endY = Math.Clamp(point.Y - vertical * 120, 0, screenSize.Height - 1);
            if (endY != point.Y)
                await ExecuteAsync($"input swipe {point.X} {point.Y} {point.X} {endY} 250", cancellationToken);
        }
        if (horizontal != 0)
        {
            int endX = Math.Clamp(point.X - horizontal * 120, 0, screenSize.Width - 1);
            if (endX != point.X)
                await ExecuteAsync($"input swipe {point.X} {point.Y} {endX} {point.Y} 250", cancellationToken);
        }

        await ReportActionAsync(null, null, $"已滚动：纵向 {vertical} 格，横向 {horizontal} 格。", windows);
    }

    public partial async Task PressKey(string keys, int holdMilliseconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keys))
            throw new ArgumentException("按键不能为空", nameof(keys));

        string? focusBeforeName = await GetFocusNameAsync(cancellationToken);
        HashSet<string> windows = await CaptureActionWindowsAsync(cancellationToken);
        int hold = Math.Clamp(holdMilliseconds, 0, 30000);
        foreach (string sequence in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = sequence.Split('+', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                throw new ArgumentException("按键组合不能为空", nameof(keys));

            List<string> codes = new();
            foreach (string part in parts)
                codes.Add(GetKeyCode(part));

            string command = codes.Count == 1
                ? hold > 0
                    ? $"input keyevent --duration {hold} {codes[0]}"
                    : $"input keyevent {codes[0]}"
                : hold > 0
                    ? $"input keycombination -t {hold} {string.Join(" ", codes)}"
                    : $"input keycombination {string.Join(" ", codes)}";
            await ExecuteAsync(command, cancellationToken);
        }

        string caption = (hold == 0 ? $"已按下 {keys}。" : $"已按住 {keys} {hold} 毫秒后松开。") +
                         DescribeFocusChange(focusBeforeName, await GetFocusNameAsync(cancellationToken));
        await ReportActionAsync(null, null, caption, windows);
    }

    public partial async Task TypeText(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException("输入文本不能为空", nameof(text));

        HashSet<string> windows = await CaptureActionWindowsAsync(cancellationToken);
        if (IsAscii(text))
            await TypeAsciiAsync(text, cancellationToken);
        else
            await TypeUnicodeAsync(text, cancellationToken);
        await ReportActionAsync(null, null, $"已向当前焦点输入 {text.Length} 个字符。", windows);
    }

    public partial async Task ListWindows()
    {
        List<VisibleWindow> windows = await GetWindowsAsync(DestroyCancellationToken);
        string focus = await GetFocusDescriptionAsync(DestroyCancellationToken);
        List<string> lines = new();
        foreach (VisibleWindow window in windows)
        {
            if (window.Visible == false)
                continue;
            string mark = focus.Contains(window.Id, StringComparison.OrdinalIgnoreCase) ||
                          focus.Contains(window.Name, StringComparison.OrdinalIgnoreCase)
                ? " [前台]"
                : "";
            lines.Add($"{window.Id} | {window.Name} | ({window.Rect.Left},{window.Rect.Top})-({window.Rect.Right},{window.Rect.Bottom}){mark}");
        }
        interactor.Poke("可见窗口：\n" + string.Join("\n", lines) + "\n当前焦点：" + focus);
    }

    public partial async Task FocusWindow(string title, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("窗口标题不能为空", nameof(title));

        List<VisibleWindow> windows = await GetWindowsAsync(cancellationToken);
        VisibleWindow? target = null;
        foreach (VisibleWindow window in windows)
        {
            if (window.Name.Contains(title, StringComparison.OrdinalIgnoreCase) == false)
                continue;
            if (target == null || (target.Visible == false && window.Visible))
                target = window;
        }
        if (target == null)
            throw new InvalidOperationException($"没有找到名称包含“{title}”的窗口");

        string? package = GetPackage(target.Name);
        if (package == null)
            throw new InvalidOperationException($"无法从窗口“{target.Name}”解析出应用包名");

        VisibleWindow? focused = await GetFocusedWindowAsync(cancellationToken);
        if (IsTarget(focused) == false)
        {
            string? component = GetComponent(target.Name);
            if (component != null)
            {
                try
                {
                    await ExecuteAsync($"am start -n {Quote(component)}", cancellationToken);
                }
                catch (InvalidOperationException)
                {
                    await ExecuteAsync($"monkey -p {package} -c android.intent.category.LAUNCHER 1", cancellationToken);
                }
            }
            else
            {
                await ExecuteAsync($"monkey -p {package} -c android.intent.category.LAUNCHER 1", cancellationToken);
            }

            long deadline = Environment.TickCount64 + 3000;
            do
            {
                await Task.Delay(150, cancellationToken);
                focused = await GetFocusedWindowAsync(cancellationToken);
            } while (IsTarget(focused) == false && Environment.TickCount64 < deadline);
        }
        if (IsTarget(focused) == false)
            throw new InvalidOperationException($"切换窗口“{title}”失败，当前焦点：{focused?.Name ?? "未知"}");

        Size screenSize = alifeApplication.GetScreenSize();
        Rectangle screenRect = new(0, 0, screenSize.Width, screenSize.Height);
        Rectangle region = Rectangle.Intersect(focused?.Rect ?? target.Rect, screenRect);
        if (region.Width < 6 || region.Height < 6)
            region = screenRect;
        await ReportActionAsync(
            null,
            null,
            $"已切到窗口“{target.Name}”。\n窗口 Rect：左上 ({region.X},{region.Y})，尺寸 {region.Width}×{region.Height}",
            await CaptureActionWindowsAsync(cancellationToken),
            region);

        bool IsTarget(VisibleWindow? window)
        {
            if (window == null)
                return false;
            string? targetComponent = GetComponent(target.Name);
            string? currentComponent = GetComponent(window.Name);
            if (targetComponent != null && currentComponent != null)
                return currentComponent == targetComponent;
            return GetPackage(window.Name) == package;
        }
    }

    protected override Task OnStart()
    {
        functionCaller.ChatCalledAsync += FlushPendingReportAsync;
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        functionCaller.ChatCalledAsync -= FlushPendingReportAsync;
        ClearPendingReport();
        return Task.CompletedTask;
    }

    const int SettleMilliseconds = 700;
    const int TextChunkLength = 200;

    static readonly Regex WindowHeaderPattern = new(@"Window\{([0-9a-f]+) u\d+ (.+)\}:", RegexOptions.Compiled);
    static readonly Regex FramePattern = new(@"frame=\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]", RegexOptions.Compiled);
    static readonly Regex FocusPattern = new(@"Window\{([0-9a-f]+) u\d+ (.+)\}", RegexOptions.Compiled);
    static readonly Regex InputWindowPattern = new(
        @"^\s+\d+: name=(?<name>.+?), id=\d+, displayId=0, inputConfig=(?<config>[^,]+), samsungFlags=[^,]+, alpha=(?<alpha>[0-9.]+), frame=\[(?<fl>-?\d+),(?<ft>-?\d+)\]\[(?<fr>-?\d+),(?<fb>-?\d+)\], .*?touchableRegion=\[(?<rl>-?\d+),(?<rt>-?\d+)\]\[(?<rr>-?\d+),(?<rb>-?\d+)\]",
        RegexOptions.Compiled);
    static readonly Regex FocusWindowPattern = new(@"^\s+displayId=0, name='(?<name>[^']+)'", RegexOptions.Compiled);
    static readonly string[] SystemWindowMarkers = [
        "com.android.systemui",
        "NavigationBar",
        "StatusBar",
        "NotificationShade",
        "InputMethod",
        "PopupWindow",
        "Toast",
        "wallpaper",
        "ShellDropTarget",
        "Bouncer",
        "Lockscreen",
        "RecentsTransitionOverlay",
        "com.sec.android.app.launcher",
        "com.android.launcher",
    ];

    sealed record PendingReport(Point? Marker, Point? EndMarker, Rectangle? Region, HashSet<string> Windows);
    sealed record VisibleWindow(string Id, string Name, Rectangle Rect, bool Visible, bool IsInputMethod);
    sealed record InputWindow(string Name, Rectangle Rect, Rectangle TouchableRegion, double Alpha);

    readonly object pendingReportLock = new();
    PendingReport? pendingReport;

    Task ReportActionAsync(Point? marker, Point? endMarker, string caption, HashSet<string> windows, Rectangle? region = null)
    {
        lock (pendingReportLock)
            pendingReport = new PendingReport(marker, endMarker, region, windows);
        interactor.Poke(caption);
        return Task.CompletedTask;
    }

    async Task FlushPendingReportAsync()
    {
        PendingReport? report;
        lock (pendingReportLock)
        {
            report = pendingReport;
            pendingReport = null;
        }
        if (report == null)
            return;

        using Bitmap screen = await CaptureAfterActionAsync();
        Rectangle screenRect = new(0, 0, screen.Width, screen.Height);
        List<VisibleWindow> windows = await GetWindowsAsync(DestroyCancellationToken);
        Rectangle? newWindowRegion = DetectNewWindow(report.Windows, windows, screenRect);
        Rectangle captureRegion = Rectangle.Intersect(newWindowRegion ?? report.Region ?? lastViewRegion ?? screenRect, screenRect);
        if (captureRegion.Width < 6 || captureRegion.Height < 6)
            captureRegion = screenRect;
        lastViewRegion = captureRegion;

        using Bitmap view = ScreenAnnotation.Render(screen, captureRegion, report.Marker, report.EndMarker);
        string path = SaveImage(view);
        string description = newWindowRegion.HasValue
            ? $"检测到新窗口，已自动切换观察区域。\n{ScreenAnnotation.Describe(captureRegion)}"
            : ScreenAnnotation.Describe(captureRegion);
        interactor.Poke(description);
        AlifeContentQueue.Add(new ImageContent(File.ReadAllBytes(path), "image/jpeg"), true);
    }

    void ClearPendingReport()
    {
        lock (pendingReportLock)
            pendingReport = null;
    }

    async Task<HashSet<string>> CaptureActionWindowsAsync(CancellationToken cancellationToken)
    {
        HashSet<string> windows = new();
        foreach (VisibleWindow window in await GetWindowsAsync(cancellationToken))
        {
            if (window.Visible && window.IsInputMethod == false && IsSystemWindow(window.Name) == false)
                windows.Add(window.Id);
        }
        return windows;
    }

    static Rectangle? DetectNewWindow(HashSet<string> before, List<VisibleWindow> after, Rectangle screenRect)
    {
        Rectangle? largestNewWindow = null;
        foreach (VisibleWindow window in after)
        {
            if (window.Visible == false || window.IsInputMethod || before.Contains(window.Id) || IsSystemWindow(window.Name))
                continue;
            Rectangle rect = Rectangle.Intersect(window.Rect, screenRect);
            if (rect.Width < 6 || rect.Height < 6)
                continue;
            if (largestNewWindow == null ||
                (long)rect.Width * rect.Height > (long)largestNewWindow.Value.Width * largestNewWindow.Value.Height)
                largestNewWindow = rect;
        }
        return largestNewWindow;
    }

    async Task<List<VisibleWindow>> GetWindowsAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window windows | grep -E '^  Window #|^    Frames:|isVisible=|mIsImWindow=true'", cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"读取 Android 窗口失败：{result.Output.Trim()}");

        Size screenSize = alifeApplication.GetScreenSize();
        Rectangle screenRect = new(0, 0, screenSize.Width, screenSize.Height);
        List<VisibleWindow> windows = new();
        string? id = null;
        string? name = null;
        Rectangle? frame = null;
        bool visible = false;
        bool isInputMethod = false;
        foreach (string line in result.Output.Split('\n'))
        {
            if (line.StartsWith("  Window #", StringComparison.Ordinal))
            {
                Flush();
                Match header = WindowHeaderPattern.Match(line);
                if (header.Success)
                {
                    id = header.Groups[1].Value;
                    name = header.Groups[2].Value;
                }
                continue;
            }
            if (line.Contains("Frames:", StringComparison.Ordinal))
            {
                Match match = FramePattern.Match(line);
                if (match.Success)
                {
                    frame = Rectangle.FromLTRB(
                        int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
                        int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture));
                }
                continue;
            }
            if (line.Contains("isVisible=true", StringComparison.Ordinal))
                visible = true;
            if (line.Contains("mIsImWindow=true", StringComparison.Ordinal))
                isInputMethod = true;
        }
        Flush();
        return windows;

        void Flush()
        {
            if (id != null && name != null)
            {
                Rectangle rect = frame.HasValue ? Rectangle.Intersect(frame.Value, screenRect) : screenRect;
                if (rect.Width < 6 || rect.Height < 6)
                    rect = screenRect;
                windows.Add(new VisibleWindow(id, name, rect, visible, isInputMethod));
            }
            id = null;
            name = null;
            frame = null;
            visible = false;
            isInputMethod = false;
        }
    }

    async Task<VisibleWindow?> GetFocusedWindowAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window | grep -E 'mCurrentFocus|mFocusedApp'", cancellationToken);
        Match match = FocusPattern.Match(result.Output);
        if (match.Success == false)
            return null;

        string id = match.Groups[1].Value;
        foreach (VisibleWindow window in await GetWindowsAsync(cancellationToken))
        {
            if (window.Id == id)
                return window;
        }
        Size screenSize = alifeApplication.GetScreenSize();
        return new VisibleWindow(id, match.Groups[2].Value, new Rectangle(0, 0, screenSize.Width, screenSize.Height), true, false);
    }

    static async Task<string?> GetFocusNameAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window | grep -E 'mCurrentFocus|mFocusedApp'", cancellationToken);
        Match match = FocusPattern.Match(result.Output);
        return match.Success ? match.Groups[2].Value : null;
    }

    async Task<(InputWindow? Hit, string? FocusName)> HitTestWindowAsync(Point point, CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys input", cancellationToken);
        if (result.ExitCode != 0)
            return (null, null);

        string? focusName = null;
        bool inFocusedWindows = false;
        bool inDisplay = false;
        foreach (string line in result.Output.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed == "FocusedWindows:")
            {
                inFocusedWindows = true;
                continue;
            }
            if (inFocusedWindows)
            {
                if (trimmed.StartsWith("FocusRequests:", StringComparison.Ordinal))
                {
                    inFocusedWindows = false;
                    continue;
                }
                if (focusName == null)
                {
                    Match focusMatch = FocusWindowPattern.Match(line);
                    if (focusMatch.Success)
                        focusName = focusMatch.Groups["name"].Value;
                }
                continue;
            }
            if (line.StartsWith("  Display:", StringComparison.Ordinal))
            {
                if (inDisplay)
                    break;
                inDisplay = trimmed == "Display: 0";
                continue;
            }
            if (inDisplay == false)
                continue;

            Match match = InputWindowPattern.Match(line);
            if (match.Success == false)
                continue;
            string config = match.Groups["config"].Value;
            if (config.Contains("NOT_TOUCHABLE", StringComparison.Ordinal) ||
                config.Contains("NOT_VISIBLE", StringComparison.Ordinal) ||
                config.Contains("NO_INPUT_CHANNEL", StringComparison.Ordinal) ||
                config.Contains("SPY", StringComparison.Ordinal))
                continue;

            Rectangle region = Rectangle.FromLTRB(
                int.Parse(match.Groups["rl"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["rt"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["rr"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["rb"].Value, CultureInfo.InvariantCulture));
            if (region.Contains(point) == false)
                continue;

            Rectangle frame = Rectangle.FromLTRB(
                int.Parse(match.Groups["fl"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["ft"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["fr"].Value, CultureInfo.InvariantCulture),
                int.Parse(match.Groups["fb"].Value, CultureInfo.InvariantCulture));
            double alpha = double.Parse(match.Groups["alpha"].Value, CultureInfo.InvariantCulture);
            return (new InputWindow(match.Groups["name"].Value, frame, region, alpha), focusName);
        }
        return (null, focusName);
    }

    static bool IsSameWindow(string hitName, string? focusName)
    {
        return focusName != null &&
            (hitName.Equals(focusName, StringComparison.OrdinalIgnoreCase) ||
             hitName.Contains(focusName, StringComparison.OrdinalIgnoreCase));
    }

    static async Task<string> GetFocusDescriptionAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "dumpsys window | grep -E 'mCurrentFocus|mFocusedApp'", cancellationToken);
        string output = result.Output.Trim();
        return output.Length == 0 ? "未知" : output;
    }

    static bool IsSystemWindow(string name)
    {
        foreach (string marker in SystemWindowMarkers)
        {
            if (name.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    static string? GetPackage(string windowName)
    {
        int slash = windowName.IndexOf('/');
        string package = slash > 0 ? windowName[..slash] : windowName;
        return package.Contains('.') ? package : null;
    }

    static string? GetComponent(string windowName)
    {
        return windowName.Contains('/') && windowName.Contains(' ') == false ? windowName : null;
    }

    static Point RequireScreenPoint(Size screen, int x, int y, string label)
    {
        if (x < 0 || y < 0 || x >= screen.Width || y >= screen.Height)
            throw new ArgumentOutOfRangeException(nameof(x), $"{label} ({x},{y}) 超出屏幕范围 {screen.Width}×{screen.Height}；坐标必须用屏幕物理像素");
        return new Point(x, y);
    }

    static async Task<Bitmap> CaptureScreenAsync(CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(
            "screencap -p | base64 -w0", cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Android 截图失败：{result.Output.Trim()}");

        string base64 = result.Output.Trim();
        if (base64.Length == 0)
            throw new InvalidOperationException("Android 截图失败：没有返回图片数据");
        byte[] bytes = Convert.FromBase64String(base64);
        return BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length)
               ?? throw new InvalidOperationException("Android 截图解码失败");
    }

    static async Task<Bitmap> CaptureAfterActionAsync()
    {
        await Task.Delay(SettleMilliseconds);
        return await CaptureScreenAsync(CancellationToken.None);
    }

    static async Task ExecuteAsync(string command, CancellationToken cancellationToken)
    {
        AndroidAlifePlatform.ShellResult result = await AndroidAlifePlatform.ExecuteShellAsync(command, cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Android Shell 命令失败（退出码 {result.ExitCode}）：{result.Output.Trim()}");
    }

    static string SaveImage(Bitmap bitmap)
    {
        string path = Path.Combine(AlifePath.TempFolderPath, $"computer_use_{Guid.NewGuid():N}.jpg");
        using FileStream stream = File.Create(path);
        bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 85, stream);
        return path;
    }

    static bool IsAscii(string text)
    {
        foreach (char character in text)
        {
            if (character > 127)
                return false;
        }
        return true;
    }

    static async Task TypeAsciiAsync(string text, CancellationToken cancellationToken)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            string line = lines[lineIndex];
            for (int start = 0; start < line.Length; start += TextChunkLength)
            {
                int length = Math.Min(TextChunkLength, line.Length - start);
                string chunk = line.Substring(start, length).Replace(" ", "%s", StringComparison.Ordinal);
                await ExecuteAsync($"input text {Quote(chunk)}", cancellationToken);
            }
            if (lineIndex < lines.Length - 1)
                await ExecuteAsync("input keyevent KEYCODE_ENTER", cancellationToken);
        }
    }

    static async Task TypeUnicodeAsync(string text, CancellationToken cancellationToken)
    {
        ClipboardManager clipboard = (ClipboardManager)global::Android.App.Application.Context
            .GetSystemService(Context.ClipboardService)!;
        clipboard.PrimaryClip = ClipData.NewPlainText("Alife", text);
        await Task.Delay(100, cancellationToken);
        await ExecuteAsync("input keycombination KEYCODE_CTRL_LEFT KEYCODE_V", cancellationToken);
    }

    static string Quote(string value)
    {
        return "'" + value.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";
    }

    static string GetKeyCode(string name)
    {
        string key = name.ToLowerInvariant();
        return key switch {
            "ctrl" or "control" => "KEYCODE_CTRL_LEFT",
            "alt" => "KEYCODE_ALT_LEFT",
            "shift" => "KEYCODE_SHIFT_LEFT",
            "win" or "meta" => "KEYCODE_META_LEFT",
            "enter" or "return" => "KEYCODE_ENTER",
            "esc" or "escape" => "KEYCODE_ESCAPE",
            "tab" => "KEYCODE_TAB",
            "space" => "KEYCODE_SPACE",
            "backspace" => "KEYCODE_DEL",
            "delete" or "del" => "KEYCODE_FORWARD_DEL",
            "insert" => "KEYCODE_INSERT",
            "up" => "KEYCODE_DPAD_UP",
            "down" => "KEYCODE_DPAD_DOWN",
            "left" => "KEYCODE_DPAD_LEFT",
            "right" => "KEYCODE_DPAD_RIGHT",
            "home" => "KEYCODE_HOME",
            "end" => "KEYCODE_MOVE_END",
            "pageup" => "KEYCODE_PAGE_UP",
            "pagedown" => "KEYCODE_PAGE_DOWN",
            "back" => "KEYCODE_BACK",
            "menu" => "KEYCODE_MENU",
            "volumeup" => "KEYCODE_VOLUME_UP",
            "volumedown" => "KEYCODE_VOLUME_DOWN",
            "power" => "KEYCODE_POWER",
            "camera" => "KEYCODE_CAMERA",
            "search" => "KEYCODE_SEARCH",
            "recents" or "appswitch" => "KEYCODE_APP_SWITCH",
            _ => GetLetterOrFunctionKey(key)
        };
    }

    static string GetLetterOrFunctionKey(string key)
    {
        if (key.Length == 1)
        {
            char character = char.ToUpperInvariant(key[0]);
            if (character is >= 'A' and <= 'Z')
                return "KEYCODE_" + character;
            if (character is >= '0' and <= '9')
                return "KEYCODE_" + character;
        }
        if (key.Length is 2 or 3 && key[0] == 'f' &&
            int.TryParse(key[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) &&
            number is >= 1 and <= 12)
            return "KEYCODE_F" + number.ToString(CultureInfo.InvariantCulture);
        if (key.StartsWith("keycode_", StringComparison.Ordinal))
            return key.ToUpperInvariant();
        throw new ArgumentException($"无法识别的按键：{key}");
    }
}
#endif
