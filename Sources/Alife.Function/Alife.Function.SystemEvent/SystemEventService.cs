using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.Vision;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Alife.Function.SystemEvent;

[Module(
    "系统事件",
    "让AI可以获取到各种系统事件的提醒，包括用户在场状态、操作频率、周期唤醒和阶梯式定时唤醒。",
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
    public bool IsUserPresent => isUserPresent;
    public DateTime LastActivityTime => lastActivityTime.ToLocalTime();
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

    bool isUserPresent = true;
    DateTime lastActivityTime;
    DateTime lastCursorSampleTime;
    Point lastCursor;
    DateTime nextActiveWakeTime;
    DateTime nextOperationNotifyTime;
    DateTime operationWindowStart;
    DateTime lastMoveTime;
    int operationReversalCount;
    int consecutiveFastSamples;
    int lastMoveDeltaX;
    int lastMoveDeltaY;
    double lastMoveDistance;

    protected override Task OnStart()
    {
        interactor.Prompt(configuration.SystemEventPrompt);
        ChatBot.ChatFinished += OnChatFinished;

        lastCursor = alifeApplication.GetCursorPosition();
        lastCursorSampleTime = DateTime.UtcNow;
        lastActivityTime = lastCursorSampleTime;
        operationWindowStart = lastCursorSampleTime;

        if (Configuration.EnableLifecycleEvent)
        {
            OccupationMarker occupationMarker = languageModel.GetThinkingRequester().Rent("程序启动");

            string message = ChatBot.ChatHistory.All(content => content.Role != AuthorRole.Assistant)
                ? """
                                     角色已激活：
                                     这是你第一次苏醒，初来乍到这个陌生环境，学习利用上下文中的工具了解这个世界。
                                     此外最重要的一件事，就是现在用上你丰富的能力，先向用户华丽的打个招呼吧！
                                     """
                : $"程序已重启。{Configuration.StartPrompt}";
            _ = EmitEventAsync(message, chat: true, occupationMarker, isLifecycleEvent: true);
        }

        return Task.CompletedTask;
    }

    protected override async Task OnEnd()
    {
        ChatBot.ChatFinished -= OnChatFinished;

        if (Configuration.EnableLifecycleEvent)
            await EmitEventAsync($"程序关闭中。{Configuration.DestroyPrompt}", chat: true, isLifecycleEvent: true);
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

                _ = EmitEventAsync(message);
                currentScheduledCount = Math.Min(currentScheduledCount + 1, Configuration.ScheduledWakeIntervalMaxPowerCount);
            }

            NextScheduledWake();
        }

        void UpdateUserEvents()
        {
            DateTime now = DateTime.UtcNow;

            bool moved = false;
            double speed = 0;
            double distance = 0;
            int deltaX = 0;
            int deltaY = 0;
            if (now - lastCursorSampleTime >= TimeSpan.FromMilliseconds(100))
            {
                Point cursor = alifeApplication.GetCursorPosition();
                deltaX = cursor.X - lastCursor.X;
                deltaY = cursor.Y - lastCursor.Y;
                double elapsed = (now - lastCursorSampleTime).TotalSeconds;
                moved = deltaX != 0 || deltaY != 0;
                distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
                speed = distance / elapsed;
                lastCursor = cursor;
                lastCursorSampleTime = now;
                if (moved)
                    lastActivityTime = now;
            }

            bool isPresent = (now - lastActivityTime) < TimeSpan.FromSeconds(Configuration.AwayThresholdSeconds);
            if (isPresent != isUserPresent)
            {
                isUserPresent = isPresent;
                if (Configuration.EnablePresenceEvent)
                    _ = EmitEventAsync(isPresent ? Configuration.BackPrompt.Trim() : Configuration.AwayPrompt.Trim());
            }

            if (Configuration.EnableLargeOperationEvent)
            {
                if (now - operationWindowStart >= TimeSpan.FromSeconds(Configuration.LargeOperationWindowSeconds))
                {
                    operationWindowStart = now;
                    operationReversalCount = 0;
                }

                if (moved && speed >= Configuration.LargeOperationMinimumSpeed)
                {
                    if (consecutiveFastSamples >= 1)
                    {
                        double dot = lastMoveDeltaX * deltaX + lastMoveDeltaY * deltaY;
                        if (now - lastMoveTime < TimeSpan.FromSeconds(0.5) && dot < ReversalCosine * lastMoveDistance * distance)
                            operationReversalCount++;
                    }

                    consecutiveFastSamples++;
                    lastMoveDeltaX = deltaX;
                    lastMoveDeltaY = deltaY;
                    lastMoveDistance = distance;
                    lastMoveTime = now;
                }
                else
                {
                    consecutiveFastSamples = 0;
                }

                if (isPresent && operationReversalCount >= Configuration.LargeOperationReversalCount && now >= nextOperationNotifyTime)
                {
                    operationWindowStart = now;
                    operationReversalCount = 0;
                    nextOperationNotifyTime = now.AddSeconds(Configuration.LargeOperationCooldownSeconds);
                    _ = EmitEventAsync(Configuration.LargeOperationPrompt.Trim());
                }
            }

            if (Configuration.EnableActiveWakeEvent == false)
                return;

            if (isPresent == false)
            {
                nextActiveWakeTime = default;
                return;
            }

            if (nextActiveWakeTime == default)
            {
                nextActiveWakeTime = now.AddSeconds(NextActiveWakeInterval());
                return;
            }

            if (now < nextActiveWakeTime)
                return;

            nextActiveWakeTime = now.AddSeconds(NextActiveWakeInterval());
            _ = EmitEventAsync(Configuration.ActiveWakePrompt.Trim());

            int NextActiveWakeInterval()
            {
                int offset = Configuration.ActiveWakeRandomOffsetSeconds;
                return Math.Max(1, Configuration.ActiveWakeIntervalSeconds + Random.Shared.Next(-offset, offset + 1));
            }
        }
    }

    async Task EmitEventAsync(string message, bool chat = false, OccupationMarker? occupationMarker = null, bool isLifecycleEvent = false)
    {
        try
        {
            if (DestroyCancellationToken.IsCancellationRequested)
                return;

            if (isLifecycleEvent == false && Configuration.EnableScreenVision && visionService != null)
            {
                try
                {
                    await visionService.AnalyseWindowImage(-1, "");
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

            if (chat)
                await interactor.ChatAsync(message);
            else
                interactor.Poke(message);
        }
        catch (OperationCanceledException) when (DestroyCancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
        finally
        {
            occupationMarker?.Dispose();
        }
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
