using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.Rendering;
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

internal sealed class VideoPresentation : IAsyncDisposable
{
    public ConcurrentQueue<InputSignal> Signals { get; } = new();
    public PetCaptions Captions { get; }
    public ClipSound Audio { get; }
    public int MouthLevel { get; set; }
    public bool Visible => visible;

    public VideoPresentation(VideoLayout layout, VideoDeskPetPack pack, int volume, bool hasSpeech,
        Action<int> ended, ILogger logger)
    {
        this.layout = layout;
        this.pack = pack;
        this.hasSpeech = hasSpeech;
        this.ended = ended;
        this.logger = logger;
        Captions = new(layout);
        Audio = new(volume, logger);
        pointer = new(layout, Signals);
        layer.Pointer += pointer.Receive;
#if WINDOWS
        if (layout.CanRecycle) layer.FileDropped += OnFileDropped;
#endif
        if (pack.Mouth is { Amplitude: > 0 } strip)
        {
            mouth = SpriteTexture.Load(new Uri(pack.MouthUri!).LocalPath);
            if (mouth.Width % 4 != 0 || strip.X + mouth.Width / 4 > pack.Size.Width || strip.Y + mouth.Height > pack.Size.Height)
                throw new InvalidDataException("嘴型图需要四格等宽，且单格不能超出画布。");
        }
    }

    public async Task SetVisibleAsync(bool value)
    {
        await submit.WaitAsync();
        try
        {
            if (visible == value) return;
            visible = value;
            await layer.PresentAsync(value ? sprites : []);
        }
        finally { submit.Release(); }
    }

    public async Task<int> PresentAsync(VideoFrame frame)
    {
        bool changed = frame.Id != id;
        if (finished && changed == false) return frame.Interval;
        TimeSpan elapsed;
        try
        {
            if (changed) Start(frame);
            elapsed = frame.Stage is { } stage
                ? TimeSpan.FromMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - stage.StartAt)
                : Stopwatch.GetElapsedTime(start);
            if (elapsed < TimeSpan.Zero) return Math.Min(frame.Interval, (int)-elapsed.TotalMilliseconds + 1);
            TimeSpan duration = video!.Info.Duration;
            if (elapsed >= duration && frame.Loop == false)
            {
                if (started == false) throw new InvalidDataException("已错过合演时间。");
                if (frame.Stage != null) ended(frame.Stage.Id);
                Finish(frame, "ended");
                return 1;
            }
            long period = elapsed.Ticks / duration.Ticks;
            elapsed = TimeSpan.FromTicks(elapsed.Ticks % duration.Ticks);
            video.Advance(elapsed);
            if (started == false || period != cycle) Audio.Play(elapsed);
            cycle = period;
        }
        catch (Exception error) when (frame.Id != 0)
        {
            logger.LogError(error, "播放视频桌宠动作失败 {Key}", frame.Key);
            Finish(frame, "error");
            return 1;
        }

        await submit.WaitAsync();
        try
        {
            sprites = Compose(frame, video.Texture, video.Timestamp, video.Content);
            if (visible) await layer.PresentAsync(sprites);
            if (started == false && frame.Pose != null)
                Signals.Enqueue(new("poseReady", default, 0, frame.Key, frame.Id));
            started = true;
        }
        finally { submit.Release(); }

