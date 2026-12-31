using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace Alife.Function.DeskPet;

internal sealed class InteractionModule(VideoDeskPetPack data, VideoLayout layout, ClipPlayback playback,
    MovementModule movement, PosePlayback poses)
{
    public List<string> Notices { get; } = [];
    public string? Line { get; private set; }
    public bool Released { get; private set; }
    public int SwayDirection { get; set; }

    public void BeginFrame(long now, bool notify)
    {
        this.now = now;
        this.notify = notify;
        Line = null;
        Released = false;
        Notices.Clear();
        combo.ClearIfExpired(now);
    }

    public void Handle(InputSignal e, float dt)
    {
        switch (e.Type)
        {
            case "eat":
                recycledIcons.Enqueue(e.Icon);
                React("吃文件", "eat", fileName: e.Value);
                break;
            case "grab":
                if (pet.Grab(e.Position))
                {
                    if (movement.Current != null && playback.TargetMirror.HasValue) playback.Interrupt();
                    movement.End();
                    SwayDirection = 0;
                    browserPointer = e.Position;
                    samples.Clear();
                    AddSample(e.Time, e.Position);
                }
                break;
            case "pointer" when pet.IsGrabbed:
                browserPointer = e.Position;
                AddSample(e.Time, e.Position);
                break;
            case "release" when pet.IsGrabbed:
            case "cancel" when pet.IsGrabbed:
                bool cancelled = e.Type == "cancel";
                if (cancelled == false)
                {
                    Drag(e.Position, dt);
                    AddSample(e.Time, e.Position);
                }
                bool tap = pet.IsTapCandidate && cancelled == false;
                pet.Release(GetThrowVelocity(), cancelled);
                Released = true;
                shortReleases = tap ? shortReleases + 1 : 0;
                if (tap == false && cancelled == false && pet.IsResting) React("放下", "drop");
                break;
            case "stroke":
            case "poke":
                // 长按或拖拽后也可能收到双击事件。
                if (e.Type == "poke")
                {
                    if (shortReleases < 2) break;
                    shortReleases = 0;
                }
                if (poses.Current != null || pet.IsResting == false || movement.Current != null || playback.Clip == "eat") break;
                if (data.Animations.ContainsKey(e.Type)) playback.Interrupt(e.Type);
                React(e.Type == "poke" ? "戳击" : "抚摸", e.Type, e.Position * layout.Dpi);
                break;
        }
    }

    public byte[]? Step(float dt)
    {
        if (pet.IsGrabbed)
        {
            Vector2 cursor = OperatingSystem.IsWindows() ? layout.NativePointer() : browserPointer;
            Drag(cursor, dt);
            if (OperatingSystem.IsWindows()) AddSample(now, cursor);
        }
        else if (Released == false)
        {
            pet.Step(dt);
            if (pet.ThrowReaction == "dizzy") React("撞晕", "dizzy");
            else if (pet.ThrowReaction == "fall") React("摔倒", "fall");
        }

        if (poses.Current != null || pet.IsResting == false || playback.Clip == "eat" ||
            recycledIcons.TryDequeue(out byte[]? icon) == false) return null;
        movement.End();
        playback.Interrupt("eat");
        return icon;
    }

    readonly VideoDeskPetPhysics pet = layout.Physics;
    readonly InteractionCombo combo = new();
    readonly Queue<byte[]?> recycledIcons = new();
    readonly List<(long Time, Vector2 Position)> samples = [];
    int shortReleases;
    long now;
    bool notify;
    Vector2 browserPointer;

    void React(string action, string key, Vector2? position = null, string? fileName = null)
    {
        if (data.Lines.TryGetValue(key, out string[]? choices))
            Line = choices[Random.Shared.Next(choices.Length)];
        if (notify &&
            combo.Record(action, now, position ?? layout.ScreenCenter(pet.Position), fileName) is string notification)
            Notices.Add(notification);
    }

    void Drag(Vector2 cursor, float dt)
    {
        Vector2 previous = pet.Position;
        bool wasTap = pet.IsTapCandidate;
        bool newDrag = pet.Drag(cursor, dt);
        if (wasTap && pet.IsTapCandidate == false)
        {
            poses.Finish(true);
            playback.Interrupt();
            React("提起", "lift", layout.ScreenCenter(previous));
        }
        if (pet.ShakeDizzyTriggered) React("晃晕", "shakeDizzy");
        else if (newDrag) React("拖拽", "drag");
    }

    void AddSample(long time, Vector2 point)
    {
        // Do not use a sample later than the pointer-up event to estimate its velocity.
        if (samples.Count > 0 && time <= samples[^1].Time) return;
        while (samples.Count > 0 && Stopwatch.GetElapsedTime(samples[0].Time, time).TotalMilliseconds > 100)
            samples.RemoveAt(0);
        samples.Add((time, point));
    }

    Vector2 GetThrowVelocity()
    {
        if (samples.Count < 2) return Vector2.Zero;
        (long firstTime, Vector2 first) = samples[0];
        (long lastTime, Vector2 last) = samples[^1];
        double seconds = Stopwatch.GetElapsedTime(firstTime, lastTime).TotalSeconds;
        return seconds < .012 ? Vector2.Zero : (last - first) / (float)seconds;
    }
}
