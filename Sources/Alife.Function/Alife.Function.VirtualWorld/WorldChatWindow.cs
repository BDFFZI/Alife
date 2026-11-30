using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;
using Alife.Function.Auditory;
using Microsoft.Extensions.Logging;

namespace Alife.Function.VirtualWorld;

public sealed class WorldChatWindow(
    ChatActivitySystem chatActivitySystem,
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    Func<IAuditoryModel?> resolveVoiceModel,
    ILogger logger) : IAsyncDisposable
{
    public async Task ShowAsync()
    {
        await windowGate.WaitAsync();
        try
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(WorldChatWindow));

            if (logSubscribed == false)
            {
                GroupChatLog.Changed += OnLogChanged;
                chatActivitySystem.Activated += OnChatActivityChanged;
                chatActivitySystem.Deactivated += OnChatActivityChanged;
                logSubscribed = true;
            }

            if (window != null)
            {
                await window.ShowAsync();
                return;
            }

            await CreateWindowAsync();
        }
        finally
        {
            windowGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
            return;
        disposed = true;

        await windowGate.WaitAsync();
        try
        {
            if (logSubscribed)
            {
                GroupChatLog.Changed -= OnLogChanged;
                chatActivitySystem.Activated -= OnChatActivityChanged;
                chatActivitySystem.Deactivated -= OnChatActivityChanged;
                logSubscribed = false;
            }

            await voice.DisposeAsync();
            await DisposeWindowAsync();
        }
        finally
        {
            windowGate.Release();
        }
    }

    async Task CreateWindowAsync()
    {
        float dpi = Math.Max(0.1f, alifeApplication.GetDpiScale());
        Size screen = alifeApplication.GetScreenSize();
        int screenWidth = Math.Max(1, (int)(screen.Width / dpi));
        int screenHeight = Math.Max(1, (int)(screen.Height / dpi));
        defaultBounds = new Rectangle(
            Math.Max(0, screenWidth - DefaultWidth - 24),
            Math.Max(0, screenHeight - DefaultHeight - 72),
            DefaultWidth,
            DefaultHeight);

        bounds = storageSystem.GetObject(BoundsKey, defaultBounds);
        if (bounds.Width > DefaultWidth)
        {
            int right = bounds.Right;
            bounds.Width = DefaultWidth;
            bounds.X = right - bounds.Width;
        }
        if (bounds.Height > DefaultHeight)
        {
            int bottom = bounds.Bottom;
            bounds.Height = DefaultHeight;
            bounds.Y = bottom - bounds.Height;
        }
        if (bounds.Width < MinWidth)
        {
            bounds.Width = DefaultWidth;
            bounds.X = defaultBounds.X;
        }
        if (bounds.Height < MinHeight)
        {
            int bottom = bounds.Bottom;
            bounds.Height = DefaultHeight;
            bounds.Y = Math.Max(0, bottom - bounds.Height);
        }
        bounds.X = Math.Clamp(bounds.X, 0, Math.Max(0, screenWidth - bounds.Width));
        bounds.Y = Math.Clamp(bounds.Y, 0, Math.Max(0, screenHeight - bounds.Height));
        expandedHeight = bounds.Height;
        int collapsedBottom = bounds.Bottom;
        bounds.Height = MinCollapsedHeight;
        bounds.Y = Math.Max(0, collapsedBottom - MinCollapsedHeight);

        string pluginDirectory = pluginSystem.PluginContext.GetPluginDirectoryPath(PluginId);
        string indexPath = Path.Combine(pluginDirectory, "Resources", "WorldChat", "index.html");
        if (File.Exists(indexPath) == false)
            throw new FileNotFoundException("世界群聊窗口页面不存在。", indexPath);

        IAlifeWindow created = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "世界群聊",
            Url = new Uri(indexPath).AbsoluteUri,
            Bounds = bounds,
            TopMost = true,
            Resizable = false,
            Transparent = true,
        });

        created.MessageReceived += OnMessageReceived;
        created.BoundsChanged += OnBoundsChanged;
        window = created;
        readySource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lastStateJson = "";

        try
        {
            await created.Launch();

            Task ready = await Task.WhenAny(readySource.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            if (ready != readySource.Task)
                logger.LogWarning("世界群聊窗口未在超时前完成初始化，继续显示。");

            await PushStateAsync();

            stateLoopCancellation = new CancellationTokenSource();
            _ = StateLoopAsync(stateLoopCancellation.Token);
        }
        catch
        {
            await DisposeWindowAsync();
            throw;
        }
    }

    void OnMessageReceived(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.TryGetProperty("type", out JsonElement typeProperty) == false)
                return;

            switch (typeProperty.GetString())
            {
                case "ready":
                    lastStateJson = "";
                    readySource?.TrySetResult(true);
                    _ = PushStateSafeAsync();
                    break;
                case "send" when TryGetString(root, "text", out string? text):
                    _ = RunGuardedAsync(() => SendAsync(text), "send");
                    break;
                case "clear":
                    GroupChatLog.Clear();
                    break;
                case "toggle_history" when root.TryGetProperty("expanded", out JsonElement expandedProperty):
                    int collapsedHeight = root.TryGetProperty("height", out JsonElement heightProperty)
                        ? heightProperty.GetInt32()
                        : MinCollapsedHeight;
                    int historyX = root.TryGetProperty("x", out JsonElement historyXProperty) ? historyXProperty.GetInt32() : bounds.X;
                    int historyY = root.TryGetProperty("y", out JsonElement historyYProperty) ? historyYProperty.GetInt32() : bounds.Y;
                    int historyHeight = root.TryGetProperty("currentHeight", out JsonElement currentHeightProperty)
                        ? currentHeightProperty.GetInt32()
                        : bounds.Height;
                    _ = RunGuardedAsync(() => SetHistoryExpandedAsync(expandedProperty.GetBoolean(), collapsedHeight, historyX, historyY, historyHeight), "window");
                    break;
                case "voice_start":
                    _ = RunGuardedAsync(StartVoiceAsync, "voice");
                    break;
                case "voice_stop":
                    _ = RunGuardedAsync(StopVoiceAsync, "voice");
                    break;
                case "drag_start":
                    dragStartBounds = bounds;
                    dragging = true;
                    break;
                case "drag_move" when dragging:
                    int dx = root.TryGetProperty("dx", out JsonElement dxProperty) ? dxProperty.GetInt32() : 0;
                    int dy = root.TryGetProperty("dy", out JsonElement dyProperty) ? dyProperty.GetInt32() : 0;
                    Rectangle moved = dragStartBounds;
                    moved.X += dx;
                    moved.Y += dy;
                    bounds = moved;
                    _ = SetBoundsSafeAsync(moved);
                    break;
                case "drag_end" when dragging:
                    dragging = false;
                    SaveBounds();
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "解析世界群聊窗口消息失败。");
        }
    }

    async Task SendAsync(string text)
    {
        VirtualWorldService.SendFromUser(text, chatActivitySystem);
        await PostAsync(new { type = "sent" });
    }

    async Task StartVoiceAsync()
    {
        await voice.StartAsync();
        await PostAsync(new { type = "voice-state", state = "recording" });
    }

    async Task StopVoiceAsync()
    {
        await PostAsync(new { type = "voice-state", state = "processing" });
        string text = await voice.StopAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            await PostAsync(new { type = "voice-state", state = "idle", message = "没有识别到语音" });
            return;
        }

        VirtualWorldService.SendFromUser(text, chatActivitySystem);
        await PostAsync(new { type = "voice-state", state = "idle" });
    }

    void OnLogChanged()
    {
        _ = PushStateSafeAsync();
    }

    void OnChatActivityChanged(ChatActivity chatActivity)
    {
        _ = PushStateSafeAsync();
    }

    async Task PushStateSafeAsync()
    {
        try
        {
            await PushStateAsync();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "同步世界群聊窗口状态失败。");
        }
    }

    async Task PushStateAsync()
    {
        bool hasCharacters = VirtualWorldService.GetReceivers(chatActivitySystem).Length > 0;
        if (hasCharacters == false && hadCharacters)
        {
            await voice.CancelAsync();
            await PostAsync(new { type = "voice-state", state = "idle" });
        }
        hadCharacters = hasCharacters;

        object[] messages = GroupChatLog.GetAll()
            .Select(message => (object)new {
                sender = message.Sender,
                content = message.Content,
                time = message.Time.ToString("HH:mm"),
                fromUser = message.FromUser
            })
            .ToArray();

        string json = JsonSerializer.Serialize(new {
            type = "state",
            messages,
            voiceAvailable = voice.IsAvailable,
            hasCharacters
        });
        if (json == lastStateJson)
            return;

        await PostJsonAsync(json);
        lastStateJson = json;
    }

    async Task StateLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (cancellationToken.IsCancellationRequested == false)
            {
                await Task.Delay(1000, cancellationToken);
                await PushStateSafeAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    async Task PostAsync(object message)
    {
        await PostJsonAsync(JsonSerializer.Serialize(message));
    }

    async Task PostJsonAsync(string json)
    {
        IAlifeWindow? current = window;
        if (current == null)
            return;
        await current.PostMessageAsync(json);
    }

    async Task RunGuardedAsync(Func<Task> action, string channel)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "执行世界群聊窗口操作失败。");
            try
            {
                if (channel == "voice")
                    await PostAsync(new { type = "voice-state", state = "error", message = ex.Message });
                else
                    await PostAsync(new { type = "send-error", message = ex.Message });
            }
            catch (Exception postException)
            {
                logger.LogDebug(postException, "发送世界群聊窗口错误状态失败。");
            }
        }
    }

    void OnBoundsChanged(Rectangle actualBounds)
    {
        bounds = actualBounds;
    }

    async Task SetHistoryExpandedAsync(bool expanded, int collapsedHeight, int windowX, int windowY, int currentHeight)
    {
        int height = expanded ? expandedHeight : Math.Clamp(collapsedHeight, MinCollapsedHeight, expandedHeight);
        Rectangle next = new(
            windowX,
            Math.Max(0, windowY + currentHeight - height),
            bounds.Width,
            height);
        bounds = next;
        await SetBoundsSafeAsync(next);
        SaveBounds();
    }

    async Task SetBoundsSafeAsync(Rectangle value)
    {
        IAlifeWindow? current = window;
        if (current == null)
            return;

        try
        {
            await current.SetBoundsAsync(value);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "设置世界群聊窗口位置失败。");
        }
    }

    void SaveBounds()
    {
        try
        {
            storageSystem.SetObject(BoundsKey, bounds);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "保存世界群聊窗口位置失败。");
        }
    }

    async Task DisposeWindowAsync()
    {
        CancelStateLoop();

        IAlifeWindow? current = window;
        if (current == null)
            return;

        window = null;
        current.MessageReceived -= OnMessageReceived;
        current.BoundsChanged -= OnBoundsChanged;
        try
        {
            await current.DisposeAsync();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "关闭世界群聊窗口失败。");
        }
    }

    static bool TryGetString(JsonElement root, string propertyName, [NotNullWhen(true)] out string? value)
    {
        value = null;
        if (root.TryGetProperty(propertyName, out JsonElement property) == false)
            return false;
        value = property.GetString();
        return string.IsNullOrEmpty(value) == false;
    }

    void CancelStateLoop()
    {
        if (stateLoopCancellation == null)
            return;

        stateLoopCancellation.Cancel();
        stateLoopCancellation.Dispose();
        stateLoopCancellation = null;
    }

    const string PluginId = "Alife.Function.VirtualWorld";
    const string BoundsKey = "VirtualWorld/WorldChatWindowBounds";
    const int DefaultWidth = 360;
    const int DefaultHeight = 440;
    const int MinWidth = 300;
    const int MinHeight = 300;
    const int MinCollapsedHeight = 43;
    readonly SemaphoreSlim windowGate = new(1, 1);
    readonly WorldChatVoiceInput voice = new(resolveVoiceModel);
    IAlifeWindow? window;
    TaskCompletionSource<bool>? readySource;
    CancellationTokenSource? stateLoopCancellation;
    Rectangle bounds;
    Rectangle defaultBounds;
    Rectangle dragStartBounds;
    int expandedHeight;
    string lastStateJson = "";
    bool hadCharacters = true;
    bool dragging;
    bool logSubscribed;
    bool disposed;
}
