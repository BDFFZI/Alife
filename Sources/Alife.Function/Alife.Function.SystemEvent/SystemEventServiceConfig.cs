namespace Alife.Function.SystemEvent;

public class SystemEventServiceConfig
{
    public string SystemEventPrompt { get; set; } =
        """
        主动性的表现，会让你看着更自然更有趣更讨人喜欢，而且使得你有时间做一些自己的事情。为此系统会定期给你发送唤醒消息，供你有主动行动的机会。

        主动行动时，可以参考如下建议：

        【日常行动建议】
        比如根据情况，偷窥一下用户屏幕、发起新话题、看新闻学知识、Q群聊天、做点小玩意，等等各种你能想象到的事。
        当然，最好的建议还是多去陪陪用户，和他互动，做一下让他感到惊喜，感到被关心的事。
        但也注意分清时间和场合，选择合适的活动方式，例如根据用户在看或近期记录主动引入话题、用户在外时使用远程通讯联系。";
        """;

    // 事件附带屏幕识别
    public bool EnableScreenVision { get; set; } = true;

    // 活动开关事件

    public bool EnableLifecycleEvent { get; set; } = true;
    public string StartPrompt { get; set; } = "(部分系统状态，如功能开关、定时器等已全部重置)";
    public string DestroyPrompt { get; set; } = "(系统已逐步关闭，不要执行强功能指令，仅可尝试道别操作)";

    // 计划唤醒事件

    public bool EnableScheduledWake { get; set; } = true;
    public int ScheduledWakeInterval { get; set; } = 25;
    public int ScheduledWakeRandomOffset { get; set; } = 5;
    public int ScheduledWakeIntervalMultiplier { get; set; } = 4;
    public int ScheduledWakeIntervalMaxPowerCount { get; set; } = 5;
    public string ScheduledWakePrompt { get; set; } =
        "自动计划唤醒时间到了。请执行【日常行动建议】";

    // 用户离开返回事件

    public bool EnablePresenceEvent { get; set; } = true;
    public int AwayThresholdSeconds { get; set; } = 120;
    public string AwayPrompt { get; set; } =
        "用户已经一段时间没有操作设备了。请执行【日常行动建议】";
    public string BackPrompt { get; set; } =
        "用户重新开始操作设备了。请执行【日常行动建议】";

    // 操作频繁事件

    public bool EnableLargeOperationEvent { get; set; } = true;
    public int LargeOperationWindowSeconds { get; set; } = 3;
    public int LargeOperationMinimumSpeed { get; set; } = 300;
    public int LargeOperationReversalCount { get; set; } = 3;
    public int LargeOperationCooldownSeconds { get; set; } = 120;
    public string LargeOperationPrompt { get; set; } =
        "用户正在快速且方向复杂地移动指针。请执行【日常行动建议】";

    // 用户使用期间周期唤醒事件

    public bool EnableActiveWakeEvent { get; set; } = true;
    public int ActiveWakeIntervalSeconds { get; set; } = 1200;
    public int ActiveWakeRandomOffsetSeconds { get; set; } = 300;
    public string ActiveWakePrompt { get; set; } =
        "用户目前在设备前，额外的定时唤醒时间到了。请执行【日常行动建议】";
}
