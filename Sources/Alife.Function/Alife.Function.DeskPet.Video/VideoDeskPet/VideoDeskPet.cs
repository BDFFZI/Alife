using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.Speech;
using Alife.Function.SystemEvent;
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

public sealed class VideoDeskPetConfig
{
    public string PackFolder { get; set; } = "";
    public int Height { get; set; } = 192;
    public bool WalkWhenIdle { get; set; } = true;
    public int SoundVolume { get; set; } = 50;
    public bool MuteWhenScreenOff { get; set; } = true;
    public bool EnableRecycleDrop { get; set; } = true;
    public bool AnimateFunctions { get; set; } = true;
    public bool NotifyAiOnInteraction { get; set; } = true;
}

[Module("视频桌宠",
    "用透明视频呈现桌宠的表情和动作，支持抚摸、拖拽、文件投喂和多角色合演。",
    defaultCategory: "Alife 官方/模型接入/桌宠模型", EditorUI = typeof(VideoDeskPetUI))]
public sealed partial class VideoDeskPet(
    IAlifeApplication application, PluginSystem pluginSystem, ChatMessageStatistics statistics, ILogger<VideoDeskPet> logger,
    Interactor<VideoDeskPet> interactor, ISpeechService? speechService = null, XmlFunctionCaller? functionCaller = null)
    : ChatBehaviour, IConfigurable<VideoDeskPetConfig>, IDeskPet
{
    const int CaptionHeight = 94;
    string ResourceDirectory => Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath("Alife.Function.DeskPet.Video"), "Resources", "VideoDeskPet");
    bool CanRecycle => OperatingSystem.IsWindows() && Configuration.EnableRecycleDrop && pack!.Animations.ContainsKey("eat");
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static string PackRoot { get; } = Path.Combine(AlifePath.StorageFolderPath, "VideoDeskPet", "Packs");
    public VideoDeskPetConfig Configuration { get; set; } = new();
    // 视频桌宠不再显示输入框；保留接口事件，避免共享桌宠服务为 Live2D 订阅时受影响。
    public event Action<string>? OnInput { add { } remove { } }
    public event Action<string>? OnInteracted;
    public string[] SupportedExpressions => pack?.Expressions?.Keys.ToArray() ?? [];
    public string[] SupportedMotions => pack?.Motions?.Keys.ToArray() ?? [];

    readonly ConcurrentQueue<InputSignal> signals = new();
    readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly object gate = new();
    readonly List<(long Time, Vector2 Position)> samples = [];
    IAlifeWindow? window;
    VideoDeskPetPack? pack;
    VideoDeskPetPhysics? physics;
    CancellationTokenSource? stop;
    Task? loop;
    Size dimensions;
    int sidePadding;
    ChatMessage? thinkingMessage;
    long thinkingStarted;
    int thinkingSeconds;
    Rectangle hitbox;
    float dpi = 1;
    Rectangle lastSentBounds;
    Vector2 browserPointer;
    bool wholeInput;
    volatile bool isUsing, speaking;
    ISpeechService? activeSpeech;
    readonly MouthSequence mouthSequence = new();
    bool usedNativePointer;
    readonly ClipPlayback playback = new();
    MoveRequest? moving;
    Vector2 stageOrigin;
    Size stageDimensions;

    readonly record struct InputSignal(string Type, Vector2 Position, long Time, string? Value = null, int PlaybackId = 0, byte[]? Icon = null);
    sealed record MoveRequest(Vector2 Start, Vector2 End, long Started, double Duration, TaskCompletionSource? Done = null);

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
        if (!Directory.Exists(PackRoot)) return [];
        return Directory.EnumerateDirectories(PackRoot)
            .Where(path => File.Exists(Path.Combine(path, "manifest.json")) || File.Exists(Path.Combine(path, VideoDeskPetPack.IdleFile)))
            .Select(Path.GetFileName)
            .OfType<string>().Where(VideoDeskPetPack.IsPathPart).OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }

    protected override async Task OnAwake()
    {
        try
        {
            var folder = Configuration.PackFolder;
            if (string.IsNullOrWhiteSpace(folder))
            {
                var folders = FindPacks();
                if (folders.Length != 1)
                    throw new InvalidOperationException("请先在「视频桌宠」中选择角色包。");
                folder = folders[0];
            }
            pack = await LoadLocalAsync(folder, Progress);
            dpi = Math.Clamp(application.GetDpiScale(), .1f, 16);
            RectangleF area = GetArea();
            VideoDeskPetPack.CanvasSize canvas = pack.Size;
            float h = Math.Min(Math.Clamp(Configuration.Height, 88, 640), area.Height);
            float scale = Math.Min(h / canvas.Height, area.Width / canvas.Width);
            dimensions = new Size(Math.Max(1, (int)Math.Round(canvas.Width * scale)), Math.Max(1, (int)Math.Round(canvas.Height * scale)));
            float sx = (float)dimensions.Width / canvas.Width, sy = (float)dimensions.Height / canvas.Height;
            Rectangle sourceHit = pack.Hitbox is null ? new(0, 0, canvas.Width, canvas.Height) : VideoDeskPetPack.RectangleFrom(pack.Hitbox);
            hitbox = Rectangle.FromLTRB((int)Math.Floor(sourceHit.Left * sx), (int)Math.Floor(sourceHit.Top * sy),
                                       (int)Math.Ceiling(sourceHit.Right * sx), (int)Math.Ceiling(sourceHit.Bottom * sy));
            sidePadding = Math.Max(0, 112 - dimensions.Width / 2);
            hitbox.Offset(sidePadding, CaptionHeight);
            Rectangle sourceBody = pack.CollisionBox is null ? sourceHit : VideoDeskPetPack.RectangleFrom(pack.CollisionBox);
            RectangleF body = RectangleF.FromLTRB(sourceBody.Left * sx, sourceBody.Top * sy, sourceBody.Right * sx, sourceBody.Bottom * sy);
            var start = new Vector2(area.Right - dimensions.Width - 18, area.Bottom - body.Bottom);
            stop = CancellationTokenSource.CreateLinkedTokenSource(DestroyCancellationToken);
            var token = stop.Token;
            string html = Path.GetFullPath(Path.Combine(ResourceDirectory, "index.html"));
            lastSentBounds = At(start, area, dimensions, sidePadding);
            var windowOptions = new AlifeWindowOptions {
                Title = (pack.Name ?? folder) + " · 视频桌宠", Url = new Uri(html).AbsoluteUri,
                TopMost = true, Transparent = true, Resizable = false, Bounds = lastSentBounds,
            };
            window = await application.CreateWindowAsync(windowOptions);
            window.MessageReceived += Receive;
            await window.Launch();
#if WINDOWS
            if (CanRecycle)
                await WindowsRecycleDrop.AttachAsync(window, (name, icon) =>
                    signals.Enqueue(new("eat", default, Stopwatch.GetTimestamp(), name, Icon: icon)));
#endif
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
            if (Configuration.MuteWhenScreenOff)
            {
                ScreenState.ScreenStateChanged += OnScreenStateChanged;
                OnScreenStateChanged(ScreenState.IsScreenOn);
            }
            VideoDeskPetPack.MouthStrip? mouth = pack.Mouth is { Amplitude: > 0 } ? pack.Mouth : null;
            await Send(new {
                type = "pack", width = canvas.Width, height = canvas.Height, captionHeight = CaptionHeight, sidePadding, spriteHeight = dimensions.Height,
                hitbox = new[] { (double)sourceHit.X / canvas.Width, (double)sourceHit.Y / canvas.Height,
                    (double)sourceHit.Width / canvas.Width, (double)sourceHit.Height / canvas.Height },
                spriteWidth = dimensions.Width, canRecycle = CanRecycle, volume = Math.Clamp(Configuration.SoundVolume, 0, 100) / 100d,
                mouth = mouth is null ? null : new { url = pack.MouthUri, mouth.X, mouth.Y, mouth.Amplitude },
                hasSpeech = speechService is not null,
                idle = pack.Animations["idle"].VideoUri,
            });
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
            physics = new VideoDeskPetPhysics(area, body, start, pack.Animations.ContainsKey);
            await UpdateInputRegions(together: false);
            if (mouth is not null && speechService is not null)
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
            loop = Task.Run(() => Run(token), token);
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
        ChatMessage? reply = null;
        if (ChatBot.IsChatOccupied)
        {
            List<ChatMessage> messages = statistics.GetMessages(Character.Name);
            lock (messages)
            {
                if (messages.Count > 0 && messages[^1] is
                    { IsUser: false, IsInputting: true, IsReasoning: true, HasReasoning: true } last && last.Content.Length == 0)
                    reply = last;
            }
        }
        if (reply != thinkingMessage)
        {
            thinkingMessage = reply;
            thinkingStarted = Stopwatch.GetTimestamp();
            thinkingSeconds = 0;
            return Send(new { type = "thought", text = "" });
        }
        if (reply is null) return Task.CompletedTask;
        int seconds = (int)Stopwatch.GetElapsedTime(thinkingStarted).TotalSeconds;
        if (seconds == thinkingSeconds) return Task.CompletedTask;

        thinkingSeconds = seconds;
        string preview = reply.Reasoning;
        int start = Math.Max(0, preview.Length - 24);
        if (start > 0 && char.IsLowSurrogate(preview[start])) start++;
        return Send(new { type = "thought", text = preview[start..], seconds });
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
        var cancellation = stop;
        stop = null;
        cancellation?.Cancel();
        if (loop is not null)
        {
            try { await loop; }
            catch (OperationCanceledException) { }
            loop = null;
        }
        cancellation?.Dispose();
        lock (gate) EndMove();
        var view = window;
        window = null;
        if (view is not null)
        {
            view.MessageReceived -= Receive;
            await view.DisposeAsync();
        }
    }

    void OnScreenStateChanged(bool isOn) =>
        _ = AlifeUtility.SafeInvokeAsync(() => Send(new { type = "muteEffects", muted = !isOn }));

    void OnAudioPlaying(SpeechContext context) => mouthSequence.Enqueue(context.Pcm);
    void OnAudioStopped() => mouthSequence.Enqueue([]);

    public Task ShowUsing(bool isUsing)
    {
        this.isUsing = isUsing;
        if (isUsing == false) speaking = false;
        return Send(new { type = "using", active = isUsing });
    }

    public Task ShowSubtitle(string? subtitle)
    {
        speaking = string.IsNullOrEmpty(subtitle) == false;
        return Send(new { type = "subtitle", text = subtitle });
    }

    public Task ShowExpression(string? expression) => PlayOption(pack?.Expressions, expression);
    public Task ShowMotion(string? motion) => PlayOption(pack?.Motions, motion);

    Task PlayOption(Dictionary<string, string>? options, string? name)
    {
        lock (gate)
        {
            if (options is null || loop is not { IsCompleted: false }) return Task.CompletedTask;
            if (name is null)
            {
                playback.CancelMotions(options);
                return Task.CompletedTask;
            }
            return options.ContainsKey(name) ? playback.PlayMotion(name) : Task.CompletedTask;
        }
    }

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
            if (invitation != null || Configuration.AnimateFunctions == false || physics?.IsResting != true || moving is not null ||
                pack!.FunctionClips.TryGetValue(name, out string? key) == false) return;
            playback.PlayFunction(key);
        }
    }

    Vector2 ScreenCenter(Vector2 position) =>
        (position + new Vector2(dimensions.Width / 2f, dimensions.Height / 2f)) * dpi;

    public Task<Vector2> GetPosition()
    {
        lock (gate) return Task.FromResult(ScreenCenter(physics?.Position ?? Vector2.Zero));
    }

    public Task Move(Vector2 offset, float seconds)
    {
        lock (gate)
        {
            if (window is null || loop is not { IsCompleted: false } || physics?.IsResting != true ||
                !float.IsFinite(offset.X) || !float.IsFinite(offset.Y) ||
                !float.IsFinite(seconds)) return Task.CompletedTask;
            if (invitation != null || offset == Vector2.Zero || playback.Clip == "eat") return Task.CompletedTask;
            EndMove();
            playback.Interrupt();
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            moving = new(physics.Position, physics.Position + offset / dpi, Stopwatch.GetTimestamp(),
                Math.Clamp(seconds, .016f, 30f), done);
            return done.Task;
        }
    }

    MoveRequest? StartStroll(Vector2 start, float homeX, RectangleF area, long now)
    {
        // 以最近一次放下或指令移动的位置为中心，最多走出两秒的路程。
        float speed = dimensions.Width * .61f;
        float left = start.X - Math.Max(area.Left, homeX - 2 * speed);
        float right = Math.Min(area.Right - dimensions.Width, homeX + 2 * speed) - start.X;
        bool goLeft = Math.Min(left, right) < speed ? left > right : Random.Shared.Next(2) == 0;
        float distance = Math.Min(goLeft ? left : right, speed * Random.Shared.Next(1, 3));
        if (distance < speed * .5f) return null;
        Vector2 end = new(start.X + (goLeft ? -distance : distance), start.Y);
        return new(start, end, now, distance / speed);
    }

    void EndMove()
    {
        moving?.Done?.TrySetResult();
        moving = null;
    }

    Task Send(object message)
    {
        var view = window;
        return view is null ? Task.CompletedTask : view.PostMessageAsync(JsonSerializer.Serialize(message, Json));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WorkArea
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint parameter, out WorkArea area, uint flags);

    RectangleF GetArea()
    {
        if (CanRecycle)
        {
            // The taskbar can take OLE drops even if the pet paints above it.
            const uint getWorkArea = 0x0030;
            if (SystemParametersInfoW(getWorkArea, 0, out WorkArea area, 0) == false)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return RectangleF.FromLTRB(MathF.Ceiling(area.Left / dpi), MathF.Ceiling(area.Top / dpi),
                MathF.Floor(area.Right / dpi), MathF.Floor(area.Bottom / dpi));
        }
        Size screen = application.GetScreenSize();
        return new RectangleF(0, 0, Math.Max(1, MathF.Floor(screen.Width / dpi)), Math.Max(1, MathF.Floor(screen.Height / dpi)));
    }
    Rectangle At(Vector2 position, RectangleF area, Size size, int padding)
    {
        int top = (int)Math.Round(position.Y) - CaptionHeight;
        // Windows 透明窗口边移动边缩放会留下黑边，预留上下两侧的气泡空间。
        bool reserveBelow = OperatingSystem.IsWindows() || top < area.Top;
        return new Rectangle((int)Math.Round(position.X) - padding, top, size.Width + 2 * padding,
            size.Height + CaptionHeight * (reserveBelow ? 2 : 1));
    }
    static bool TryPosition(JsonElement root, out Vector2 point)
    {
        point = new(float.NaN, float.NaN);
        if (!root.TryGetProperty("x", out var x) || x.ValueKind != JsonValueKind.Number ||
            !root.TryGetProperty("y", out var y) || y.ValueKind != JsonValueKind.Number ||
            !x.TryGetSingle(out float xx) || !y.TryGetSingle(out float yy) ||
            !float.IsFinite(xx) || !float.IsFinite(yy)) return false;
        point = new(xx, yy);
        return true;
    }
    Vector2 NativePointer()
    {
        Point raw = application.GetCursorPosition();
        return new Vector2(raw.X / dpi, raw.Y / dpi);
    }

    void Receive(string message)
    {
        // Only the trusted built-in page talks to this bridge; packs contain no scripts/HTML.
        if (message.Length > 12_000 || message == "recycle") return;
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String) return;
            var name = type.GetString();
            if (name is null) return;
            switch (name)
            {
                case "ready":
                    ready.TrySetResult();
                    break;
                case "compatible":
                    if (invitation is { } request && request.Id == root.GetProperty("id").GetInt32() &&
                        request.Parts?.TryGetValue(this, out Part? part) == true &&
                        root.TryGetProperty("duration", out JsonElement duration) && duration.TryGetDouble(out double seconds) &&
                        root.TryGetProperty("width", out JsonElement width) && width.TryGetInt32(out int videoWidth) &&
                        root.TryGetProperty("height", out JsonElement height) && height.TryGetInt32(out int videoHeight))
                    {
                        part.Width = videoWidth;
                        part.Height = videoHeight;
                        part.Check.TrySetResult(new(seconds, videoWidth, videoHeight));
                    }
                    break;
                case "loaded":
                    loaded.TrySetResult();
                    break;
                case "load-error":
                    loaded.TrySetException(new InvalidDataException("角色包载入失败，请检查 WebM 尺寸、时长、待机透明通道及口型图片。"));
                    break;
                case "ended":
                case "error":
                    if (name == "ended" && invitation is { } show && root.TryGetProperty("performanceId", out JsonElement performanceId) &&
                        performanceId.GetInt32() == show.Id && show.Parts?.TryGetValue(this, out Part? endedPart) == true)
                        endedPart.Ended = true;
                    if (root.TryGetProperty("key", out JsonElement key) && key.ValueKind == JsonValueKind.String &&
                        root.TryGetProperty("id", out JsonElement clipId) && clipId.ValueKind == JsonValueKind.Number &&
                        clipId.TryGetInt32(out int playbackId))
                        signals.Enqueue(new(name, default, 0, key.GetString(), playbackId));
                    break;
                case "grab":
                case "release":
                case "cancel":
                case "pointer":
                    if (name == "pointer" && OperatingSystem.IsWindows()) return;
                    TryPosition(root, out Vector2 point);
                    if (OperatingSystem.IsWindows() && name != "cancel") point = NativePointer();
                    if (float.IsFinite(point.X) || name == "cancel")
                        signals.Enqueue(new(name, point, Stopwatch.GetTimestamp()));
                    break;
                case "poke":
                case "stroke":
                    if (TryPosition(root, out Vector2 contact))
                        signals.Enqueue(new(name, contact, Stopwatch.GetTimestamp()));
                    break;
            }
        }
        catch (JsonException) { }
    }

    async Task UpdateInputRegions(bool together)
    {
        var view = window;
        if (view is null) return;
#if ANDROID
        await view.SetInputRegionsAsync(null);
#else
        if (together)
        {
            await view.SetInputRegionsAsync([]);
            return;
        }
        // Mouse capture must outlive passage through the artwork's transparent pixels.
        await view.SetInputRegionsAsync(wholeInput ? null : [hitbox]);
#endif
    }

    async Task Run(CancellationToken token)
    {
        if (physics is not { } pet) return;
        RectangleF area = GetArea();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16));
        long prior = Stopwatch.GetTimestamp(), lastScreenCheck = prior;
        (int Left, int Right, bool Below) caption = default;
        int shownRequest = -1;
        long idleSince = prior;
        int idleDelay = Random.Shared.Next(8, 17);
        int lastIdle = -1;
        int motionsBeforeWalk = Random.Shared.Next(2);
        float homeX = pet.Position.X;
        MoveRequest? stroll = null;
        string? idleMotion = null;
        VideoDeskPetPack data = pack!;
        bool together = false;
        bool canWalk = Configuration.WalkWhenIdle && data.Animations.ContainsKey("move");
        bool hasSway = data.Animations.ContainsKey("sway");
        int swayDirection = 0, playbackId = 0;
        int shortReleases = 0;
        string visible = "idle";
        bool mirrored = false;
        List<string> notices = [];
        InteractionCombo combo = new();
        Queue<byte[]?> recycledIcons = new();
