using System;
using System.Collections.Generic;
using System.Threading;
using Alife.Framework;
using Alife.Function.SystemEvent;

namespace Alife.Function.LifeSimulation;

internal sealed record SoundLevels(int Effects = 36, int Ambience = 18);

internal sealed class SceneAudio(StorageSystem storage, IScenePlayer player) : IDisposable
{
    public SoundLevels Levels { get; private set; } = storage.GetObject<SoundLevels>(Key) ?? new();

    public void Start()
    {
        ScreenState.ScreenStateChanged += OnScreenChanged;
        OnScreenChanged(ScreenState.IsScreenOn);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (closed) return;
            closed = true;
            ScreenState.ScreenStateChanged -= OnScreenChanged;
            player.Dispose();
        }
    }

    public void SetLevels(SoundLevels levels)
    {
        lock (gate)
        {
            if (levels == Levels || closed) return;
            storage.SetObject(Key, levels);
            SoundLevels previous = Levels;
            Levels = levels;
            if (levels.Effects != previous.Effects) player.Stop(SoundTrack.Action);
            if (levels.Ambience != previous.Ambience) RestartSources();
        }
    }

    public void Display(string? scene)
    {
        lock (gate)
        {
            if (visible == scene || closed) return;
            visible = scene;
            sources = [];
            player.Stop(SoundTrack.Action);
            RestartSources();
        }
    }

    public void SetSources(string scene, HashSet<SceneSound> next)
    {
        lock (gate)
        {
            if (scene != visible || closed) return;
            foreach (SceneSound source in sources)
            {
                if (next.Contains(source)) continue;
                due.Remove(source);
                if (source.Loops || playing.GetValueOrDefault(source.Track) == source)
                {
                    player.Stop(source.Track);
                    playing.Remove(source.Track);
                }
            }
            if (lit && Levels.Ambience > 0)
                foreach (SceneSound source in next)
                    if (sources.Contains(source) == false) StartSource(source);
            sources = next;
        }
    }

    public void Effect(string scene, string sound)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            if (scene != visible || closed || lit == false || Levels.Effects == 0 ||
                now - lastAction < (lastSound == sound ? 360 : 165)) return;
            lastSound = sound;
            lastAction = now;
            player.Play(new(sound, SoundTrack.Action), Levels.Effects / 100f);
        }
    }

    public void Ambience(long now)
    {
        lock (gate)
        {
            if (closed || due.Count == 0 || now - lastAction < 1200) return;
            SceneSound? first = null;
            long earliest = now;
            foreach ((SceneSound source, long time) in due)
            {
                if (time > earliest || source.Track == SoundTrack.Animal && now < nextAnimal) continue;
                earliest = time;
                first = source;
            }
            if (first is not SceneSound sound) return;
            playing[sound.Track] = sound;
            player.Play(sound, Levels.Ambience / 100f);
            due[sound] = now + sound.Interval * Random.Shared.Next(750, 1251);
            if (sound.Track == SoundTrack.Animal) nextAnimal = now + Random.Shared.Next(4, 10) * 1000;
        }
    }

    internal void OnScreenChanged(bool on)
    {
        lock (gate)
        {
            if (closed || lit == on) return;
            lit = on;
            if (on == false) player.Stop(SoundTrack.Action);
            RestartSources();
        }
    }

    static readonly SoundTrack[] AmbientTracks = [SoundTrack.Animal, SoundTrack.Detail, SoundTrack.Windmill, SoundTrack.Fan];
    const string Key = "LifeSimulation/Sound";
    readonly Lock gate = new();
    readonly Dictionary<SceneSound, long> due = [];
    readonly Dictionary<SoundTrack, SceneSound> playing = [];
    HashSet<SceneSound> sources = [];
    bool lit;
    bool closed;
    string? visible;
    string? lastSound;
    long lastAction = -6000;
    long nextAnimal;

    void RestartSources()
    {
        foreach (SoundTrack track in AmbientTracks) player.Stop(track);
        playing.Clear();
        due.Clear();
        nextAnimal = 0;
        if (lit && Levels.Ambience > 0)
            foreach (SceneSound source in sources) StartSource(source);
    }

    void StartSource(SceneSound source)
    {
        if (source.Loops) player.Play(source, Levels.Ambience / 100f);
        else due[source] = Environment.TickCount64 + (source.Track == SoundTrack.Animal
            ? Random.Shared.Next(0, 3001) : Random.Shared.Next(2000, 13001));
    }
}
