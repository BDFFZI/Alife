using System;
using System.Collections.Generic;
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

namespace Alife.Function.ChatWindowEnhancement;

public sealed class CharacterChatWindow(
    string characterName,
    Func<IAuditoryModel?> resolveVoiceModel,
    ChatMessageStatistics statistics,
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    ILogger logger) : IAsyncDisposable
{
    public async Task ShowAsync()
    {
        await windowGate.WaitAsync();
        try
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(CharacterChatWindow));

            if (messageSubscribed == false)
            {
                statistics.MessageChanged += OnMessageChanged;
                messageSubscribed = true;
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
            if (messageSubscribed)
            {
                statistics.MessageChanged -= OnMessageChanged;
                messageSubscribed = false;
            }

            voice.Recognized -= OnVoiceRecognized;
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
        Rectangle defaultBounds = new(
            Math.Max(0, screenWidth - DefaultWidth - 24),
            Math.Max(0, screenHeight - DefaultHeight - 72),
            DefaultWidth,
            DefaultHeight);

        Rectangle savedBounds = storageSystem.GetObject(BoundsKey, defaultBounds);
        int bottom = savedBounds.Bottom;
        bounds = new Rectangle(
            savedBounds.X,
            Math.Max(0, bottom - MinCollapsedHeight),
            DefaultWidth,
            MinCollapsedHeight);
        bounds.X = Math.Clamp(bounds.X, 0, Math.Max(0, screenWidth - bounds.Width));
        bounds.Y = Math.Clamp(bounds.Y, 0, Math.Max(0, screenHeight - bounds.Height));
        expandedHeight = DefaultHeight;

        string pluginId = pluginSystem.PluginContext.GetTypeAttachedPlugin(typeof(CharacterChatWindow))
            ?? throw new InvalidOperationException("无法确定角色对话窗口所属插件");
        string indexPath = Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath(pluginId), "Resources", "CharacterChat", "index.html");
        if (File.Exists(indexPath) == false)
            throw new FileNotFoundException("角色对话窗口页面不存在。", indexPath);

        IAlifeWindow created = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = $"{characterName} · 对话",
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
        isReady = false;
        stateDirty = false;

        try
        {
            await created.Launch();

            Task ready = await Task.WhenAny(readySource.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            if (ready != readySource.Task)
                logger.LogWarning("角色对话窗口未在超时前完成初始化，继续显示。");

            stateLoopCancellation = new CancellationTokenSource();
            _ = StateLoopAsync(stateLoopCancellation.Token);
            await PushStateAsync();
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

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.TryGetProperty("type", out JsonElement typeProperty) == false)
            return;

        switch (typeProperty.GetString())
        {
            case "ready":
                isReady = true;
                stateDirty = true;
                readySource?.TrySetResult(true);
                break;
            case "send" when TryGetString(root, "text", out string? text):
                _ = RunGuardedAsync(() => SendAsync(text));
                break;
            case "voice_start":
                _ = RunGuardedAsync(StartVoiceAsync, isVoice: true);
                break;
            case "voice_stop":
                _ = RunGuardedAsync(StopVoiceAsync, isVoice: true);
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
                _ = RunGuardedAsync(() => SetHistoryExpandedAsync(expandedProperty.GetBoolean(), collapsedHeight, historyX, historyY, historyHeight));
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

    async Task SendAsync(string text)
    {
        string message = text.Trim();
        if (message.Length == 0)
            return;

        ChatWindowSettings settings = storageSystem.GetObject(ChatWindowSettings.StorageKey, new ChatWindowSettings())
            ?? new ChatWindowSettings();
        if (statistics.SendMessage(characterName, settings.UserTag + message) == false)
        {
            await PostAsync(new { type = "send-error", message = "角色当前未在运行" });
            return;
        }

        await PostAsync(new { type = "sent" });
    }

    async Task StartVoiceAsync()
    {
        voiceRecognized = false;
        voice.Recognized -= OnVoiceRecognized;
        voice.Recognized += OnVoiceRecognized;
        try
        {
            await voice.StartAsync();
        }
        catch
        {
            voice.Recognized -= OnVoiceRecognized;
            throw;
        }

        await PostAsync(new { type = "voice-state", state = "recording" });
    }

    async Task StopVoiceAsync()
    {
        await PostAsync(new { type = "voice-state", state = "processing" });
        string text = "";
        try
        {
            text = await voice.StopAsync();
        }
        finally
        {
            voice.Recognized -= OnVoiceRecognized;
        }

        if (voiceRecognized == false)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                await PostAsync(new { type = "voice-state", state = "idle", message = "没有识别到语音" });
                return;
            }

            await PostAsync(new { type = "voice-text", text });
        }

        await PostAsync(new { type = "voice-state", state = "idle" });
    }

    void OnVoiceRecognized(string text)
    {
        voiceRecognized = true;
        _ = RunGuardedAsync(() => PostAsync(new { type = "voice-text", text }), isVoice: true);
    }

    void OnMessageChanged(string name)
    {
        if (name == characterName)
            stateDirty = true;
    }

    async Task PushStateAsync()
    {
        if (isReady == false || window == null)
            return;

        List<ChatMessage> messages = statistics.GetMessages(characterName);
        object[] snapshot;
        lock (messages)
        {
            snapshot = messages
                .Select(message => {
                    string? reasoning = null;
                    if (message.IsInputting && message.Content.Length == 0)
                    {
                        reasoning = message.Reasoning;
                        if (reasoning.Length > ReasoningPreviewLength)
                            reasoning = reasoning[^ReasoningPreviewLength..];
                    }

                    return (object)new {
                        sender = message.IsUser ? "我" : characterName,
                        content = message.Content,
                        reasoning,
                        fromUser = message.IsUser,
                        inputting = message.IsInputting,
                    };
                })
                .ToArray();
        }

        string json = JsonSerializer.Serialize(new {
            type = "state",
            characterName,
            messages = snapshot,
            voiceAvailable = voice.IsAvailable,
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
                await Task.Delay(StatePushIntervalMs, cancellationToken);

                bool voiceAvailable = voice.IsAvailable;
                if (voiceAvailable != lastVoiceAvailable)
                {
                    lastVoiceAvailable = voiceAvailable;
                    stateDirty = true;
                }

                if (stateDirty == false)
                    continue;

                stateDirty = false;
                await PushStateSafeAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    async Task PushStateSafeAsync()
    {
        try
        {
            await PushStateAsync();
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "同步角色对话窗口状态失败。");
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

    async Task RunGuardedAsync(Func<Task> action, bool isVoice = false)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "执行角色对话窗口操作失败。");
            try
            {
                if (isVoice)
                    await PostAsync(new { type = "voice-state", state = "error", message = exception.Message });
                else
                    await PostAsync(new { type = "send-error", message = exception.Message });
            }
            catch (Exception postException)
            {
                logger.LogDebug(postException, "发送角色对话窗口错误状态失败。");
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
        catch (Exception exception)
        {
            logger.LogDebug(exception, "设置角色对话窗口位置失败。");
        }
    }

    void SaveBounds()
    {
        try
        {
            storageSystem.SetObject(BoundsKey, bounds);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "保存角色对话窗口位置失败。");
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
        catch (Exception exception)
        {
            logger.LogDebug(exception, "关闭角色对话窗口失败。");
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

    const string BoundsKey = "ChatWindow/CharacterChatWindowBounds";
    const int DefaultWidth = 360;
    const int DefaultHeight = 440;
    const int MinCollapsedHeight = 43;
    const int StatePushIntervalMs = 60;
    const int ReasoningPreviewLength = 160;
    readonly SemaphoreSlim windowGate = new(1, 1);
    readonly ChatVoiceInput voice = new(resolveVoiceModel);
    volatile bool voiceRecognized;
    IAlifeWindow? window;
    TaskCompletionSource<bool>? readySource;
    CancellationTokenSource? stateLoopCancellation;
    Rectangle bounds;
    Rectangle dragStartBounds;
    int expandedHeight;
    string lastStateJson = "";
    bool lastVoiceAvailable;
    bool dragging;
    bool isReady;
    bool messageSubscribed;
    bool disposed;
    volatile bool stateDirty;
}