#if WINDOWS
        bool acceptFiles = CanRecycle, draggingOver = false;
#endif
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (mouthSequence.TryUpdate(out int level))
                    await Send(new { type = "mouth", level });
                long now = Stopwatch.GetTimestamp();
                float dt = (float)Math.Clamp(Stopwatch.GetElapsedTime(prior, now).TotalSeconds, .001, .05);
                prior = now;
                if (Stopwatch.GetElapsedTime(lastScreenCheck, now).TotalMilliseconds >= 500)
                {
                    lastScreenCheck = now;
                    area = GetArea();
                    lock (gate) pet.SetArea(area);
                }

                bool regionsChanged = false, released = false, motionEnded = false;
                bool replay = false;
                bool onStage = false;
                string? line = null;
                byte[]? fileIcon = null;
                void React(string action, string key, Vector2? position = null, string? fileName = null)
                {
                    if (data.Lines.TryGetValue(key, out string[]? choices))
                        line = choices[Random.Shared.Next(choices.Length)];
                    if (Configuration.NotifyAiOnInteraction &&
                        combo.Record(action, now, position ?? ScreenCenter(pet.Position), fileName) is string notification)
                        notices.Add(notification);
                }
                void Drag(Vector2 cursor)
                {
                    Vector2 previous = pet.Position;
                    bool wasTap = pet.IsTapCandidate;
                    bool newDrag = pet.Drag(cursor, dt);
                    if (wasTap && pet.IsTapCandidate == false)
                    {
                        playback.Interrupt();
                        React("提起", "lift", ScreenCenter(previous));
                    }
                    if (pet.ShakeDizzyTriggered) React("晃晕", "shakeDizzy");
                    else if (newDrag) React("拖拽", "drag");
                }
                notices.Clear();
                combo.ClearIfExpired(now);
                string state;
                bool faceLeft;
                int request;
                string? requested;
                Rectangle bounds;
                Size frameSize = dimensions;
                int framePadding = sidePadding;
                Part? stagePart = null;
                Invitation? activeShow = null;
                lock (gate)
                {
                    while (signals.TryDequeue(out InputSignal e))
                    {
                        switch (e.Type)
                        {
                            case "ended":
                            case "error":
                                if (e.PlaybackId != playbackId) break;
                                if (e.Type == "error") logger.LogError("桌宠视频播放失败 {Clip}", e.Value);
                                if (visible == "sway")
                                {
                                    swayDirection = 0;
                                    // 同一帧仍向原方向侧摆时，片名和朝向都不会改变。
                                    replay = e.Type == "ended";
                                }
                                pet.FinishThrowReaction();
                                if (idleMotion == e.Value)
                                {
                                    idleMotion = null;
                                    idleSince = now;
                                }
                                motionEnded |= playback.Finish(shownRequest, e.Value, e.Type == "error");
                                break;
                            case "eat":
                                recycledIcons.Enqueue(e.Icon);
                                React("吃文件", "eat", fileName: e.Value);
                                break;
                            case "grab":
                                if (pet.Grab(e.Position))
                                {
                                    EndMove();
                                    swayDirection = 0;
                                    wholeInput = true;
                                    regionsChanged = true;
                                    browserPointer = e.Position;
                                    usedNativePointer = OperatingSystem.IsWindows();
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
                                if (!cancelled)
                                {
                                    Drag(e.Position);
                                    AddSample(e.Time, e.Position);
                                }
                                bool tap = pet.IsTapCandidate && !cancelled;
                                pet.Release(GetThrowVelocity(), cancelled);
                                released = true;
                                wholeInput = false;
                                regionsChanged = true;
                                shortReleases = tap ? shortReleases + 1 : 0;
                                if (tap == false && cancelled == false && pet.IsResting) React("放下", "drop");
                                break;
                            case "stroke":
                            case "poke":
                                // The browser also emits dblclick after a hold or a drag.
                                if (e.Type == "poke")
                                {
                                    if (shortReleases < 2) break;
                                    shortReleases = 0;
                                }
                                if (pet.IsResting == false || moving is not null || playback.Clip == "eat") break;
                                if (data.Animations.ContainsKey(e.Type)) playback.Interrupt(e.Type);
                                React(e.Type == "poke" ? "戳击" : "抚摸", e.Type, e.Position * dpi);
                                break;
                        }
                    }
                    if (pet.IsGrabbed)
                    {
                        Vector2 cursor = usedNativePointer ? NativePointer() : browserPointer;
                        Drag(cursor);
                        if (usedNativePointer) AddSample(now, cursor);
                    }
                    else if (released == false)
                    {
                        pet.Step(dt);
                        if (pet.ThrowReaction == "dizzy") React("撞晕", "dizzy");
                        else if (pet.ThrowReaction == "fall") React("摔倒", "fall");
                    }

                    if (pet.IsResting && playback.Clip != "eat" && recycledIcons.TryDequeue(out fileIcon))
                    {
                        EndMove();
                        playback.Interrupt("eat");
                    }
                    if (invitation != null || pet.IsResting == false || moving is not null || playback.Clip is not null || isUsing || speaking)
                    {
                        idleSince = now;
                        idleMotion = null;
                        stroll = null;
                    }
                    else if (idleMotion is null && stroll is null && Stopwatch.GetElapsedTime(idleSince, now).TotalSeconds >= idleDelay)
                    {
                        idleSince = now;
                        idleDelay = Random.Shared.Next(8, 17);
                        if (canWalk && (motionsBeforeWalk == 0 || data.IdleMotions is not { Length: > 0 }) &&
                            StartStroll(pet.Position, homeX, area, now) is { } walk)
                        {
                            stroll = walk;
                            motionsBeforeWalk = Random.Shared.Next(1, 3);
                        }
                        else if (data.IdleMotions is { Length: > 0 } choices)
                        {
                            lastIdle = lastIdle < 0 || choices.Length == 1
                                ? Random.Shared.Next(choices.Length)
                                : (lastIdle + Random.Shared.Next(1, choices.Length)) % choices.Length;
                            idleMotion = choices[lastIdle];
                            if (motionsBeforeWalk > 0) motionsBeforeWalk--;
                        }
                    }

                    if ((moving ?? stroll) is { } move)
                    {
                        double p = Math.Clamp(Stopwatch.GetElapsedTime(move.Started, now).TotalSeconds / move.Duration, 0, 1);
                        pet.SetPosition(Vector2.Lerp(move.Start, move.End, (float)p));
                        if (moving is not null) homeX = pet.Position.X;
                        if (p >= 1)
                        {
                            EndMove();
                            stroll = null;
                            idleSince = now;
                        }
                    }
                    if (pet.IsResting == false || released) homeX = pet.Position.X;
                    state = moving is null && stroll is null ? pet.State : "move";
                    if (state != "grabbed") swayDirection = 0;
                    else if (hasSway && swayDirection == 0) swayDirection = pet.SwayDirection;
                    faceLeft = (moving ?? stroll) is { } walking ? walking.End.X < walking.Start.X :
                        swayDirection == 0 ? pet.FacingLeft : swayDirection < 0;
                    requested = playback.Clip ?? idleMotion;
                    request = playback.Revision;
                    activeShow = invitation;
                    onStage = activeShow != null && activeShow.Parts?.TryGetValue(this, out stagePart) == true &&
                        requested == stagePart.Key;
                    frameSize = onStage ? stageDimensions : dimensions;
                    Vector2 framePosition = onStage ? stageOrigin : pet.Position;
                    framePadding = onStage ? Math.Max(0, 112 - frameSize.Width / 2) : sidePadding;
                    bounds = At(framePosition, area, frameSize, framePadding);
                }

                var view = window;
                if (view is null) return;
                string next = state switch {
                    "armed" => visible,
                    // 让等待完成的调用方接续下一段，避免两段动作之间闪一下待机。
                    "idle" when motionEnded && requested is null && together == false => visible,
                    "idle" => requested ?? "idle",
                    "grabbed" when swayDirection != 0 => "sway",
                    "shake" when data.Animations.ContainsKey("shake") == false => "grabbed",
                    _ => state,
                };
                Invitation? show = activeShow;
                bool performing = onStage && show != null && stagePart != null && next == stagePart.Key;
                if (together != performing)
                {
                    together = performing;
                    regionsChanged = true;
                }
                if (performing) faceLeft = stagePart!.Slot.Mirror;
                Rectangle visibleArea = Rectangle.Intersect(bounds, Rectangle.Truncate(area));
                (int Left, int Right, bool Below) placement = (visibleArea.Left - bounds.Left,
                    bounds.Right - visibleArea.Right, bounds.Top < area.Top);
                if (placement != caption)
                {
                    caption = placement;
                    await Send(new { type = "placement", caption.Left, caption.Right, caption.Below });
                }
#if WINDOWS
                // 按住鼠标跨过边界时只刷新穿透区域。拖动另一只桌宠也会命中此处，置顶会抢走它的焦点。
                if (acceptFiles && together == false)
                {
                    bool inside = wholeInput == false && WindowsRecycleDrop.IsDraggingOver(bounds, hitbox, dpi);
                    if (inside != draggingOver)
                    {
                        draggingOver = inside;
                        regionsChanged = true;
                    }
                }
#endif
                // 静止时由视频帧驱动绘制。移动和合演保持原节拍，Windows 抓取时加密采样。
                TimeSpan period = TimeSpan.FromMilliseconds(wholeInput && OperatingSystem.IsWindows() ? 8 :
                    state == "idle" && activeShow == null ? 40 : 16);
                if (timer.Period != period) timer.Period = period;
                if (regionsChanged) await UpdateInputRegions(together);
                if (bounds != lastSentBounds)
                {
                    await view.SetBoundsAsync(bounds);
                    lastSentBounds = bounds;
                }
                replay |= state == "idle" && requested is not null && shownRequest != request;
                if (state != "armed") shownRequest = request;
                if (next != visible || mirrored != faceLeft || replay)
                {
                    mirrored = faceLeft;
                    visible = next;
                    VideoDeskPetPack.Clip clip = visible switch {
                        "grabbed" or "airborne" or "move" => data.Animations.GetValueOrDefault(visible, data.Animations["idle"]),
                        _ => data.Animations[visible]
                    };
                    Part? part = performing ? stagePart : null;
                    await Send(new {
                        type = "play", key = visible, id = ++playbackId, video = clip.VideoUri, mirrored,
                        performanceId = together ? show!.Id : (int?)null, startAt = together ? show!.StartAt : 0,
                        sound = part is null || part.Number == 1,
                        canvasWidth = part?.Width ?? data.Size.Width, canvasHeight = part?.Height ?? data.Size.Height,
                        spriteWidth = frameSize.Width, spriteHeight = frameSize.Height, padding = framePadding,
                        fileIcon, iconTrack = fileIcon is null ? null : data.FileIcon
                    });
                }
                if (line is not null) await Send(new { type = "reaction", text = line });
                foreach (var notice in notices)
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
                EndMove();
                playback.Interrupt();
            }
        }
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
        var (firstTime, first) = samples[0];
        var (lastTime, last) = samples[^1];
        double seconds = Stopwatch.GetElapsedTime(firstTime, lastTime).TotalSeconds;
        return seconds < .012 ? Vector2.Zero : (last - first) / (float)seconds;
    }
}
