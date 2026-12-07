namespace Alife.Function.AIModelUtility;

/// <summary>
/// 音频解码：将常见音频格式以及微信/QQ 语音解码为 16kHz 单声道 float 采样序列。
/// 平台差异由 <see cref="DecodeFileTo16KMonoFloat"/> 的 Windows/Android 实现隐藏。
/// </summary>
public static partial class AudioDecoding
{
    /// <summary>将音频文件解码为 16kHz 单声道 float 采样序列。</summary>
    public static partial float[] DecodeFileTo16KMonoFloat(string filePath);
}
