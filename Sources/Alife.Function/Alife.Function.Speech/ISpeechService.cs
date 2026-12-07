using System;

namespace Alife.Function.Speech;

/// <summary>
/// 语音播放时的真音频上下文：16kHz 单声道 PCM。
/// </summary>
public struct SpeechContext
{
    /// <summary>16kHz 单声道 PCM，供回声消除与口型同步共用。</summary>
    public float[] Pcm { get; init; }
}

/// <summary>
/// 语音服务抽象：桌宠等模块通过它订阅真音频播放事件，实现无文件落盘的口型同步。
/// 由语音插件实现；未安装语音插件时注入为 null，调用方回落到原有行为。
/// 注意：依赖此接口的模块在语音插件重载后也必须重载（见框架指南）。
/// </summary>
public interface ISpeechService
{
    /// <summary>音频真正开始播放后触发，携带整段 PCM。</summary>
    event Action<SpeechContext>? AudioStarted;

    /// <summary>播放结束或被打断时触发，前端据此闭嘴。</summary>
    event Action? AudioStopped;
}