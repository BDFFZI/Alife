#if WINDOWS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Function.Language.OpenAI;
using Alife.Function.Vision;
using Microsoft.SemanticKernel;

namespace Alife.Function.ComputerUse;

public partial class ComputerUseService
{
    public partial async Task ObserveScreen(int x, int y, int width, int height, int delaySeconds, CancellationToken cancellationToken)
    {
        await Task.Delay(Math.Clamp(delaySeconds, 0, 30) * 1000, cancellationToken);
        using Bitmap screen = await CaptureScreenAsync();
        Rectangle region = ScreenAnnotation.NormalizeRegion(screen.Size, x, y, width, height);
        using Bitmap view = ScreenAnnotation.Render(screen, region, alifeApplication.GetCursorPosition());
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
        if (button is not (MouseButton.Left or MouseButton.Right or MouseButton.Middle))
            throw new ArgumentOutOfRangeException(nameof(button), "点击按钮必须是 Left、Right 或 Middle");
        if (clickCount < 1)
            throw new ArgumentOutOfRangeException(nameof(clickCount), "点击次数至少为 1");

        Size screenSize = alifeApplication.GetScreenSize();
        Point point = RequireScreenPoint(screenSize, x, y, "点击坐标");
        int hold = Math.Clamp(holdMilliseconds, 0, 30000);
        await AcquireInputAsync(cancellationToken);
        nint foreground = GetForegroundWindow();
        string foregroundName = GetWindowTitle(foreground);
        WindowHit? hit = await ActivateWindowAtAsync(point, cancellationToken);
        HashSet<nint> windows = CaptureVisibleWindows();
        for (int index = 0; index < clickCount; index++)
        {
            EnsureUserHandsOff();
            await ClickAsync(point.X, point.Y, button, hold, cancellationToken);
            if (index < clickCount - 1)
                await Task.Delay(80, cancellationToken);
        }

        string warning = DescribeClickTarget(hit, foregroundName, GetWindowTitle(GetForegroundWindow()));
        await ReportActionAsync(point, null, $"已完成 {clickCount} 次点击。{warning}", windows);
    }

