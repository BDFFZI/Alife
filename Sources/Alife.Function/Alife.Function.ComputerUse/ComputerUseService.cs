using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Microsoft.SemanticKernel;

namespace Alife.Function.ComputerUse;

[Module("键鼠操作",
    "让 AI 查看屏幕、按截图坐标操作鼠标键盘。",
    defaultCategory: "Alife 官方/实用工具")]
public partial class ComputerUseService(
    XmlFunctionCaller functionCaller,
    Interactor<ComputerUseService> interactor,
    IAlifeApplication alifeApplication) :
    ChatBehaviour
{
    public enum MouseButton
    {
        Left,
        Right,
        Middle,
        None
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("列出当前可见的顶层窗口：标题、矩形、是否前台")]
    public partial Task ListWindows();

    [XmlFunction(FunctionMode.OneShot)]
    [Description("按标题片段把窗口切到前台")]
    public partial Task FocusWindow([Description("窗口标题或其中一段")] string title, CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查看全屏截图")]
    public partial Task Screenshot(int delaySeconds = 0, CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("放大查看全屏截图中的指定区域。")]
    public partial Task Zoom(int x, int y, int width, int height, CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟鼠标点击")]
    public partial Task MouseClick(int x, int y, MouseButton button = MouseButton.Left, int holdMilliseconds = 60, int clickCount = 1,
        CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟鼠标移动拖拽")]
    public partial Task MouseMove(int fromX, int fromY, int toX, int toY, MouseButton holdButton = MouseButton.None, int holdMilliseconds = 500,
        CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟鼠标滚轮")]
    public partial Task MouseScroll(int x, int y, [Description("向下滚动格数，可负")] int down = 3, [Description("向右滚动格数，可负")] int right = 0,
        CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟键盘按键，可以组合，`+`表示一起按，空格表示依次按")]
    public partial Task PressKey([Description("组合键文本，如：`enter`、`ctrl+a delete`")] string keys, int holdMilliseconds = 0,
        CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("尝试向焦点窗口输入文本（注意如果有多个输入框，注意先让目标输入框聚焦）")]
    public partial Task TypeText(string text, CancellationToken cancellationToken = default);

    const string ImageInputDisabled = "当前语言模型未启用图片输入";

    sealed record WindowHit(string Name, Rectangle Rect, double Opacity, bool IsForeground);

    static string DescribeClickTarget(WindowHit? hit, string? foregroundName, string? focusAfterName)
    {
        List<string> lines = new();
        if (hit == null)
        {
            lines.Add("警告：点击坐标没有命中任何窗口。");
        }
        else if (hit.IsForeground == false)
        {
            string target = $"警告：点击坐标实际命中窗口“{hit.Name}”（Rect：{hit.Rect.X},{hit.Rect.Y} {hit.Rect.Width}×{hit.Rect.Height}，不透明度 {hit.Opacity:P0}）";
            if (foregroundName == null)
                lines.Add(target + "。");
            else
                lines.Add($"{target}，不是当前前台窗口“{foregroundName}”。如果这不是预期目标，说明点击被其他窗口遮挡。");
            if (hit.Opacity <= 0.01)
                lines.Add("警告：该窗口完全透明，但仍会接收点击。");
        }
        if (string.IsNullOrEmpty(focusAfterName) == false && focusAfterName != foregroundName)
            lines.Add($"操作后焦点窗口变为“{focusAfterName}”。");
        return lines.Count == 0 ? "" : "\n" + string.Join("\n", lines);
    }

    static string DescribeFocusChange(string? beforeName, string? afterName)
    {
        if (string.IsNullOrEmpty(afterName) || afterName == beforeName)
            return "";
        return $"\n焦点窗口已从“{beforeName ?? "未知"}”变为“{afterName}”。";
    }

    Size? lastScreenshotSize;
    Size lastScreenshotScreen;
    readonly object pendingReportLock = new();
    bool hasPendingReport;

    bool SupportsImageInput => ChatBot.LanguageModel?.SupportsMultimodal(typeof(ImageContent)) == true;

    protected override Task OnAwake()
    {
        XmlHandler xmlHandler = new(this) {
            Description = "使你可以利用视觉并控制键鼠来实现设备操作",
            Explanation = """
                           建议你先观察，统计好信息，再操作。操作后再根据返回的截图，修正误差。以此持续迭代。

                           注意事项：
                           1. 每轮操作后系统会自动返回全屏画面，所以不需要你主动查看。
                           2. 尽可能一口气执行多个操作，借此提高速度。
                           3. 优先使用快捷键来准确操作，而不是鼠标点击。
                           4. 看不清细节时，可以用Zoom放大最近一张全屏截图的局部。
                           """
        };
        functionCaller.RegisterHandler(xmlHandler, DocumentMode.Implicit, DestroyCancellationToken);
        return Task.CompletedTask;
    }

    void RequireImageInput()
    {
        if (SupportsImageInput == false)
            throw new InvalidOperationException(ImageInputDisabled);
    }

    bool ShouldCaptureAfterAction()
    {
        lock (pendingReportLock)
        {
            if (hasPendingReport == false)
                return false;
            hasPendingReport = false;
        }
        if (SupportsImageInput)
            return true;

        interactor.Poke(ImageInputDisabled + "，本轮不返回截图。");
        return false;
    }

    Point ToScreenPoint(int x, int y, string label)
    {
        (Size image, Size screen) = RequireScreenshot();
        if (x < 0 || y < 0 || x >= image.Width || y >= image.Height)
            throw new ArgumentOutOfRangeException(nameof(x), $"{label} ({x},{y}) 超出图片范围 {image.Width}×{image.Height}；坐标必须用最近一张图片的像素");
        return new Point(
            (int)Math.Round(x * screen.Width / (double)image.Width),
            (int)Math.Round(y * screen.Height / (double)image.Height));
    }

    Rectangle ToScreenRect(int x, int y, int width, int height)
    {
        (Size image, Size screen) = RequireScreenshot();
        Rectangle region = ScreenAnnotation.NormalizeRegion(image, x, y, width, height);
        return Rectangle.FromLTRB(
            (int)Math.Round(region.X * screen.Width / (double)image.Width),
            (int)Math.Round(region.Y * screen.Height / (double)image.Height),
            (int)Math.Round(region.Right * screen.Width / (double)image.Width),
            (int)Math.Round(region.Bottom * screen.Height / (double)image.Height));
    }

    void RecordScreenshot(Size image)
    {
        lastScreenshotSize = image;
        lastScreenshotScreen = alifeApplication.GetScreenSize();
        interactor.Poke(ScreenAnnotation.Describe(image));
    }

    (Size Image, Size Screen) RequireScreenshot()
    {
        if (lastScreenshotSize is not Size image)
            throw new InvalidOperationException("还没有任何截图，请先调用 Screenshot");
        Size screen = alifeApplication.GetScreenSize();
        if (screen != lastScreenshotScreen)
            throw new InvalidOperationException("屏幕分辨率或方向已变化，请先调用 Screenshot");
        return (image, screen);
    }
}
