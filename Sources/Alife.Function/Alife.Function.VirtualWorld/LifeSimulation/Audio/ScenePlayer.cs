using System;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Logging;
#if WINDOWS
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
#elif ANDROID
using Android.Media;
using System.Collections.Generic;
#endif

namespace Alife.Function.LifeSimulation;

internal enum SoundTrack { Action, Animal, Detail, Windmill, Fan }

internal readonly record struct SceneSound(string Name, SoundTrack Track = SoundTrack.Detail, int Interval = 30)
{
    internal bool Loops => Track is SoundTrack.Windmill or SoundTrack.Fan;
}

internal interface IScenePlayer : IDisposable
{
    void Play(SceneSound sound, float gain);
    void Stop(SoundTrack track);
}

#if WINDOWS
internal sealed class ScenePlayer(string folder, ILogger logger) : IScenePlayer
{
    public void Play(SceneSound sound, float gain)
    {
        Stop(sound.Track);
        WaveOutEvent device = new() { DesiredLatency = 90 };
        WaveFileReader reader = new(Path.Combine(folder, sound.Name + ".wav"));
        try
        {
            SampleChannel samples = new(reader) { Volume = gain };
            device.Init(sound.Loops ? new Loop(samples, reader) : samples);
            device.PlaybackStopped += (_, args) => {
                Interlocked.CompareExchange(ref current[(int)sound.Track], null, device);
                device.Dispose();
                reader.Dispose();
                if (args.Exception != null) logger.LogWarning(args.Exception, "生活模拟音效播放中断 {Sound}", sound.Name);
            };
            current[(int)sound.Track] = device;
            device.Play();
        }
        catch (Exception error)
        {
            current[(int)sound.Track] = null;
            device.Dispose();
            reader.Dispose();
            logger.LogWarning(error, "无法播放生活模拟音效 {Sound}", sound.Name);
        }
    }

    public void Stop(SoundTrack track) => Interlocked.Exchange(ref current[(int)track], null)?.Stop();

    public void Dispose()
    {
        foreach (SoundTrack track in Enum.GetValues<SoundTrack>()) Stop(track);
    }

    readonly WaveOutEvent?[] current = new WaveOutEvent?[Enum.GetValues<SoundTrack>().Length];

    sealed class Loop(ISampleProvider samples, WaveFileReader reader) : ISampleProvider
    {
        public WaveFormat WaveFormat => samples.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            int read = 0;
            while (read < count)
            {
                if (reader.Position == reader.Length) reader.Position = 0;
                int next = samples.Read(buffer, offset + read, count - read);
                if (next == 0) break;
                read += next;
            }
            return read;
        }
    }
}
#elif ANDROID
internal sealed class ScenePlayer : IScenePlayer
{
    public ScenePlayer(string folder, ILogger logger)
    {
        using SoundPool.Builder builder = new();
        pool = builder.SetMaxStreams(streams.Length)!.Build()!;
        pool.LoadComplete += OnLoaded;
        foreach (string file in Directory.EnumerateFiles(folder, "*.wav"))
        {
            int id = pool.Load(file, 1);
            if (id == 0) logger.LogWarning("无法载入生活模拟音效 {File}", file);
            else sounds.Add(Path.GetFileNameWithoutExtension(file), id);
        }
    }

    public void Play(SceneSound sound, float gain)
    {
        lock (gate)
        {
            Stop(sound.Track);
            if (sounds.TryGetValue(sound.Name, out int id) == false) return;
            // 冷启动时窗口可能先于 SoundPool 解码完成。只保留仍可见的持续声源，不补播操作声。
            if (loaded.Contains(id) == false)
            {
                if (sound.Loops) pending[sound.Track] = (id, gain);
                return;
            }
            streams[(int)sound.Track] = pool.Play(id, gain, gain, 1, sound.Loops ? -1 : 0, 1);
        }
    }

    public void Stop(SoundTrack track)
    {
        lock (gate)
        {
            pending.Remove(track);
            ref int stream = ref streams[(int)track];
            if (stream != 0) pool.Stop(stream);
            stream = 0;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            pending.Clear();
            pool.LoadComplete -= OnLoaded;
            pool.Release();
            pool.Dispose();
        }
    }

    readonly Lock gate = new();
    readonly SoundPool pool;
    readonly Dictionary<string, int> sounds = new();
    readonly HashSet<int> loaded = [];
    readonly Dictionary<SoundTrack, (int Id, float Gain)> pending = [];
    readonly int[] streams = new int[Enum.GetValues<SoundTrack>().Length];

    void OnLoaded(object? sender, SoundPool.LoadCompleteEventArgs args)
    {
        if (args.Status != 0) return;
        lock (gate)
        {
            loaded.Add(args.SampleId);
            foreach ((SoundTrack track, (int id, float gain)) in pending)
            {
                if (id != args.SampleId) continue;
                streams[(int)track] = pool.Play(id, gain, gain, 1, -1, 1);
                pending.Remove(track);
                break;
            }
        }
    }
}
#endif
