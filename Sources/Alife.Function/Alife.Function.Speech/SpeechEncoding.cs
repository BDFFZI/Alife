using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Utils;
using NAudio.Wave;

namespace Alife.Function.Speech;

public static class SpeechEncoding
{
    /// <summary>仅用于需要独立 WAV 的语音消息和预设试听。</summary>
    public static async Task<string> EncodeWaveBase64Async(this ISpeechModel model, string text, CancellationToken cancellationToken)
    {
        using MemoryStream output = new();
        using (WaveFileWriter writer = new(new IgnoreDisposeStream(output), new WaveFormat(model.SampleRate, 16, 1)))
        {
            await foreach (ReadOnlyMemory<float> block in model.GenerateSpeechAsync(text, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (float sample in block.Span)
                    writer.WriteSample(Math.Clamp(sample, -1f, 1f));
            }
            if (writer.Length == 0)
                throw new InvalidDataException("语音模型未生成音频。");
        }
        return Convert.ToBase64String(output.GetBuffer(), 0, checked((int)output.Length));
    }
}
