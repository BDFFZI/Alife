using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.ComputerUse;

[Module("键鼠操作",
    "让 AI 查看屏幕区域、按屏幕坐标操作鼠标键盘。",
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
    [Description("按标题片段把窗口切到前台，并返回该窗口的截图和 Rect")]
    public partial Task FocusWindow([Description("窗口标题或其中一段")] string title, CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查看指定区域的屏幕画面（显式设置到具体的目标区域可以让你的视觉和操作更加精准，但也注意留一些容差）")]
    public partial Task ObserveScreen(int x, int y, int width, int height, int delaySeconds = 0, CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟鼠标点击（返回的结果图片中会用红色准星标记上次点击位置，你可以借此修正坐标）")]
    public partial Task MouseClick(int x, int y, MouseButton button = MouseButton.Left, int holdMilliseconds = 60, int clickCount = 1,
        CancellationToken cancellationToken = default);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("模拟鼠标移动拖拽（返回的结果图片中会用红色和蓝色准星标记上次拖拽的开始和结束位置，你可以借此修正坐标）")]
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

    Rectangle? lastViewRegion;

    protected override Task OnAwake()
    {
        Size screen = alifeApplication.GetScreenSize();
        XmlHandler xmlHandler = new(this) {
            Description = "使你可以利用视觉并控制键鼠来实现设备操作",
            Explanation = $"""
                           当前设备屏幕分辨率：{screen.Width}×{screen.Height}。
                           建议你先观察，然后聚焦目标区域，最后再操作。操作时根据准星及时修正坐标的偏差。

                           注意事项：
                           1. 每轮操作后系统会自动返回上次ObserveScreen区域或全屏画面，所以不需要你主动查看。
                           2. 尽可能一口气执行多个操作，借此提高速度。
                           3. 优先使用快捷键来准确操作，而不是鼠标点击。
                           4. 操作鼠标前一定要将ObserveScreen设置到目标附近，不要在全屏下操作鼠标。
                           """
        };
        functionCaller.RegisterHandler(xmlHandler, DocumentMode.Implicit, DestroyCancellationToken);
        return Task.CompletedTask;
    }

    void RequirePreciseObservationRegion()
    {
        Size screen = alifeApplication.GetScreenSize();
        if (lastViewRegion is Rectangle region &&
            (region.Width < screen.Width || region.Height < screen.Height))
            return;
        throw new InvalidOperationException(
            "当前没有精确的观察区域（尚未观察或仍是全屏）。请先调用 ObserveScreen 指定目标附近的小区域，再执行鼠标操作。");
    }
}