using System;

namespace Alife.Function.Auditory;

public interface IAudioRecognizer
{
    event Action<string>? Recognized;
    /// <summary>喂入 16kHz 单声道 float 波形，只处理前 length 个采样（数组可复用）。</summary>
    void AcceptWaveform(float[] samples, int length);
    /// <summary>结束当前会话；实现可输出末尾结果或清空流式状态。</summary>
    void Flush() { }
}

/// <summary>
/// 语音识别是一种有状态过程，因此必须提供一个持久的对象，而不是直接调用
/// </summary>
public interface IAuditoryModel
{
    IAudioRecognizer CreateAudioRecognizer();
    void DestroyAudioRecognizer(IAudioRecognizer audioRecognizer);
}
