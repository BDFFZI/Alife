using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.Vision;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Alife.Function.SystemEvent;

[Module(
    "系统事件",
    "向 AI 推送屏幕状态变化、频繁操作、周期唤醒和阶梯式定时唤醒等事件。",
    defaultCategory: "Alife 官方/基础能力",
    LaunchOrder = 100, //期望在末尾创建，以便获得栈顶事件顺序来发送启动关闭提醒
    EditorUI = typeof(SystemEventServiceUI))]
public class SystemEventService(
    IAlifeApplication alifeApplication,
    XmlFunctionCaller functionService,
    ILanguageModel languageModel,
    Interactor<SystemEventService> interactor,
    VisionService? visionService = null) :
    ChatBehaviour,
    IConfigurable<SystemEventServiceConfig>,
    ISystemEventService
{
    SystemEventServiceConfig configuration = null!;

    public SystemEventServiceConfig Configuration
    {
        get => configuration;
        set
        {
            configuration = value;
            interactor.Prompt(configuration.SystemEventPrompt);
        }
    }

    public DateTime NextReportTime => Configuration.EnableScheduledWake
        ? DateTime.Now.AddSeconds(scheduledNextTime - scheduledDeltaTime)
        : DateTime.MaxValue;
    public int CurrentScheduledCount => currentScheduledCount;
    public bool IsUserPresent { get; private set; }
    public DateTime? NextActiveWakeTime => Configuration.EnableActiveWakeEvent && nextActiveWakeTime != default
        ? nextActiveWakeTime.ToLocalTime()
        : null;

    /// <summary>
    /// 重置周期报点：清零连续触发次数并重新计时。供主动报点模块的 Awake 调用。
    /// </summary>
    public void ResetScheduledWake()
    {
        currentScheduledCount = 0;
        NextScheduledWake();
    }

    const double ReversalCosine = -0.5; // 相邻两段移动夹角超过 120° 才算反向

    //阶梯唤醒
    int currentScheduledCount;
    float scheduledDeltaTime;
    float scheduledNextTime;

    DateTime? awaySince;
    bool awayReported;
    DateTime lastCursorSampleTime;
    Point lastCursor;
    DateTime nextActiveWakeTime;
    DateTime nextOperationNotifyTime;
    DateTime operationWindowStart;
    int operationReversalCount;
    int lastMoveDeltaX;
    int lastMoveDeltaY;
    double lastMoveDistance;

    protected override Task OnStart()
    {
        interactor.Prompt(configuration.SystemEventPrompt);
        ChatBot.ChatFinished += OnChatFinished;

        DateTime now = DateTime.UtcNow;
        UpdatePresence(now);
        if (Configuration.EnableLargeOperationEvent)
        {
            lastCursor = alifeApplication.GetCursorPosition();
            lastCursorSampleTime = now;
        }

        if (Configuration.EnableLifecycleEvent)
        {
            string message = ChatBot.ChatHistory.All(content => content.Role != AuthorRole.Assistant)
                ? """
                                     角色已激活：
                                     这是你第一次苏醒，初来乍到这个陌生环境，学习利用上下文中的工具了解这个世界。
                                     此外最重要的一件事，就是现在用上你丰富的能力，先向用户华丽的打个招呼吧！
                                     """
                : $"程序已重启。{Configuration.StartPrompt}";
            _ = AlifeUtility.SafeInvokeAsync(async () => {
                using OccupationMarker marker = languageModel.GetThinkingRequester().Rent("程序启动");
                await interactor.ChatAsync(message);
            });
        }

        return Task.CompletedTask;
    }

    protected override async Task OnEnd()
    {
        ChatBot.ChatFinished -= OnChatFinished;

        if (Configuration.EnableLifecycleEvent)
            await interactor.ChatAsync($"程序关闭中。{Configuration.DestroyPrompt}");
    }

    protected override Task OnUpdate()
    {
        UpdateScheduledWake();
        UpdateUserEvents();
        return Task.CompletedTask;

        void UpdateScheduledWake()
        {
            if (Configuration.EnableScheduledWake == false)
                return;

            scheduledDeltaTime += UpdateContext.DeltaTime;
            if (scheduledDeltaTime <= scheduledNextTime)
                return;

            if (functionService.IsIdle)
            {
                string message = Configuration.ScheduledWakePrompt;
                if (currentScheduledCount >= Configuration.ScheduledWakeIntervalMaxPowerCount)
                    message += "\n自动计划唤醒已达最大间隔时间，请与用户进行任意聊天，从而重新活跃。";

                _ = PushEventAsync(message);
                currentScheduledCount = Math.Min(currentScheduledCount + 1, Configuration.ScheduledWakeIntervalMaxPowerCount);
            }

            NextScheduledWake();
        }

        void UpdateUserEvents()
        {
            DateTime now = DateTime.UtcNow;
            UpdatePresence(now);
            if (IsUserPresent == false)
            {
                nextActiveWakeTime = default;
                return;
            }

            if (Configuration.EnableLargeOperationEvent)
                UpdateLargeOperation();

            if (Configuration.EnableActiveWakeEvent == false)
                return;

            if (now < nextActiveWakeTime)
                return;

            if (nextActiveWakeTime != default)
                _ = PushEventAsync(Configuration.ActiveWakePrompt.Trim());

            int offset = Configuration.ActiveWakeRandomOffsetSeconds;
            int interval = Configuration.ActiveWakeIntervalSeconds + Random.Shared.Next(-offset, offset + 1);
            nextActiveWakeTime = now.AddSeconds(Math.Max(1, interval));

            void UpdateLargeOperation()
            {
                if (now - lastCursorSampleTime < TimeSpan.FromMilliseconds(100))
                    return;

                Point cursor = alifeApplication.GetCursorPosition();
                int deltaX = cursor.X - lastCursor.X;
                int deltaY = cursor.Y - lastCursor.Y;
                double elapsed = (now - lastCursorSampleTime).TotalSeconds;
                double distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
                double speed = distance / elapsed;
                lastCursor = cursor;
                lastCursorSampleTime = now;

                const int MinimumMovePixels = 200;
                if (elapsed >= 0.5 || distance < MinimumMovePixels || speed < Configuration.LargeOperationMinimumSpeed)
                {
                    lastMoveDistance = 0;
                    operationReversalCount = 0;
                    return;
                }

                double dot = lastMoveDeltaX * deltaX + lastMoveDeltaY * deltaY;
                bool reversed = lastMoveDistance > 0 && dot < ReversalCosine * lastMoveDistance * distance;
                lastMoveDeltaX = deltaX;
                lastMoveDeltaY = deltaY;
                lastMoveDistance = distance;

                if (reversed == false || now - operationWindowStart >= TimeSpan.FromSeconds(Configuration.LargeOperationWindowSeconds))
                {
                    operationWindowStart = now;
                    operationReversalCount = 0;
                    return;
                }

                operationReversalCount++;
                if (operationReversalCount >= Configuration.LargeOperationReversalCount && now >= nextOperationNotifyTime)
                {
                    operationWindowStart = now;
                    operationReversalCount = 0;
                    nextOperationNotifyTime = now.AddSeconds(Configuration.LargeOperationCooldownSeconds);
                    _ = PushEventAsync(Configuration.LargeOperationPrompt.Trim());
                }
            }
        }
    }

    void UpdatePresence(DateTime now)
    {
        IsUserPresent = ScreenState.IsScreenOn && ScreenState.IsUnlocked;
        if (IsUserPresent || Configuration.EnablePresenceEvent == false)
            awaySince = null;
        else
            awaySince ??= now;

        bool away = awaySince is DateTime start && (awayReported || now - start >= TimeSpan.FromSeconds(Configuration.AwayThresholdSeconds));
        if (away == awayReported)
            return;

        awayReported = away;
        if (Configuration.EnablePresenceEvent == false)
            return;

        if (away)
            _ = PushEventAsync(Configuration.AwayPrompt.Trim());
        else
            interactor.Poke(Configuration.BackPrompt.Trim());
    }

    async Task PushEventAsync(string message)
    {
        ChatMessageContent? screen = null;
        if (ScreenState.IsScreenOn == false)
            message += "\n注意：设备已息屏，用户可能在外。";
        else if (Configuration.EnableScreenVision && visionService != null && ScreenState.IsUnlocked)
        {
            try
            {
                (screen, bool hasScreenContent) = await visionService.AnalyseWindowImageAsync(-1, message);
                if (hasScreenContent)
                    message += "\n当前屏幕内容已自动推送";
                screen.Content = string.IsNullOrWhiteSpace(screen.Content) ? message : $"{message}\n{screen.Content}";
            }
            catch (OperationCanceledException) when (DestroyCancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                AlifeLog.LogError(e);
            }
        }

        if (DestroyCancellationToken.IsCancellationRequested)
            return;

        interactor.Poke(screen ?? new ChatMessageContent(AuthorRole.User, message));
    }

    void OnChatFinished(ChatContext obj)
    {
        if (obj.UserMessage.Contains(ChatBot.PokeMessageTag) == false || obj.UserMessage.Contains("\n\n" + ChatBot.PokeMessageTag))
            ResetScheduledWake();
        scheduledDeltaTime = 0;
    }

    void NextScheduledWake()
    {
        int shake = Random.Shared.Next(-Configuration.ScheduledWakeRandomOffset, Configuration.ScheduledWakeRandomOffset);
        int currentInterval = GetNextInterval(currentScheduledCount, shake);
        scheduledDeltaTime = 0;
        scheduledNextTime = currentInterval;
        int GetNextInterval(int power, int shake)
        {
            int baseInterval = Configuration.ScheduledWakeInterval + shake;
            int multiplier = (int)MathF.Pow(Configuration.ScheduledWakeIntervalMultiplier, power);
            return baseInterval * multiplier;
        }
    }
}
