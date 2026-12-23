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
/// 角色未启用语音服务时，可选依赖为 null。
/// </summary>
public interface ISpeechService
{
    event Action? AudioStarted;

    /// <summary>按播放进度发送 16kHz 采样块。接收方可以保留该数组，不应修改。</summary>
    event Action<SpeechContext>? AudioPlaying;

    /// <summary>播放结束或被打断时触发，前端据此闭嘴。</summary>
    event Action? AudioStopped;
}