        return Math.Clamp((int)Math.Ceiling((video.Next - elapsed).TotalMilliseconds), 1, frame.Interval);
    }

    public async ValueTask DisposeAsync()
    {
        Audio.Dispose();
        video?.Dispose();
        await layer.DisposeAsync();
    }

    readonly SpriteLayer layer = new();
    readonly VideoPointer pointer;
    readonly SemaphoreSlim submit = new(1);
    readonly VideoLayout layout;
    readonly VideoDeskPetPack pack;
    readonly bool hasSpeech;
    readonly Action<int> ended;
    readonly ILogger logger;
    readonly SpriteTexture? mouth;
    SpriteTexture? background, foreground, icon;
    PosePlayback.Session? pose;
    WebmClip? video;
    Sprite[] sprites = [];
    int id = -1;
    long start, cycle;
    volatile bool visible = true;
    bool started, finished;

    void Start(VideoFrame frame)
    {
        id = frame.Id;
        started = finished = false;
        video?.Dispose();
        VideoDeskPetPack.Clip clip = frame.Key switch {
            "grabbed" or "airborne" or "move" => pack.Animations.GetValueOrDefault(frame.Key, pack.Animations["idle"]),
            _ => pack.Animations[frame.Key]
        };
        video = WebmClip.Open(clip, frame.Stage is { } stage ? new(stage.Width, stage.Height) : pack.Size);
        if (frame.Key == "idle" || frame.Pose != null || frame.Stage != null) video.CheckAlpha();
        if (frame.Pose != pose)
        {
            background = frame.Pose == null ? null : PetArtwork.Load(frame.Pose.Background);
            foreground = frame.Pose == null ? null : PetArtwork.Load(frame.Pose.Foreground);
            pose = frame.Pose;
        }
        icon = frame.FileIcon == null ? null : PetArtwork.Decode(frame.FileIcon);
        Audio.Prepare(new Uri(clip.VideoUri).LocalPath, frame.Sound);
        start = Stopwatch.GetTimestamp();
    }

    void Finish(VideoFrame frame, string signal)
    {
        finished = true;
        Signals.Enqueue(new(signal, default, 0, frame.Key, frame.Id));
    }

    internal Sprite[] Compose(VideoFrame frame, SpriteTexture texture, TimeSpan timestamp, Rectangle content = default)
    {
        float dpi = layout.Dpi;
        Rectangle bounds = Scale(new(frame.Position.X, frame.Position.Y, frame.Size.Width, frame.Size.Height));
        Rectangle hit = frame.Stage != null ? Rectangle.Empty : Scale(frame.Pose?.Hit ?? layout.Hitbox);
#if WINDOWS
        if (visible && frame.Stage == null && frame.Pose == null) pointer.Hover(bounds, hit);
#endif
        Sprite actor = new("actor", texture, bounds, Z: 100, HitBox: hit, FlipX: frame.Mirrored);
        if (content.IsEmpty == false && frame.Stage == null && frame.Pose == null)
        {
            Rectangle cropped = Part(content.X, content.Y, content.Width, content.Height);
            hit.Offset(bounds.X - cropped.X, bounds.Y - cropped.Y);
            actor = actor with { Bounds = cropped, Source = content, HitBox = hit };
        }
        List<Sprite> items = [];
        if (pose != null) items.Add(new("back", background!, Scale(pose.Bounds), 99, Rectangle.Empty));
        items.Add(actor);
        if (pose != null) items.Add(new("front", foreground!, Scale(pose.Bounds), 101, Rectangle.Empty));
        if (frame.Key == "idle" && mouth != null)
        {
            VideoDeskPetPack.MouthStrip strip = pack.Mouth!;
            int level = hasSpeech ? MouthLevel : Captions.MouthLevel();
            int cell = Math.Clamp((int)MathF.Round(level * strip.Amplitude), 0, 4);
            int width = mouth.Width / 4;
            if (cell > 0) items.Add(new("mouth", mouth, Part(strip.X, strip.Y, width, mouth.Height), 101,
                Rectangle.Empty, new((cell - 1) * width, 0, width, mouth.Height), frame.Mirrored));
        }
        if (icon != null && pack.FileIcon is { } track)
        {
            for (int i = track.Length - 1; i >= 0; i--)
            {
                int[] box = track[i];
                if (box[0] > timestamp.TotalMilliseconds) continue;
                if (box.Length == 5) items.Add(new("icon", icon, Part(box[1], box[2], box[3], box[4]), 101, Rectangle.Empty));
                break;
            }
        }
        lock (Captions)
            if (Captions.Draw(bounds) is { } caption) items.Add(caption);
        return items.ToArray();

        Rectangle Scale(RectangleF rect) => Rectangle.FromLTRB((int)Math.Round(rect.Left * dpi), (int)Math.Round(rect.Top * dpi),
            (int)Math.Round(rect.Right * dpi), (int)Math.Round(rect.Bottom * dpi));

        Rectangle Part(int x, int y, int width, int height)
        {
            if (frame.Mirrored) x = texture.Width - x - width;
            float sx = (float)bounds.Width / texture.Width, sy = (float)bounds.Height / texture.Height;
            return new(bounds.X + (int)Math.Round(x * sx), bounds.Y + (int)Math.Round(y * sy),
                Math.Max(1, (int)Math.Round(width * sx)), Math.Max(1, (int)Math.Round(height * sy)));
        }
    }

#if WINDOWS
    void OnFileDropped(string sprite, string path)
    {
        if (pose != null) return;
        Thread confirmation = new(() => WindowsRecycleDrop.Confirm(path, (name, image) =>
            Signals.Enqueue(new("eat", default, Stopwatch.GetTimestamp(), name, Icon: image)))) { IsBackground = true };
        confirmation.SetApartmentState(ApartmentState.STA);
        confirmation.Start();
    }
#endif
}