    public partial async Task TypeText(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text))
            throw new ArgumentException("输入文本不能为空", nameof(text));

        await AcquireInputAsync(cancellationToken);
        await WaitForStableForegroundAsync(cancellationToken);
        HashSet<nint> windows = CaptureVisibleWindows();
        await SendTextAsync(text, cancellationToken);
        await ReportActionAsync(null, null, $"已向当前焦点窗口输入 {text.Length} 个字符。", windows);
    }

    public partial async Task MouseMove(
        int fromX, int fromY, int toX, int toY,
        MouseButton holdButton, int holdMilliseconds, CancellationToken cancellationToken)
    {
        RequirePreciseObservationRegion();
        if (holdButton is not (MouseButton.None or MouseButton.Left or MouseButton.Right or MouseButton.Middle))
            throw new ArgumentOutOfRangeException(nameof(holdButton));

        int duration = Math.Clamp(holdMilliseconds, 0, 30000);
        Size screenSize = alifeApplication.GetScreenSize();
        Point start = RequireScreenPoint(screenSize, fromX, fromY, "移动起点");
        Point end = RequireScreenPoint(screenSize, toX, toY, "移动终点");
        await AcquireInputAsync(cancellationToken);
        string focusBeforeName = GetWindowTitle(GetForegroundWindow());
        HashSet<nint> windows = CaptureVisibleWindows();
        if (holdButton == MouseButton.None)
        {
            EnsureUserHandsOff();
            MoveCursor(start.X, start.Y);
            await MovePathAsync(start.X, start.Y, end.X, end.Y, duration, cancellationToken);
            await ReportActionAsync(
                null,
                null,
                "已完成鼠标移动。" + DescribeFocusChange(focusBeforeName, GetWindowTitle(GetForegroundWindow())),
                windows);
            return;
        }

        EnsureUserHandsOff();
        await DragAsync(start.X, start.Y, end.X, end.Y, holdButton, duration, cancellationToken);
        await ReportActionAsync(
            start,
            end,
            "已完成拖拽。" + DescribeFocusChange(focusBeforeName, GetWindowTitle(GetForegroundWindow())),
            windows);
    }

    public partial async Task MouseScroll(
        int x, int y, int down, int right, CancellationToken cancellationToken)
    {
        RequirePreciseObservationRegion();
        Size screenSize = alifeApplication.GetScreenSize();
        Point point = RequireScreenPoint(screenSize, x, y, "滚动位置");
        await AcquireInputAsync(cancellationToken);
        HashSet<nint> windows = CaptureVisibleWindows();
        EnsureUserHandsOff();
        MoveCursor(point.X, point.Y);
        SendWheel(down, right);

        await ReportActionAsync(null, null, $"已滚动：纵向 {down} 格，横向 {right} 格。", windows);
    }

    public partial async Task PressKey(string keys, int holdMilliseconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keys))
            throw new ArgumentException("按键不能为空", nameof(keys));

        await AcquireInputAsync(cancellationToken);
        string focusBeforeName = GetWindowTitle(GetForegroundWindow());
        HashSet<nint> windows = CaptureVisibleWindows();
        int hold = Math.Clamp(holdMilliseconds, MinKeyHoldMilliseconds, 30000);
        foreach (string sequence in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            EnsureUserHandsOff();
            await SendChordAsync(sequence, hold, cancellationToken);
        }
        string caption = (holdMilliseconds == 0 ? $"已按下 {keys}。" : $"已按住 {keys} {hold} 毫秒后松开。") +
                         DescribeFocusChange(focusBeforeName, GetWindowTitle(GetForegroundWindow()));
        await ReportActionAsync(null, null, caption, windows);
    }

    public partial Task ListWindows()
    {
        nint foreground = GetForegroundWindow();
        List<string> lines = new();
        foreach ((nint handle, string title, Rect rect) in VisibleWindows())
        {
            string mark = handle == foreground ? " [前台]" : "";
            lines.Add($"{(long)handle:X} | {title} | ({rect.Left},{rect.Top})-({rect.Right},{rect.Bottom}){mark}");
        }
        interactor.Poke("可见顶层窗口：\n" + string.Join("\n", lines));
        return Task.CompletedTask;
    }

    public partial async Task FocusWindow(string title, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("窗口标题不能为空", nameof(title));

        nint target = 0;
        foreach ((nint handle, string windowTitle, _) in VisibleWindows())
        {
            if (windowTitle.Contains(title, StringComparison.OrdinalIgnoreCase) == false)
                continue;
            target = handle;
            break;
        }
        if (target == 0)
            throw new InvalidOperationException($"没有找到标题包含“{title}”的可见窗口");

        await AcquireInputAsync(cancellationToken);
        EnsureUserHandsOff();
        ActivateWindow();
        await Task.Delay(300, cancellationToken);
        if (GetForegroundWindow() != target)
        {
            EnsureUserHandsOff();
            await SendChordAsync("alt", 0, cancellationToken);
            ActivateWindow();
            await Task.Delay(300, cancellationToken);
        }
        if (GetForegroundWindow() != target)
            throw new InvalidOperationException($"切换窗口“{title}”失败");

        if (GetWindowRect(target, out Rect rect) == false)
            throw new InvalidOperationException($"读取窗口“{title}”的矩形失败");
        Rectangle windowRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        Size screenSize = alifeApplication.GetScreenSize();
        Rectangle captureRegion = Rectangle.Intersect(windowRect, new Rectangle(0, 0, screenSize.Width, screenSize.Height));
        if (captureRegion.Width < 6 || captureRegion.Height < 6)
            throw new InvalidOperationException($"窗口“{title}”不在屏幕可见范围内");
        lastViewRegion = captureRegion;

        await ReportActionAsync(
            null,
            null,
            $"已切到窗口“{title}”。\n窗口 Rect：左上 ({windowRect.X},{windowRect.Y})，尺寸 {windowRect.Width}×{windowRect.Height}",
            CaptureVisibleWindows(),
            captureRegion);

        void ActivateWindow()
        {
            if (IsIconic(target))
                ShowWindow(target, SwRestore);
            SetForegroundWindow(target);
            BringWindowToTop(target);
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

    const uint InputMouse = 0;
    const uint InputKeyboard = 1;
    const uint MouseEventLeftDown = 0x0002;
    const uint MouseEventLeftUp = 0x0004;
    const uint MouseEventRightDown = 0x0008;
    const uint MouseEventRightUp = 0x0010;
    const uint MouseEventMiddleDown = 0x0020;
    const uint MouseEventMiddleUp = 0x0040;
    const uint MouseEventWheel = 0x0800;
    const uint MouseEventHWheel = 0x1000;
    const uint KeyEventKeyUp = 0x0002;
    const uint KeyEventUnicode = 0x0004;
    const uint KeyEventExtended = 0x0001;
    const uint KeyStatePressedOrDown = 0x8001;
    const int WheelDelta = 120;
    const int SwRestore = 9;
    const int UserIdleMilliseconds = 2000;
    const int YieldTimeoutMilliseconds = 15000;
    const int KeyScanStart = 8;
    const int KeyScanEnd = 255;
    const int VkPacket = 0xE7;
    const int SettleMilliseconds = 700;
    const int TypeChunkLength = 16;
    const int TypeChunkDelayMilliseconds = 20;
    const int InputSettleMilliseconds = 50;
    const int MinKeyHoldMilliseconds = 50;
    const int WindowActivateMilliseconds = 150;
    const int ForegroundStableMilliseconds = 300;
    const int ForegroundTimeoutMilliseconds = 2500;
    const uint MonitorDefaultToPrimary = 1;
    const uint GaRoot = 2;

    sealed record PendingReport(Point? Marker, Point? EndMarker, Rectangle? Region, HashSet<nint> Windows);

    static uint lastOwnInputTick;
    static Point placedCursor;
    static bool hasPlacedCursor;
    readonly object pendingReportLock = new();
    PendingReport? pendingReport;

    Task ReportActionAsync(Point? marker, Point? endMarker, string caption, HashSet<nint> windows, Rectangle? region = null)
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
        Rectangle? newWindowRegion = DetectNewWindow(report.Windows, screenRect);
        Rectangle captureRegion = Rectangle.Intersect(newWindowRegion ?? report.Region ?? lastViewRegion ?? screenRect, screenRect);
        if (captureRegion.Width < 6 || captureRegion.Height < 6)
            captureRegion = screenRect;
        lastViewRegion = captureRegion;
        Point? cursor = report.Marker.HasValue ? null : alifeApplication.GetCursorPosition();
        using Bitmap view = ScreenAnnotation.Render(screen, captureRegion, cursor, report.Marker, report.EndMarker);
        string path = SaveImage(view);
        // 临时调试：把带点击/拖拽标记的截图另存到桌面，确认痕迹后删除。
        if (report.Marker.HasValue)
        {
            string debugDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "ComputerUseDebug");
            Directory.CreateDirectory(debugDirectory);
            string debugPath = Path.Combine(debugDirectory, $"{DateTime.Now:HHmmss_fff}_{Path.GetFileName(path)}");
            File.Copy(path, debugPath);
        }
        string description = newWindowRegion.HasValue
            ? $"检测到新窗口，已自动切换观察区域。\n{ScreenAnnotation.Describe(captureRegion)}"
            : ScreenAnnotation.Describe(captureRegion);
        // if (report.Marker.HasValue)
        // {
        //     description += report.EndMarker.HasValue
        //         ? "\n红色和蓝色准星为上次拖拽开始和结束位置"
        //         : "\n红色准星为上次点击位置";
        // }
        interactor.Poke(description);
        AlifeContentQueue.Add(new ImageContent(File.ReadAllBytes(path), "image/jpeg"), true);
    }

    void ClearPendingReport()
    {
        lock (pendingReportLock)
            pendingReport = null;
    }

    static HashSet<nint> CaptureVisibleWindows()
    {
        HashSet<nint> windows = new();
        foreach ((nint handle, _, _) in VisibleWindows())
            windows.Add(handle);
        return windows;
    }

    // 动作弹出新窗口时，若仍返回上次观察区域，AI 会看不到弹窗而误判点击失败。
    static Rectangle? DetectNewWindow(HashSet<nint> before, Rectangle screenRect)
    {
        Rectangle? largestNewWindow = null;
        foreach ((nint handle, _, Rect rect) in VisibleWindows())
        {
            if (before.Contains(handle))
                continue;
            Rectangle windowRect = Rectangle.Intersect(
                Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), screenRect);
            if (windowRect.Width < 6 || windowRect.Height < 6)
                continue;
            if (largestNewWindow == null ||
                (long)windowRect.Width * windowRect.Height > (long)largestNewWindow.Value.Width * largestNewWindow.Value.Height)
                largestNewWindow = windowRect;
        }
        return largestNewWindow;
    }

    static List<(nint Handle, string Title, Rect Rect)> VisibleWindows()
    {
        List<(nint Handle, string Title, Rect Rect)> windows = new();
        EnumWindows((handle, _) => {
            if (IsWindowVisible(handle) == false)
                return true;
            int length = GetWindowTextLengthW(handle);
            if (length == 0)
                return true;
            StringBuilder title = new(length + 1);
            GetWindowTextW(handle, title, title.Capacity);
            if (GetWindowRect(handle, out Rect rect) == false)
                return true;
            windows.Add((handle, title.ToString(), rect));
            return true;
        }, 0);
        return windows;
    }

    static string GetWindowTitle(nint handle)
    {
        int length = GetWindowTextLengthW(handle);
        if (length == 0)
            return $"0x{handle:X}";
        StringBuilder title = new(length + 1);
        GetWindowTextW(handle, title, title.Capacity);
        return title.ToString();
    }

    static Rectangle GetWindowRectangle(nint handle)
    {
        if (GetWindowRect(handle, out Rect rect) == false)
            return Rectangle.Empty;
        return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    static double GetWindowOpacity(nint handle)
    {
        const int GwlExStyle = -20;
        const uint WsExLayered = 0x00080000;
        const uint LwaAlpha = 0x00000002;
        if (((uint)GetWindowLong(handle, GwlExStyle) & WsExLayered) == 0)
            return 1;
        if (GetLayeredWindowAttributes(handle, out _, out byte alpha, out uint flags) == false)
            return 1;
        return (flags & LwaAlpha) != 0 ? alpha / 255.0 : 1;
    }

    static Point RequireScreenPoint(Size screen, int x, int y, string label)
    {
        if (x < 0 || y < 0 || x >= screen.Width || y >= screen.Height)
            throw new ArgumentOutOfRangeException(nameof(x), $"{label} ({x},{y}) 超出屏幕范围 {screen.Width}×{screen.Height}；坐标必须用屏幕物理像素");
        return new Point(x, y);
    }

    static void MoveCursor(int x, int y)
    {
        if (SetCursorPos(x, y) == false)
            throw new InvalidOperationException($"移动光标失败：{Marshal.GetLastWin32Error()}");
        lastOwnInputTick = (uint)Environment.TickCount;
        placedCursor = new Point(x, y);
        hasPlacedCursor = true;
    }

    static async Task<WindowHit?> ActivateWindowAtAsync(Point point, CancellationToken cancellationToken)
    {
        nint window = WindowFromPoint(new NativePoint { X = point.X, Y = point.Y });
        if (window == 0)
            return null;
        nint root = GetAncestor(window, GaRoot);
        if (root == 0)
            root = window;
        WindowHit hit = new(
            GetWindowTitle(root),
            GetWindowRectangle(root),
            GetWindowOpacity(root),
            root == GetForegroundWindow());
        if (hit.IsForeground)
            return hit;
        SetForegroundWindow(root);
        BringWindowToTop(root);
        await Task.Delay(WindowActivateMilliseconds, cancellationToken);
        return hit;
    }

    static async Task ClickAsync(int x, int y, MouseButton button, int holdMilliseconds, CancellationToken cancellationToken)
    {
        MoveCursor(x, y);
        await Task.Delay(InputSettleMilliseconds, cancellationToken);

        SendMouse(DownFlag(button));
        try
        {
            await HoldAsync(holdMilliseconds, null, cancellationToken);
        }
        finally
        {
            SendMouse(UpFlag(button));
        }
    }

    static void SendMouse(uint flag)
    {
        SendInputs([new Input {
            Type = InputMouse,
            Data = new InputUnion { Mouse = new MouseInput { Flags = flag } }
        }]);
    }

    static async Task DragAsync(int fromX, int fromY, int toX, int toY, MouseButton button, int durationMilliseconds, CancellationToken cancellationToken)
    {
        MoveCursor(fromX, fromY);
        await Task.Delay(InputSettleMilliseconds, cancellationToken);

        SendMouse(DownFlag(button));
        try
        {
            await MovePathAsync(fromX, fromY, toX, toY, durationMilliseconds, cancellationToken);
        }
        finally
        {
            SendMouse(UpFlag(button));
        }
    }

    static async Task MovePathAsync(int fromX, int fromY, int toX, int toY, int durationMilliseconds, CancellationToken cancellationToken)
    {
        int steps = Math.Max(1, durationMilliseconds / 16);
        long startTick = Environment.TickCount64;
        for (int step = 1; step <= steps; step++)
        {
            EnsureUserHandsOff();
            int x = fromX + (toX - fromX) * step / steps;
            int y = fromY + (toY - fromY) * step / steps;
            MoveCursor(x, y);
            long remaining = startTick + (long)durationMilliseconds * step / steps - Environment.TickCount64;
            if (remaining > 0)
                await Task.Delay((int)remaining, cancellationToken);
        }
    }

    static uint DownFlag(MouseButton button)
    {
        return button switch {
            MouseButton.Left => MouseEventLeftDown,
            MouseButton.Right => MouseEventRightDown,
            MouseButton.Middle => MouseEventMiddleDown,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
    }

    static uint UpFlag(MouseButton button)
    {
        return button switch {
            MouseButton.Left => MouseEventLeftUp,
            MouseButton.Right => MouseEventRightUp,
            MouseButton.Middle => MouseEventMiddleUp,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
    }

    static async Task SendTextAsync(string text, CancellationToken cancellationToken)
    {
        for (int start = 0; start < text.Length; start += TypeChunkLength)
        {
            EnsureUserHandsOff();
            int end = Math.Min(text.Length, start + TypeChunkLength);
            for (int index = start; index < end; index++)
            {
                char character = text[index];
                if (character == '\n')
                {
                    SendKey(0x0D);
                    continue;
                }
                if (character == '\r')
                    continue;

                SendUnicode(character, KeyEventUnicode);
                SendUnicode(character, KeyEventUnicode | KeyEventKeyUp);
            }
            if (end < text.Length)
                await Task.Delay(TypeChunkDelayMilliseconds, cancellationToken);
        }
    }

    static void SendKey(ushort virtualKey)
    {
        SendVirtualKey(virtualKey, 0);
        SendVirtualKey(virtualKey, KeyEventKeyUp);
        GetAsyncKeyState(virtualKey);
    }

    static void SendKeyboardInput(KeyboardInput keyboard)
    {
        SendInputs([new Input {
            Type = InputKeyboard,
            Data = new InputUnion { Keyboard = keyboard }
        }]);
    }

    static void SendInputs(Input[] inputs)
    {
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent != inputs.Length)
            throw new InvalidOperationException($"发送输入事件失败：{Marshal.GetLastWin32Error()}");
        lastOwnInputTick = (uint)Environment.TickCount;
    }

    static void SendUnicode(char character, uint flags)
    {
        SendKeyboardInput(new KeyboardInput { ScanCode = character, Flags = flags });
    }

    static void SendVirtualKey(ushort virtualKey, uint flags)
    {
        SendKeyboardInput(new KeyboardInput {
            VirtualKey = virtualKey,
            ScanCode = (ushort)MapVirtualKeyW(virtualKey, 0),
            Flags = flags
        });
    }

    static void SendWheel(int down, int right)
    {
        List<Input> inputs = new();
        if (down != 0)
            inputs.Add(new Input { Type = InputMouse, Data = new InputUnion { Mouse = new MouseInput { Flags = MouseEventWheel, MouseData = unchecked((uint)(-(long)down * WheelDelta)) } } });
        if (right != 0)
            inputs.Add(new Input { Type = InputMouse, Data = new InputUnion { Mouse = new MouseInput { Flags = MouseEventHWheel, MouseData = unchecked((uint)((long)right * WheelDelta)) } } });
        if (inputs.Count == 0)
            return;
        SendInputs(inputs.ToArray());
    }

    static async Task HoldAsync(int milliseconds, List<ushort>? ignoredKeys, CancellationToken cancellationToken)
    {
        long endTick = Environment.TickCount64 + milliseconds;
        while (true)
        {
            long remaining = endTick - Environment.TickCount64;
            if (remaining <= 0)
                return;
            EnsureUserHandsOff(ignoredKeys);
            await Task.Delay((int)Math.Min(100, remaining), cancellationToken);
        }
    }

    static async Task SendChordAsync(string chord, int holdMilliseconds, CancellationToken cancellationToken)
    {
        List<ushort> keys = new();
        foreach (string part in chord.Split('+', StringSplitOptions.RemoveEmptyEntries))
            keys.Add(GetVirtualKey(part));
        if (keys.Count == 0)
            throw new ArgumentException("按键组合不能为空", nameof(chord));

        List<ushort> pressedKeys = new();
        try
        {
            foreach (ushort key in keys)
            {
                SendVirtualKey(key, IsExtendedKey(key) ? KeyEventExtended : 0);
                pressedKeys.Add(key);
            }

            await HoldAsync(holdMilliseconds, keys, cancellationToken);
        }
        finally
        {
            for (int index = pressedKeys.Count - 1; index >= 0; index--)
                SendVirtualKey(pressedKeys[index], KeyEventKeyUp | (IsExtendedKey(pressedKeys[index]) ? KeyEventExtended : 0));
            foreach (ushort key in pressedKeys)
                GetAsyncKeyState(key);
        }
    }

    static ushort GetVirtualKey(string name)
    {
        string key = name.ToLowerInvariant();
        return key switch {
            "ctrl" or "control" => 0x11,
            "alt" => 0x12,
            "shift" => 0x10,
            "win" => 0x5B,
            "enter" or "return" => 0x0D,
            "esc" or "escape" => 0x1B,
            "tab" => 0x09,
            "space" => 0x20,
            "backspace" => 0x08,
            "delete" or "del" => 0x2E,
            "insert" => 0x2D,
            "up" => 0x26,
            "down" => 0x28,
            "left" => 0x25,
            "right" => 0x27,
            "home" => 0x24,
            "end" => 0x23,
            "pageup" => 0x21,
            "pagedown" => 0x22,
            _ => GetLetterOrFunctionKey(key)
        };
    }

    static ushort GetLetterOrFunctionKey(string key)
    {
        if (key.Length == 1)
            return char.ToUpperInvariant(key[0]);
        if (key.Length is 2 or 3 && key[0] == 'f' && int.TryParse(key[1..], out int number) && number is >= 1 and <= 12)
            return (ushort)(0x70 + number - 1);
        throw new ArgumentException($"无法识别的按键：{key}");
    }

    static bool IsExtendedKey(ushort key)
    {
        return key is 0x25 or 0x26 or 0x27 or 0x28 or 0x23 or 0x24 or 0x21 or 0x22 or 0x2D or 0x2E;
    }

    static async Task<Bitmap> CaptureAfterActionAsync()
    {
        await Task.Delay(SettleMilliseconds);
        return await CaptureScreenAsync();
    }

    static async Task<Bitmap> CaptureScreenAsync()
    {
        nint monitor = MonitorFromPoint(new NativePoint(), MonitorDefaultToPrimary);
        return await WindowCaptureHelper.CaptureFullscreenAsync(monitor);
    }

    static async Task AcquireInputAsync(CancellationToken cancellationToken)
    {
        for (int waited = 0; waited <= YieldTimeoutMilliseconds; waited += 200)
        {
            LastInputInfo info = new() { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            GetLastInputInfo(ref info);
            if (info.Time == lastOwnInputTick)
                break;
            if (unchecked((uint)Environment.TickCount - info.Time) >= UserIdleMilliseconds)
                break;
            if (waited == YieldTimeoutMilliseconds)
                throw new InvalidOperationException("使用者正在操作电脑，本次操作已取消，请稍后重试");
            await Task.Delay(200, cancellationToken);
        }

        await Task.Delay(InputSettleMilliseconds, cancellationToken);
        hasPlacedCursor = false;
        for (int key = KeyScanStart; key < KeyScanEnd; key++)
            GetAsyncKeyState(key);
    }

    static async Task WaitForStableForegroundAsync(CancellationToken cancellationToken)
    {
        nint foreground = GetForegroundWindow();
        long stableSince = Environment.TickCount64;
        long deadline = stableSince + ForegroundTimeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            await Task.Delay(50, cancellationToken);
            nint current = GetForegroundWindow();
            if (current != foreground)
            {
                foreground = current;
                stableSince = Environment.TickCount64;
                continue;
            }
            if (Environment.TickCount64 - stableSince >= ForegroundStableMilliseconds)
                return;
        }
    }

    static void EnsureUserHandsOff(List<ushort>? ignoredKeys = null)
    {
        if (hasPlacedCursor && GetCursorPos(out Point cursor) &&
            (Math.Abs(cursor.X - placedCursor.X) > 2 || Math.Abs(cursor.Y - placedCursor.Y) > 2))
            throw new InvalidOperationException("检测到使用者移动了鼠标，已立刻中止，未继续执行后续输入");

        for (int key = KeyScanStart; key < KeyScanEnd; key++)
        {
            short state = GetAsyncKeyState(key);
            // KEYEVENTF_UNICODE 注入会把 VK_PACKET 标记为刚按下，它不是真实按键。
            if (key == VkPacket || (ignoredKeys != null && ignoredKeys.Contains(NormalizeKey((ushort)key))))
                continue;
            if ((state & KeyStatePressedOrDown) != 0)
                throw new InvalidOperationException($"检测到使用者按下了键盘（VK 0x{key:X2}），已立刻中止，未继续执行后续输入");
        }
    }

    // 注入通用修饰键时，GetAsyncKeyState 报的是左右具体码，统一回通用码再比对。
    static ushort NormalizeKey(ushort key)
    {
        return key switch {
            0xA0 or 0xA1 => 0x10,
            0xA2 or 0xA3 => 0x11,
            0xA4 or 0xA5 => 0x12,
            0x5B or 0x5C => 0x5B,
            _ => key
        };
    }

    static string SaveImage(Bitmap bitmap)
    {
        string path = Path.Combine(AlifePath.TempFolderPath, $"computer_use_{Guid.NewGuid():N}.jpg");
        bitmap.Save(path, ImageFormat.Jpeg);
        return path;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint
    {
        public int X;
        public int Y;
    }

    delegate bool EnumWindowsProc(nint handle, nint parameter);

    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(nint handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextW(nint handle, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextLengthW(nint handle);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(nint handle, out Rect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(nint handle, int index);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool GetLayeredWindowAttributes(nint handle, out uint colorKey, out byte alpha, out uint flags);

    [DllImport("user32.dll")]
    static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern nint WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    static extern nint GetAncestor(nint handle, uint flags);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint handle);

    [DllImport("user32.dll")]
    static extern bool BringWindowToTop(nint handle);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(nint handle, int command);

    [DllImport("user32.dll")]
    static extern bool IsIconic(nint handle);

    [DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    static extern nint MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint inputCount, Input[] inputs, int inputSize);
}
#endif


