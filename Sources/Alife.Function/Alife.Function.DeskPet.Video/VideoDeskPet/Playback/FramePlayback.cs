using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Numerics;
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

internal sealed record StageClip(string Key, int Id, long StartAt, bool Mirror, bool Sound,
    int Width, int Height, Vector2 Origin, Size Size);

internal readonly record struct VideoFrame(string Key, int Id, bool Mirrored, int Interval,
    Vector2 Position, Size Size, StageClip? Stage, PosePlayback.Session? Pose, byte[]? FileIcon)
{
    public bool Sound => Pose == null && (Stage?.Sound ?? true);
    public bool Loop => Key == Pose?.Loop || Key is "idle" or "grabbed" or "airborne" or "shake" or "move";
}

// 所有输入在同一帧按到达顺序处理。只在此处选择最终画面。
internal sealed class FramePlayback(VideoDeskPetPack data, VideoLayout layout, ClipPlayback playback,
    MovementModule movement, PosePlayback poses, IdleModule idle, ILogger logger)
{
    public InteractionModule Interaction { get; } = new(data, layout, playback, movement, poses);

    public VideoFrame Update(ConcurrentQueue<InputSignal> signals, long now, float dt, bool notify,
        bool talking, bool invited, StageClip? stage)
    {
        Interaction.BeginFrame(now, notify);
        bool motionEnded = false, replay = false;
        while (signals.TryDequeue(out InputSignal e))
        {
            switch (e.Type)
            {
                case "poseReady":
                    if (e.PlaybackId == playbackId && shownPose == poses.Current)
                        shownPose?.Ready.TrySetResult(true);
                    break;
                case "ended":
                case "error":
                    if (e.PlaybackId != playbackId) break;
                    bool failed = e.Type == "error";
                    if (failed) logger.LogError("桌宠视频播放失败 {Clip}", e.Value);
                    if (shownPose != null)
                    {
                        poses.Advance(shownPose, visible, failed);
                        break;
                    }
                    if (visible == "sway")
                    {
                        Interaction.SwayDirection = 0;
                        replay = !failed;
                    }
                    pet.FinishThrowReaction();
                    idle.Finish(e.Value, now);
                    motionEnded |= playback.Finish(shownRequest, e.Value, failed);
                    break;
                default:
                    Interaction.Handle(e, dt);
                    break;
            }
        }

        byte[]? icon = Interaction.Step(dt);
        bool moving = movement.Current != null;
        if (movement.Current?.Advance(pet, now) == true) movement.End();
        bool busy = moving || poses.Current != null || invited || playback.Clip != null || talking;
        idle.Update(pet, layout.Area, now, busy, moving || Interaction.Released);
        return Select(stage, invited, motionEnded, replay, icon);
    }

    readonly VideoDeskPetPhysics pet = layout.Physics;
    readonly bool hasSway = data.Animations.ContainsKey("sway");
    int playbackId;
    int shownRequest = -1;
    string visible = "idle";
    bool mirrored, together;
    PosePlayback.Session? shownPose;

    VideoFrame Select(StageClip? stage, bool invited, bool motionEnded, bool replay, byte[]? icon)
    {
        MoveRequest? walking = movement.Current ?? idle.Stroll;
        string state = walking == null ? pet.State : "move";
        if (state != "grabbed") Interaction.SwayDirection = 0;
        else if (hasSway && Interaction.SwayDirection == 0) Interaction.SwayDirection = pet.SwayDirection;
        int swayDirection = Interaction.SwayDirection;
        PosePlayback.Session? pose = poses.Current;
        string? requested = pose?.Key ?? playback.Clip ?? idle.Motion;
        // 保留末帧及其朝向一拍，给调用方接续下一段，避免切到待机或反向重播。
        bool hold = state == "idle" && motionEnded && requested is null && together == false;
        string next = pose != null ? pose.Key : state switch
        {
            "armed" => visible,
            "idle" when hold => visible,
            "idle" => requested ?? "idle",
            "grabbed" when swayDirection != 0 => "sway",
            "shake" when data.Animations.ContainsKey("shake") == false => "grabbed",
            _ => state,
        };
        if (stage?.Key != requested || stage?.Key != next) stage = null;
        together = stage != null;
        bool faceLeft = hold ? mirrored : pose == null && (stage?.Mirror ?? walking?.FacesLeft ?? playback.TargetMirror ??
            (swayDirection == 0 ? pet.FacingLeft : swayDirection < 0));
        replay |= shownPose != pose || state == "idle" && requested != null && shownRequest != playback.Revision;
        shownPose = pose;
        if (state != "armed") shownRequest = playback.Revision;
        if (next != visible || mirrored != faceLeft || replay)
        {
            mirrored = faceLeft;
            visible = next;
            playbackId++;
        }

        int interval = pet.IsGrabbed && OperatingSystem.IsWindows() ? 8 : state == "idle" && invited == false ? 40 : 16;
        return new(visible, playbackId, mirrored, interval, stage?.Origin ?? pose?.Origin ?? pet.Position,
            stage?.Size ?? pose?.Size ?? layout.Dimensions, stage, pose, icon);
    }
}
