using System;
using System.Threading;
using Microsoft.Extensions.Logging;
#if WINDOWS
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
#elif ANDROID
using Android.Media;
#endif

namespace Alife.Function.DeskPet;

internal sealed class ClipSound(int volume, ILogger logger) : IDisposable
{
    public void Mute(bool muted)
    {
        lock (gate)
        {
            silent = muted;
            if (muted) Stop();
        }
    }

    public void Prepare(string file, bool sound)
    {
        lock (gate)
        {
            Stop();
            if (sound == false || silent || volume <= 0) return;
            float gain = Math.Min(volume, 100) / 100f;
            try
            {
#if WINDOWS
                reader = new MediaFoundationReader(file);
                output = new WaveOutEvent { DesiredLatency = 80 };
                output.Init(new SampleChannel(reader) { Volume = gain });
#elif ANDROID
                using MediaExtractor extractor = new();
                extractor.SetDataSource(file);
                for (int index = 0; index < extractor.TrackCount; index++)
                {
                    using MediaFormat track = extractor.GetTrackFormat(index);
                    if (track.GetString(MediaFormat.KeyMime)?.StartsWith("audio/", StringComparison.Ordinal) != true) continue;
                    output = new MediaPlayer();
                    output.SetDataSource(file);
                    output.SetVolume(gain, gain);
                    output.Prepare();
                    break;
                }
#endif
            }
#if WINDOWS
            // Media Foundation 找不到音轨时返回 MF_E_INVALIDSTREAMNUMBER。
            catch (System.Runtime.InteropServices.COMException error) when (error.HResult == unchecked((int)0xC00D36B3)) { return; }
#endif
            catch (Exception error)
            {
                Stop();
                logger.LogWarning(error, "无法打开视频桌宠音轨 {File}", file);
            }
        }
    }

    public void Play(TimeSpan elapsed)
    {
        lock (gate)
        {
            if (output == null) return;
#if WINDOWS
            reader!.CurrentTime = elapsed;
            output.Play();
#elif ANDROID
            output.SeekTo((int)elapsed.TotalMilliseconds);
            output.Start();
#endif
        }
    }

    public void Dispose()
    {
        lock (gate) Stop();
    }

    readonly Lock gate = new();
    bool silent;
#if WINDOWS
    WaveOutEvent? output;
    MediaFoundationReader? reader;
#elif ANDROID
    MediaPlayer? output;
#endif

    void Stop()
    {
#if ANDROID
        output?.Release();
#endif
        output?.Dispose();
        output = null;
#if WINDOWS
        reader?.Dispose();
        reader = null;
#endif
    }
}
