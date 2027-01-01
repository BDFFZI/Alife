using Alife.Framework;
using Alife.Function.DeskPet;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using Alife.Function.Rendering;

namespace Alife.Test.DeskPet;

public sealed class VideoPlaybackTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void PoseLoadsClipPathAtSvgRootOrInsideDefs(bool useDefs)
    {
        using SkiaSharp.SKBitmap bitmap = new(2, 2);
        bitmap.Erase(SkiaSharp.SKColors.White);
        using SkiaSharp.SKData data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        string clip = """<clipPath id="front"><path d="M0 1H2V2H0Z"/></clipPath>""";
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="2" height="2">
              {(useDefs ? $"<defs>{clip}</defs>" : clip)}
              <image href="data:image/png;base64,{Convert.ToBase64String(data.ToArray())}" clip-path="url(#front)"/>
            </svg>
            """;
        SpriteTexture front = PetArtwork.Load("data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg)));
        Assert.That((front.Width, front.Height), Is.EqualTo((2, 2)));
    }

    [Test]
    public async Task TransparentMarginsDoNotMoveTheMirroredSpriteOrItsHitbox()
    {
        byte[] pixels = new byte[240 * 240 * 4];
        pixels[(240 * 20 + 60) * 4 + 3] = 1;
        pixels[(240 * 219 + 159) * 4 + 3] = 255;
        Rectangle content = WebmClip.ExpandContent(pixels, 240, Rectangle.Empty);
        Assert.That(content, Is.EqualTo(new Rectangle(60, 20, 100, 200)));
        Array.Clear(pixels);
        Assert.That(WebmClip.ExpandContent(pixels, 240, content), Is.EqualTo(content));
        Player player = new();
        await using VideoPresentation view = player.View;
        VideoFrame frame = player.Tick(1) with { Mirrored = true, Position = new(10, 20), Size = new(240, 240) };
        Sprite actor = view.Compose(frame, new(240, 240), TimeSpan.Zero, content).Single();
        Assert.That(actor.Bounds, Is.EqualTo(new Rectangle(270, 120, 300, 600)));
        Assert.That(actor.Source, Is.EqualTo(content));
        Assert.That(actor.HitBox!.Value.Location, Is.EqualTo(new Point(-240, -60)));
    }

    [Test]
    public void PointerUsesLogicalPixelsDoubleTapAndStrokeReversal()
    {
        VideoLayout layout = new(DispatchProxy.Create<IAlifeApplication, PetWindowTests.ClientProxy>(), new(), new());
        System.Collections.Concurrent.ConcurrentQueue<InputSignal> signals = new();
        VideoPointer pointer = new(layout, signals);
        pointer.Receive(new("actor", PointerKind.Down, new(300, 600), 2));
        for (int i = 0; i < 2; i++)
        {
            pointer.Receive(new("actor", PointerKind.Down, new(300, 600), 0));
            pointer.Receive(new("actor", PointerKind.Up, new(300, 600), 0));
        }
        Assert.That(signals.Select(e => e.Type), Is.EqualTo(new[] { "grab", "release", "grab", "release", "poke" }));
        Assert.That(signals.Last().Position, Is.EqualTo(new System.Numerics.Vector2(100, 200)));
        signals.Clear();
        long now = Stopwatch.GetTimestamp();
        pointer.Sample(new(50, 100), now);
        pointer.Sample(new(110, 100), now + Stopwatch.Frequency / 10);
        pointer.Sample(new(50, 100), now + Stopwatch.Frequency / 5);
        pointer.Sample(new(110, 100), now + Stopwatch.Frequency / 4);
        Assert.That(signals.Single().Type, Is.EqualTo("stroke"));
    }

    [Test]
    public void NativeCaptionTracksSpeechAndAvoidsCoveringTheActor()
    {
        VideoLayout layout = new(DispatchProxy.Create<IAlifeApplication, PetWindowTests.ClientProxy>(), new(), new());
        PetCaptions captions = new(layout);
        captions.Subtitle("这是一句测试字幕。");
        Sprite above = captions.Draw(new(700, 950, 240, 240))!.Value;
        Assert.That(above.Bounds.Bottom, Is.EqualTo(950));
        Assert.That(above.Bounds.Right, Is.LessThanOrEqualTo(1080));
        Assert.That(above.HitBox, Is.EqualTo(Rectangle.Empty));
        Sprite below = captions.Draw(new(50, 20, 240, 240))!.Value;
        Assert.That(below.Bounds.Top, Is.EqualTo(260));
        captions.Subtitle(null);
        Assert.That(captions.Draw(new(50, 20, 240, 240)), Is.Null);
    }

    [Test]
    public void CaptionReflowsWhenScreenNarrowsAndWidensWithoutNewText()
    {
        IAlifeApplication app = DispatchProxy.Create<IAlifeApplication, PetWindowTests.ClientProxy>();
        PetWindowTests.ClientProxy client = (PetWindowTests.ClientProxy)app;
        VideoLayout layout = new(app, new(), new());
        PetCaptions captions = new(layout);
        captions.Subtitle("一二三四五六七八九十一二三四五六七八");
        Rectangle actor = new(0, 600, 360, 360);
        Rectangle original = captions.Draw(actor)!.Value.Bounds;
        client.ScreenSize = new(480, 1080);
        layout.RefreshArea();
        Rectangle narrow = captions.Draw(actor)!.Value.Bounds;
        Assert.That(narrow.Right, Is.LessThanOrEqualTo(480));
        Assert.That(narrow.Height, Is.GreaterThan(original.Height));
        client.ScreenSize = new(1080, 2400);
        layout.RefreshArea();
        Assert.That(captions.Draw(actor)!.Value.Bounds, Is.EqualTo(original));
    }

    [TestCase(0, 885)]
    [TestCase(148, 885)]
    [TestCase(0, 1079)]
    [TestCase(235, 885)]
    public void LargeLandscapePetKeepsAllCaptionRowsOnScreen(int y, int height)
    {
        IAlifeApplication app = DispatchProxy.Create<IAlifeApplication, PetWindowTests.ClientProxy>();
        PetWindowTests.ClientProxy client = (PetWindowTests.ClientProxy)app;
        client.ScreenSize = new(2460, 1080);
        client.Dpi = 295f / 160;
        PetCaptions captions = new(new VideoLayout(app, new(), new()));
        captions.Subtitle("第一行\n第二行\n第三行");
        Rectangle bounds = captions.Draw(new(600, y, height, height))!.Value.Bounds;
        Assert.That(bounds.Height, Is.EqualTo(159));
        Assert.That(new Rectangle(Point.Empty, client.ScreenSize).Contains(bounds), Is.True);
    }

    [Test]
    public void IdleWaitsAfterSpeechAndIgnoresEarlierClipEnd()
    {
        Player player = new();
        Assert.That(player.Tick(30, speaking: true).Key, Is.EqualTo("idle"));
        Assert.That(player.Tick(37).Key, Is.EqualTo("idle"));
        VideoFrame idle = player.Tick(47);
        Assert.That(idle.Key, Is.EqualTo("blink"));
        player.View.Signals.Enqueue(new("stroke", new(25, 40), Stopwatch.GetTimestamp()));
        VideoFrame stroke = player.Tick(48);
        Assert.That(stroke.Key, Is.EqualTo("stroke"));
        player.End(idle);
        Assert.That(player.Tick(49).Id, Is.EqualTo(stroke.Id));
        player.End(stroke);
        Assert.That(player.Tick(50).Key, Is.EqualTo("idle"));
    }

    [TestCase(1, true)]
    [TestCase(2, false)]
    public async Task StageSharesOriginAndClockThenRestoresSprite(int slot, bool sound)
    {
        Player player = new();
        string key = "/show/" + slot;
        StageClip stage = new(key, 15, 123456, slot == 2, slot == 1, 480, 240, new(20, 150), new(320, 160));
        Task finished = player.Clips.PlayMotion(key);
        VideoFrame frame = player.Tick(1, stage: stage);
        await using VideoPresentation view = player.View;
        Sprite actor = view.Compose(frame, new(480, 240), TimeSpan.Zero).Single();
        Assert.That(frame.Stage, Is.SameAs(stage));
        Assert.That(frame.Sound, Is.EqualTo(sound));
        Assert.That(actor.FlipX, Is.EqualTo(stage.Mirror));
        Assert.That(actor.Bounds, Is.EqualTo(new Rectangle(60, 450, 960, 480)));
        Assert.That(actor.HitBox, Is.EqualTo(Rectangle.Empty));
        player.End(frame);
        VideoFrame idle = player.Tick(2, stage: stage);
        Assert.That(finished.IsCompletedSuccessfully, Is.True);
        Assert.That(idle.Key, Is.EqualTo("idle"));
        Assert.That(idle.Stage, Is.Null);
        Assert.That(view.Compose(idle, new(240, 240), TimeSpan.Zero).Single().HitBox, Is.Not.EqualTo(Rectangle.Empty));
    }

    [Test]
    public void StageUsesScaledFootAnchorsAndStaysOnScreen()
    {
        Size canvas = new(480, 240);
        VideoDeskPetPack.Slot[] slots = [
            new() { File = "left.webm", X = 130, Y = 224 },
            new() { File = "right.webm", X = 350, Y = 220 }
        ];
        StageLayout stage = StageLayout.Fit(canvas, .5f, new(0, 0, 600, 400),
            [new(500, 370), new(590, 398)], slots)!;
        Assert.That(stage.Origin, Is.EqualTo(new System.Numerics.Vector2(360, 273)));
        Assert.That(stage.Targets[0], Is.EqualTo(new System.Numerics.Vector2(425, 385)));
        Assert.That(stage.Targets[1], Is.EqualTo(new System.Numerics.Vector2(535, 383)));
        Assert.That(StageLayout.Fit(canvas, 1, new(0, 0, 300, 300),
            [new(50, 200), new(250, 200)], slots), Is.Null);
    }

    [Test]
    public void TargetedClipStartsOnArrivalFacingItsOwnDirection()
    {
        Player player = new();
        Task walk = player.Movement.Start(new(150, 300), new(40, 300), 1);
        Task motion = player.Clips.PlayMotion(":target", false);
        long start = player.Movement.Current!.Started;
        VideoFrame walking = player.At(start + Stopwatch.Frequency / 2);
        Assert.That(walking.Key, Is.EqualTo("move"));
        Assert.That(walking.Mirrored, Is.True);
        VideoFrame arrived = player.At(start + Stopwatch.Frequency);
        Assert.That(walk.IsCompletedSuccessfully, Is.True);
        Assert.That(arrived.Key, Is.EqualTo(":target"));
        Assert.That(arrived.Mirrored, Is.False);
        Assert.That(motion.IsCompleted, Is.False);
        player.End(arrived);
        Assert.That(player.At(start + Stopwatch.Frequency * 2).Id, Is.EqualTo(arrived.Id));
        Assert.That(motion.IsCompletedSuccessfully, Is.True);
        Assert.That(player.At(start + Stopwatch.Frequency * 3).Key, Is.EqualTo("idle"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TargetedRepeatKeepsDirectionAndRestartsWithoutIdle(bool mirror)
    {
        Player player = new();
        Task first = player.Clips.PlayMotion(":target", mirror);
        VideoFrame clip = player.Tick(1);
        player.End(clip);
        Assert.That(player.Tick(2).Id, Is.EqualTo(clip.Id));
        Assert.That(first.IsCompletedSuccessfully, Is.True);
        Task repeat = player.Clips.PlayMotion(":target", mirror);
        VideoFrame next = player.Tick(3);
        Assert.That(next.Key, Is.EqualTo(clip.Key));
        Assert.That(next.Mirrored, Is.EqualTo(mirror));
        Assert.That(next.Id, Is.GreaterThan(clip.Id));
        player.End(next);
        player.Tick(4);
        Assert.That(repeat.IsCompletedSuccessfully, Is.True);
    }

    [TestCase(200)]
    [TestCase(360)]
    public async Task LayeredPlaybackWaitsForFirstFrameAndExitsCleanly(int width)
    {
        Player player = new();
        Task<bool> ready = player.Begin(() => Assert.Fail("正常结束不应通知中断"), width);
        VideoFrame enter = player.Tick(1);
        Assert.That(ready.IsCompleted, Is.False);
        Assert.That(enter.Size.Width, Is.EqualTo(240));
        Assert.That(enter.Position.X, Is.EqualTo((width - 240) / 2f));
        player.Ready(enter);
        player.End(enter);
        VideoFrame loop = player.Tick(2);
        Assert.That(ready.IsCompletedSuccessfully && await ready, Is.True);
        Assert.That(loop.Key, Is.EqualTo("#loop"));
        Assert.That(loop.Loop, Is.True);
        Assert.That(loop.Sound, Is.False);
        Task finished = player.Poses.End();
        VideoFrame exit = player.Tick(3);
        Assert.That(exit.Key, Is.EqualTo("#exit"));
        Assert.That(finished.IsCompleted, Is.False);
        player.End(exit);
        Assert.That(player.Tick(4).Key, Is.EqualTo("idle"));
        Assert.That(finished.IsCompletedSuccessfully, Is.True);
    }

    [Test]
    public async Task HiddenPoseDecodesItsFirstFrameLoopsAndEnds()
    {
        Player player = new();
        using SkiaSharp.SKBitmap bitmap = new(2, 2);
        bitmap.Erase(SkiaSharp.SKColors.Transparent);
        using SkiaSharp.SKData png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        string layer = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
        WebmClip.LoadColorLibrary();
        try
        {
            await using VideoPresentation view = player.View;
            Task<bool> ready = player.Begin(() => Assert.Fail("隐藏不应中断姿势"), layer: layer);
            await view.SetVisibleAsync(false);
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            while (player.Poses.Current?.Key != "#loop") await TickAsync();
            Assert.That(ready.IsCompletedSuccessfully && await ready, Is.True);
            Task finished = player.Poses.End();
            while (finished.IsCompleted == false) await TickAsync();
            Assert.That(player.Poses.Current, Is.Null);
            Assert.That(view.Visible, Is.False);

            async Task TickAsync()
            {
                VideoFrame frame = player.At(Stopwatch.GetTimestamp());
                await Task.Delay(await view.PresentAsync(frame), timeout.Token);
            }
        }
        finally { WebmClip.ReleaseColorLibrary(); }
    }

    [Test]
    public async Task DragInterruptsLayerAndLateEndCannotRestartIt()
    {
        Player player = new();
        TaskCompletionSource interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> ready = player.Begin(() => interrupted.SetResult());
        VideoFrame enter = player.Tick(1);
        player.Ready(enter);
        player.Tick(2);
        Assert.That(ready.IsCompletedSuccessfully && await ready, Is.True);
        // 测试窗口中的鼠标位于逻辑坐标 (200, 300)，从左侧 12 像素处开始拖动。
        player.View.Signals.Enqueue(new("grab", new(188, 300), Stopwatch.GetTimestamp()));
        VideoFrame drag = player.Tick(3);
        Assert.That(drag.Key, Is.EqualTo("grabbed"));
        await interrupted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        player.End(enter);
        player.View.Signals.Enqueue(new("cancel", default, Stopwatch.GetTimestamp()));
        Assert.That(player.Tick(4).Key, Is.EqualTo("idle"));
    }

    sealed class Player
    {
        public ClipPlayback Clips { get; } = new();
        public MovementModule Movement { get; } = new();
        public PosePlayback Poses { get; } = new();
        public VideoPresentation View { get; }

        public Player()
        {
            string uri = new Uri(Path.Combine(AppContext.BaseDirectory, "Fixtures", "transparent.webm")).AbsoluteUri;
            foreach (string key in new[] { "idle", "blink", "stroke", "#enter", "#loop", "#exit", "/show/1", "/show/2" })
                pack.Animations.Add(key, new(key, uri));
            pack.Poses.Add("test", new() { Enter = "enter", Loop = "loop", Exit = "exit",
                Top = 50, Height = 160, Hitbox = [70, 30, 100, 160] });
            VideoLayout layout = new(DispatchProxy.Create<IAlifeApplication, PetWindowTests.ClientProxy>(), pack, new());
            View = new(layout, pack, 0, false, _ => Assert.Fail(), NullLogger<VideoDeskPet>.Instance);
            IdleModule idle = new(pack, false, layout.Dimensions.Width, layout.Physics.Position.X, 0);
            frames = new(pack, layout, Clips, Movement, Poses, idle, NullLogger<VideoDeskPet>.Instance);
        }

        public Task<bool> Begin(Action interrupted, int width = 200, string? layer = null) =>
            Poses.Begin(pack, "test", new(0, 100, width, 160), layer ?? "back", layer ?? "front", interrupted);

        public VideoFrame Tick(int seconds, bool speaking = false, StageClip? stage = null) =>
            At(seconds * Stopwatch.Frequency, speaking, stage);

        public VideoFrame At(long now, bool speaking = false, StageClip? stage = null) =>
            frames.Update(View.Signals, now, .016f, false, speaking, stage != null, stage);

        public void Ready(VideoFrame frame) =>
            View.Signals.Enqueue(new("poseReady", default, 0, frame.Key, frame.Id));

        public void End(VideoFrame frame) =>
            View.Signals.Enqueue(new("ended", default, 0, frame.Key, frame.Id));

        readonly VideoDeskPetPack pack = new() { IdleMotions = ["blink"] };
        readonly FramePlayback frames;
    }
}
