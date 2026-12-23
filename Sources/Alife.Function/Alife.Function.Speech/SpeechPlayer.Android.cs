#if ANDROID
using System;
using System.Threading;
using System.Threading.Tasks;
using Android.Media;

namespace Alife.Function.Speech;

sealed partial class SpeechPlayer
{
    public SpeechPlayer(int rate)
    {
        using AudioAttributes.Builder attributes = new();
        using AudioFormat.Builder format = new();
        using AudioTrack.Builder builder = new();
        using AudioAttributes media = attributes.SetUsage(AudioUsageKind.Media)!
            .SetContentType(AudioContentType.Speech)!.Build()!;
        using AudioFormat mono = format.SetSampleRate(rate)!.SetChannelMask(ChannelOut.Mono)!
            .SetEncoding(Encoding.PcmFloat)!.Build()!;
        int minimum = AudioTrack.GetMinBufferSize(rate, ChannelOut.Mono, Encoding.PcmFloat);
        if (minimum <= 0) throw new InvalidOperationException($"AudioTrack 不支持 {rate} Hz 单声道浮点播放。");
        track = builder.SetAudioAttributes(media)!.SetAudioFormat(mono)!
            .SetBufferSizeInBytes(Math.Max(minimum, rate / 4 * sizeof(float)))!
            .SetTransferMode(AudioTrackMode.Stream)!.Build()!;
        track.Play();
    }

    public partial async ValueTask<long> WriteAsync(float[] samples, int count, CancellationToken token)
    {
        long start = written;
        int offset = 0;
        while (offset < count)
        {
            token.ThrowIfCancellationRequested();
            int size = track.Write(samples, offset, count - offset, WriteMode.NonBlocking);
            if (size < 0) throw new InvalidOperationException($"AudioTrack 写入失败：{size}");
            if (size == 0) await Task.Delay(5, token);
            offset += size;
            written += size;
        }
        return start;
    }

    public partial async Task DrainAsync(long end, CancellationToken token)
    {
        // 极短句也要满足 AudioTrack 的起播阈值，补齐的尾部静音不计入语音时长。
        int padding = track.BufferSizeInFrames - (int)(written - Position);
        if (padding > 0) await WriteAsync(new float[padding], padding, token);
        await WaitUntilAsync(end, token);
    }

    public partial void Dispose()
    {
        track.Pause();
        track.Flush();
        track.Dispose();
    }

    readonly AudioTrack track;
    long written;

    private partial long Position => (uint)track.PlaybackHeadPosition;
}
#endif
