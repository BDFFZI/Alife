#if WINDOWS
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Alife.Function.Speech;

sealed partial class SpeechPlayer : IWaveProvider
{
    public WaveFormat WaveFormat => buffer.WaveFormat;

    public SpeechPlayer(int rate)
    {
        buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 1)) {
            BufferDuration = TimeSpan.FromMilliseconds(500),
            ReadFully = false
        };
        scratch = new byte[rate / 8 * sizeof(float)];
        device.Init(this);
        device.PlaybackStopped += OnPlaybackStopped;
    }

    public partial async ValueTask<long> WriteAsync(float[] samples, int count, CancellationToken token)
    {
        int bytes = count * sizeof(float);
        while (buffer.BufferLength - buffer.BufferedBytes < bytes)
        {
            failure?.Throw();
            await Task.Delay(5, token);
        }
        MemoryMarshal.AsBytes(samples.AsSpan(0, count)).CopyTo(scratch);
        long start;
        lock (gate)
        {
            start = written;
            buffer.AddSamples(scratch, 0, bytes);
            written += count;
        }
        if (device.PlaybackState == PlaybackState.Stopped)
        {
            failure?.Throw();
            device.Play();
        }
        return start;
    }

    public partial Task DrainAsync(long end, CancellationToken token) => WaitUntilAsync(end, token);

    public partial void Dispose()
    {
        device.PlaybackStopped -= OnPlaybackStopped;
        device.Dispose();
    }

    int IWaveProvider.Read(byte[] bytes, int offset, int count)
    {
        lock (gate)
        {
            int read = buffer.Read(bytes, offset, count);
            // 模型暂时断流时填入的静音也推进设备时钟，后续事件要计入这段偏移。
            Array.Clear(bytes, offset + read, count - read);
            written += (count - read) / sizeof(float);
            return count;
        }
    }

    readonly WaveOutEvent device = new() { DesiredLatency = 80 };
    readonly BufferedWaveProvider buffer;
    readonly object gate = new();
    readonly byte[] scratch;
    volatile System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure;
    long written;

    private partial long Position
    {
        get
        {
            failure?.Throw();
            return device.GetPosition() / sizeof(float);
        }
    }

    void OnPlaybackStopped(object? sender, StoppedEventArgs args)
    {
        if (args.Exception != null)
            failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(args.Exception);
    }
}
#endif
