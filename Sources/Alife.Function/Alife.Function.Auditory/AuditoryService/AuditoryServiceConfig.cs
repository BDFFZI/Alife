using System.Collections.Generic;
using System.ComponentModel;

namespace Alife.Function.Auditory;

public class AuditoryServiceConfig
{
    public string? PushToTalkKey { get; set; }
    public List<string> ReplyRestrictedWords { get; set; } = ["<speak>"];

    [DisplayName("语音唤醒词")]
    [Description("支持 {name} 通配角色名称；听到该词后自动开启麦克风识别，多个用逗号分隔，留空则关闭唤醒。")]
    public string WakeKeywords { get; set; } = "{name}{name}";

    [DisplayName("亮屏自动开麦")]
    public bool AutoStartMicrophoneWhenScreenTurnsOn { get; set; } = true;

    [DisplayName("AI 不活跃自动关闭（秒）")]
    [Description("AI 连续不活跃达到该时长后自动关闭麦克风识别；0 表示不自动关闭。")]
    public double MicrophoneIdleTimeoutSeconds { get; set; } = 180;

    [DisplayName("推送间隔（秒）")]
    [Description("系统声音识别结果合并推送给 AI 的基础间隔。")]
    public double PushIntervalSeconds { get; set; } = 30;

    [DisplayName("推送间隔抖动（秒）")]
    [Description("在基础间隔上下随机浮动的范围，避免固定节奏。")]
    public double PushJitterSeconds { get; set; } = 10;

    [DisplayName("显示听觉悬浮窗")]
    [Description("开启后显示控制麦克风和系统声音的悬浮窗。")]
    public bool ShowOverlay { get; set; } = false;
}
