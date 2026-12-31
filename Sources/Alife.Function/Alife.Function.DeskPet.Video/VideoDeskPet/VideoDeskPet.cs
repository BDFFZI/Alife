using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.Speech;
using Alife.Function.SystemEvent;
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

[Module("视频桌宠",
    "用透明视频呈现桌宠的表情和动作，支持抚摸、拖拽、文件投喂和多角色合演。",
    defaultCategory: "Alife 官方/模型接入/桌宠模型", EditorUI = typeof(VideoDeskPetUI))]
public sealed partial class VideoDeskPet(
    IAlifeApplication application, PluginSystem pluginSystem, ChatMessageStatistics statistics, ILogger<VideoDeskPet> logger,
    Interactor<VideoDeskPet> interactor, ISpeechService? speechService = null, XmlFunctionCaller? functionCaller = null)
    : ChatBehaviour, IConfigurable<VideoDeskPetConfig>, IDeskPet, IDeskPetAnimation, IDeskPetBody
{
    public static string PackRoot { get; } = Path.Combine(AlifePath.StorageFolderPath, "VideoDeskPet", "Packs");
    public VideoDeskPetConfig Configuration { get; set; } = new();
    // 视频桌宠不再显示输入框；保留接口事件，避免共享桌宠服务为 Live2D 订阅时受影响。
    public event Action<string>? OnInput { add { } remove { } }
    public event Action<string>? OnInteracted;
    public string[] SupportedExpressions => pack?.Expressions?.Keys.ToArray() ?? [];
    public string[] SupportedMotions => pack?.Motions?.Keys.ToArray() ?? [];
    public RectangleF BodyBounds => layout.BodyBounds;

    public static async Task EnsurePackAsync(string folder, IProgress<(string Step, float? Fraction)>? progress = null)
    {
        if (Directory.Exists(Path.Combine(PackRoot, folder)))
        {
            await LoadLocalAsync(folder, progress);
            return;
        }

        progress?.Report(("正在获取角色包目录", null));
        OnlinePetPack[] catalog = await OnlinePetPack.ListAsync();
        OnlinePetPack pack = catalog.FirstOrDefault(item => item.Name == folder)
            ?? throw new InvalidOperationException($"官方目录中没有找到角色包“{folder}”。");
        await pack.InstallAsync(PackRoot, progress);
    }

    static async Task<VideoDeskPetPack> LoadLocalAsync(string folder, IProgress<(string Step, float? Fraction)>? progress)
    {
        await OnlinePetPack.UpdateAsync(folder, progress);
        return VideoDeskPetPack.Load(PackRoot, folder);
    }

    public static string[] FindPacks()
    {
        if (Directory.Exists(PackRoot) == false) return [];
        return Directory.EnumerateDirectories(PackRoot)
            .Where(path => File.Exists(Path.Combine(path, "manifest.json")) || File.Exists(Path.Combine(path, VideoDeskPetPack.IdleFile)))
            .Select(Path.GetFileName)
            .OfType<string>().Where(VideoDeskPetPack.IsPathPart).OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }

    public Task SetVisibleAsync(bool visible) => presentation?.SetVisibleAsync(visible) ?? Task.CompletedTask;

    public Task ShowUsing(bool isUsing)
    {
        this.isUsing = isUsing;
        if (isUsing == false) speaking = false;
        if (presentation is { } view) lock (view.Captions) view.Captions.Working(isUsing);
        return Task.CompletedTask;
    }

    public Task ShowSubtitle(string? subtitle)
    {
        speaking = string.IsNullOrEmpty(subtitle) == false;
        if (presentation is { } view) lock (view.Captions) view.Captions.Subtitle(subtitle);
        return Task.CompletedTask;
    }

    public Task ShowExpression(string? expression) => PlayOption(pack?.Expressions, expression);
    public Task ShowMotion(string? motion) => PlayOption(pack?.Motions, motion);

    Task PlayOption(Dictionary<string, string>? options, string? name)
    {
        lock (gate)
        {
            if (options is null || loop is not { IsCompleted: false } || playback.TargetMirror.HasValue) return Task.CompletedTask;
            if (name is null)
            {
                playback.CancelMotions(options);
                return Task.CompletedTask;
            }
            return poses.Current == null && options.ContainsKey(name) ? playback.PlayMotion(name) : Task.CompletedTask;
        }
    }

    public Task<Vector2> GetPosition()
    {
        lock (gate) return Task.FromResult(layout == null ? Vector2.Zero : layout.ScreenCenter(layout.Physics.Position));
    }

    public Task Move(Vector2 offset, float seconds)
    {
        lock (gate)
        {
            if (presentation is null || loop is not { IsCompleted: false } || layout.Physics.IsResting == false ||
                float.IsFinite(offset.X) == false || float.IsFinite(offset.Y) == false ||
                float.IsFinite(seconds) == false) return Task.CompletedTask;
            if (invitation != null || offset == Vector2.Zero || playback.Clip == "eat") return Task.CompletedTask;
            poses.Finish(true);
            playback.Interrupt();
            Vector2 start = layout.Physics.Position;
            return movement.Start(start, start + offset / layout.Dpi, Math.Clamp(seconds, .016f, 30f));
        }
    }

    public async Task<bool> PlayAtAsync(string key, PointF target, Func<PointF, bool>? canStand = null)
    {
        Task walk, motion;
        lock (StageGate)
        lock (gate)
        {
            if (Configuration.AnimateFunctions == false || presentation is null || pack is null ||
                pack.TargetedMotions.TryGetValue(key, out VideoDeskPetPack.TargetedMotion? clip) == false)
                return false;
            if (invitation != null || Available() == false)
                throw new InvalidOperationException("桌宠正在移动或互动，暂时无法执行定点动作。");

            Size dimensions = layout.Dimensions;
            Vector2 contact = new((float)clip.X * dimensions.Width / pack.Size.Width,
                (float)clip.Y * dimensions.Height / pack.Size.Height);
            if (layout.Physics.PlanContact(target, contact, dimensions, canStand) is not { } plan) return false;
            // 移动期间播放器优先显示走路，到位的同一帧再切换到指定朝向。
            walk = WalkTo(plan.Position);
            motion = playback.PlayMotion(":" + key, plan.Mirrored);
        }
        await walk;
        await motion;
        return true;
    }

    public Task<bool> BeginPoseAsync(string pose, RectangleF bounds, string background, string foreground, Action interrupted)
    {
        lock (StageGate)
        lock (gate)
        {
            if (invitation != null || Available() == false) return Task.FromResult(false);
            return poses.Begin(pack!, pose, bounds, background, foreground, interrupted);
        }
    }

    public Task EndPoseAsync()
    {
        lock (gate) return poses.End();
    }

    string ResourceDirectory => Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath("Alife.Function.DeskPet.Video"), "Resources", "VideoDeskPet");
    readonly object gate = new();
    VideoPresentation? presentation;
    VideoDeskPetPack? pack;
    VideoLayout layout = null!;
    CancellationTokenSource? stop;
    Task? loop;
    readonly ThoughtModule thought = new(statistics);
    volatile bool isUsing, speaking;
    ISpeechService? activeSpeech;
    readonly MouthSequence mouthSequence = new();
    readonly ClipPlayback playback = new();
    readonly MovementModule movement = new();
    readonly PosePlayback poses = new();

    protected override async Task OnAwake()
    {
        try
        {
            string folder = Configuration.PackFolder;
            if (string.IsNullOrWhiteSpace(folder))
            {
                string[] folders = FindPacks();
                if (folders.Length != 1)
                    throw new InvalidOperationException("请先在「视频桌宠」中选择角色包。");
                folder = folders[0];
            }
            pack = await LoadLocalAsync(folder, Progress);
            layout = new VideoLayout(application, pack, Configuration);
            stop = CancellationTokenSource.CreateLinkedTokenSource(DestroyCancellationToken);
            CancellationToken token = stop.Token;
            VideoPresentation view = new(layout, pack, Configuration.SoundVolume, speechService != null, OnPerformanceEnded, logger);
            presentation = view;
            if (Configuration.MuteWhenScreenOff)
            {
                ScreenState.ScreenStateChanged += OnScreenStateChanged;
                OnScreenStateChanged(ScreenState.IsScreenOn);
            }
            await Task.Run(() => view.PresentAsync(new VideoFrame("idle", 0, false, 40, layout.Start,
                layout.Dimensions, null, null, null)), token);
            if (pack.Mouth is { Amplitude: > 0 } && speechService is not null)
            {
                activeSpeech = speechService;
                activeSpeech.AudioPlaying += OnAudioPlaying;
                activeSpeech.AudioStopped += OnAudioStopped;
            }
            if (functionCaller is not null)
            {
                functionCaller.RegisterHandler(new XmlHandler(this) {
                    Description = "视频桌宠的多人合演、动作与角色制作指南。",
                    Explanation = "用 Expression 表达情绪，用 Motion 做动作。互动期间点播会排队，互动结束后依次播放。多人合演先查询 ListPerformances，再邀请搭档。你可以自行制作新动作或新形象。"
                }, DocumentMode.Implicit, DestroyCancellationToken);
                functionCaller.HandlerTable.FunctionCompleted += OnFunctionCompleted;
            }
            loop = Task.Run(() => Run(view, token), token);
            if (functionCaller != null && HasPerformances)
                lock (StageGate) Actors.Add(this);
        }
        catch
        {
            await CloseAsync();
            throw;
        }
    }

    protected override Task OnUpdate()
    {
        if (presentation is { } view && thought.Update(Character.Name, ChatBot.IsChatOccupied) is { } text)
            lock (view.Captions) view.Captions.Thought(text);
        return Task.CompletedTask;
    }

    protected override Task OnDestroy() => CloseAsync();

    async Task CloseAsync()
    {
        ScreenState.ScreenStateChanged -= OnScreenStateChanged;
        if (functionCaller is not null)
            functionCaller.HandlerTable.FunctionCompleted -= OnFunctionCompleted;
        if (activeSpeech is not null)
        {
            activeSpeech.AudioPlaying -= OnAudioPlaying;
            activeSpeech.AudioStopped -= OnAudioStopped;
            activeSpeech = null;
        }
        CancellationTokenSource? cancellation = stop;
        stop = null;
        cancellation?.Cancel();
        if (loop is not null)
        {
            try { await loop; }
            catch (OperationCanceledException) { }
            loop = null;
        }
        cancellation?.Dispose();
        lock (gate) movement.End();
        VideoPresentation? view = presentation;
        presentation = null;
        if (view is not null) await view.DisposeAsync();
    }

    void OnScreenStateChanged(bool isOn) => presentation?.Audio.Mute(!isOn);

    void OnAudioPlaying(SpeechContext context) => mouthSequence.Enqueue(context.Pcm);
    void OnAudioStopped() => mouthSequence.Enqueue([]);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("读取视频桌宠开发指南，了解如何制作角色、编辑当前角色包和清单、重载插件。")]
    async Task ReadPetDevelopmentGuide(CancellationToken cancellationToken)
    {
        string guide = await File.ReadAllTextAsync(Path.Combine(ResourceDirectory, "角色包说明.md"), cancellationToken);
        interactor.Poke($"当前角色包目录为 {pack!.DirectoryPath}\n\n{guide}");
    }

    void OnFunctionCompleted(string name)
    {
        lock (gate)
        {
            if (poses.Current != null || invitation != null || Configuration.AnimateFunctions == false || layout.Physics.IsResting == false || movement.Current != null ||
                pack!.FunctionClips.TryGetValue(name, out string? key) == false) return;
            playback.PlayFunction(key);
        }
    }

    bool Available(Vector2? target = null)
    {
        lock (gate) return poses.Current == null && loop is { IsCompleted: false } && layout.Physics.IsResting &&
            movement.Current is null && playback.Clip is null && (target == null || Vector2.DistanceSquared(layout.Physics.Position, target.Value) < 1);
    }

    Task WalkTo(Vector2 target)
    {
        lock (gate) return movement.WalkTo(layout.Physics, target, layout.Dimensions.Width);
    }

    void CancelTargetedMotion()
    {
        if (playback.TargetMirror.HasValue == false) return;
        movement.End();
        playback.Interrupt();
    }

    async Task Run(VideoPresentation view, CancellationToken token)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(16));
        long prior = Stopwatch.GetTimestamp(), lastScreenCheck = prior;
        IdleModule idle = new(pack!, Configuration.WalkWhenIdle, layout.Dimensions.Width, layout.Physics.Position.X, prior);
        FramePlayback frames = new(pack!, layout, playback, movement, poses, idle, logger);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (mouthSequence.TryUpdate(out int level))
                    view.MouthLevel = level;
                long now = Stopwatch.GetTimestamp();
                float dt = (float)Math.Clamp(Stopwatch.GetElapsedTime(prior, now).TotalSeconds, .001, .05);
                prior = now;
                VideoFrame frame;
                lock (gate)
                {
                    if (Stopwatch.GetElapsedTime(lastScreenCheck, now).TotalMilliseconds >= 500)
                    {
                        lastScreenCheck = now;
                        if (layout.RefreshArea()) CancelTargetedMotion();
                    }
                    frame = frames.Update(view.Signals, now, dt, Configuration.NotifyAiOnInteraction,
                        isUsing || speaking, invitation != null, stageClip);
                }

                if (frames.Interaction.Line is string line) lock (view.Captions) view.Captions.Subtitle(line, true);
                int delay = await view.PresentAsync(frame);
                TimeSpan period = TimeSpan.FromMilliseconds(delay);
                if (timer.Period != period) timer.Period = period;
                foreach (string notice in frames.Interaction.Notices)
                {
                    try { OnInteracted?.Invoke(notice); }
                    catch (Exception e) { logger.LogWarning(e, "视频桌宠交互回调失败"); }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { logger.LogError(e, "视频桌宠运行失败"); }
        finally
        {
            lock (StageGate) Actors.Remove(this);
            lock (gate)
            {
                poses.Finish(true);
                movement.End();
                playback.Interrupt();
            }
        }
    }
}
