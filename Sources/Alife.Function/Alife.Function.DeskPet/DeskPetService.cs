using System;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;

namespace Alife.Function.DeskPet;

/// <summary>
/// 桌宠 AI 前端：通过 <see cref="IDeskPet"/> 驱动任意桌宠显示实现（如 Live2D）。
/// 自身不管理桌宠生命周期，桌宠由具体实现（PetServer）自行管理。
/// </summary>
[Module("桌宠控制",
    """
    将AI连接到桌宠身体，使其可以用桌宠表达自己并接收互动反馈。
    """,
    defaultCategory: "Alife 官方/交互方式",
    EditorUI = typeof(DeskPetServiceUI))]
public class DeskPetService(
    XmlFunctionCaller functionService,
    Interactor<DeskPetService> interactor,
    MessageFilterService messageFilterService,
    IDeskPet pet) :
    ChatBehaviour,
    IConfigurable<DeskPetServiceConfig>
{
    public DeskPetServiceConfig Configuration { get; set; } = null!;

    [XmlFunction(FunctionMode.Content, parallel: true)]
    [Description("显示一段气泡文本")]
    public async Task Speak(XmlExecutorContext context, [XmlContent] string content, CancellationToken cancellationToken)
    {
        bool updateBubbleDuration;
        switch (context.CallMode)
        {
            case CallMode.Opening:
                return;
            case CallMode.Closing:
                updateBubbleDuration = false;
                break;
            case CallMode.Content:
                content = content.Trim();
                if (string.IsNullOrWhiteSpace(content)) return;
                updateBubbleDuration = true;
                break;
            default:
                return;
        }

        CancellationToken conversationToken = ChatBot.ChatBreakTokenSource.Token;
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, conversationToken, DestroyCancellationToken);
        CancellationToken token = lifetime.Token;
        try
        {
            while (true)
            {
                long wait;
                await subtitleGate.WaitAsync(token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (subtitleConversation.Equals(conversationToken) == false)
                    {
                        subtitleConversation = conversationToken;
                        lastBubbleEndTime = 0;
                        if (hasSubtitle)
                        {
                            hasSubtitle = false;
                            subtitleCancellation.Dispose();
                            subtitleCancellation = default;
                            await pet.ShowSubtitle(null);
                        }
                    }

                    wait = lastBubbleEndTime - DateTimeOffset.Now.ToUnixTimeMilliseconds();
                    if (wait <= 0)
                    {
                        token.ThrowIfCancellationRequested();
                        await pet.ShowSubtitle(content);
                        hasSubtitle = string.IsNullOrEmpty(content) == false;
                        if (updateBubbleDuration)
                            lastBubbleEndTime = DateTimeOffset.Now.ToUnixTimeMilliseconds() +
                                                Math.Max(content.Length * Configuration.BubbleDurationPerCharMs, MinBubbleDurationMs);
                        token.ThrowIfCancellationRequested();

                        subtitleCancellation.Dispose();
                        subtitleCancellation = hasSubtitle
                            ? conversationToken.Register(static state => {
                                (DeskPetService service, CancellationToken token) = ((DeskPetService, CancellationToken))state!;
                                _ = Task.Run(() => service.ClearCanceledSubtitleInBackgroundAsync(token));
                            }, (this, conversationToken))
                            : default;
                        return;
                    }
                }
                finally { subtitleGate.Release(); }

                await Task.Delay(TimeSpan.FromMilliseconds(wait), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await ClearCanceledSubtitleAsync(conversationToken);
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("表演一个表情（具体选项见附加说明）")]
    public Task Expression(string option)
    {
        option = option.Trim();
        if (string.IsNullOrWhiteSpace(option))
            return Task.CompletedTask;
        if (pet.SupportedExpressions.Contains(option) == false)
            throw new Exception("选项不存在");

        return pet.ShowExpression(option);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("表演一个动作（具体选项见附加说明）")]
    public async Task Motion(string option, CancellationToken cancellationToken = default)
    {
        option = option.Trim();
        if (string.IsNullOrWhiteSpace(option)) return;
        if (pet.SupportedMotions.Contains(option) == false)
            throw new Exception("选项不存在");

        Task playing = pet.ShowMotion(option);
        try { await playing.WaitAsync(cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (playing.IsCompleted == false) await pet.ShowMotion(null);
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("获取当前屏幕位置（使用后需等待结果返回）")]
    public async Task Position()
    {
        try
        {
            Vector2 position = await pet.GetPosition();
            interactor.Poke($"当前位置: x={position.X}, y={position.Y}");
        }
        catch (TimeoutException)
        {
            interactor.Poke("获取坐标超时");
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在屏幕上进行相对移动（注意！该移动方式为相对位置移动，使用前最好先确认当前位置）")]
    public async Task Move(double x = 0, double y = 0, float seconds = 1)
    {
        await pet.Move(new Vector2((float)x, (float)y), seconds);
        Vector2 position = await pet.GetPosition();
        interactor.Poke($"移动成功，当前位置: x={position.X}, y={position.Y}");
    }

    const int MinBubbleDurationMs = 1500;
    readonly SemaphoreSlim subtitleGate = new(1, 1);
    CancellationTokenRegistration subtitleCancellation;
    CancellationToken subtitleConversation;
    long lastBubbleEndTime;
    bool hasSubtitle;
    bool lastStatus;

    protected override Task OnAwake()
    {
        XmlHandler handler = new(this) {
            Description = "此服务让你获得一副可交互的桌宠身体。这是你主要的对外输出表情动作等外观信息的工具，需要积极使用。",
            Explanation = DescribeOptions()
        };
        functionService.RegisterHandler(handler, cancellationToken: DestroyCancellationToken);

        //注册消息回复规则
        messageFilterService.AddMessageReplyRule(new MessageReplyRule {
            Name = nameof(DeskPetService),
            InputMatching = input => input.Contains(Interactor<DeskPetService>.GetMessageTag()),
            OutputMatching = output => output.Contains(nameof(Speak), StringComparison.OrdinalIgnoreCase),
            CorrectionMessage = () => $"{nameof(DeskPetService)}消息必须用{nameof(Speak)}标签回复。如果不想发送消息，也请发送空标签。"
        }, DestroyCancellationToken);

        return Task.CompletedTask;
    }
    protected override Task OnStart()
    {
        pet.OnInput += interactor.Chat;
        pet.OnInteracted += OnInteracted;

        return Task.CompletedTask;
    }
    protected override Task OnDestroy()
    {
        pet.OnInput -= interactor.Chat;
        pet.OnInteracted -= OnInteracted;
        subtitleCancellation.Dispose();
        return Task.CompletedTask;
    }
    protected override Task OnUpdate()
    {
        bool currentStatus = ChatBot.IsChatOccupied;
        if (currentStatus != lastStatus)
        {
            lastStatus = currentStatus;
            _ = pet.ShowUsing(currentStatus);
        }

        return Task.CompletedTask;
    }

    string DescribeOptions()
    {
        static string Options(string function, string[] values) =>
            values.Length == 0 ? $"当前不支持<{function}>功能" : string.Join(", ", values);

        return $"""
                ## 支持选项
                - 支持的 {nameof(Expression)} 选项：{Options(nameof(Expression), pet.SupportedExpressions)}
                - 支持的 {nameof(Motion)} 选项：{Options(nameof(Motion), pet.SupportedMotions)}
                """;
    }
    void OnInteracted(string text) => interactor.Chat("交互：" + text);

    async Task ClearCanceledSubtitleAsync(CancellationToken conversationToken)
    {
        if (DestroyCancellationToken.IsCancellationRequested) return;
        await subtitleGate.WaitAsync();
        try
        {
            if (subtitleConversation.Equals(conversationToken) == false) return;
            lastBubbleEndTime = 0;
            if (hasSubtitle == false) return;
            hasSubtitle = false;
            subtitleCancellation.Dispose();
            subtitleCancellation = default;
            await pet.ShowSubtitle(null);
        }
        finally { subtitleGate.Release(); }
    }

    async Task ClearCanceledSubtitleInBackgroundAsync(CancellationToken conversationToken)
    {
        try { await ClearCanceledSubtitleAsync(conversationToken); }
        catch (Exception exception) { AlifeLog.LogError(exception); }
    }
}
