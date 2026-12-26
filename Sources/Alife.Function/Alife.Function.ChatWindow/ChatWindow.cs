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
using Alife.Function.MessageRendering;
using Alife.Framework;
using Microsoft.Extensions.Logging;

namespace Alife.Function.ChatWindow;

public sealed class ChatWindow(
    Character character,
    ClientDataStore clientDataStore,
    ChatActivity activity,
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
                throw new ObjectDisposedException(nameof(ChatWindow));

            if (messageSubscribed == false)
            {
                statistics.MessageChanged += OnStateChanged;
                ChatFiles.PendingChanged += OnStateChanged;
                MessageDisplay.Changed += OnDisplayChanged;
                clientDataStore.AvatarChanged += OnAvatarChanged;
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
                statistics.MessageChanged -= OnStateChanged;
                ChatFiles.PendingChanged -= OnStateChanged;
                MessageDisplay.Changed -= OnDisplayChanged;
                clientDataStore.AvatarChanged -= OnAvatarChanged;
                messageSubscribed = false;
            }

            richEntries.Clear();
            await DisposeWindowAsync();
        }
        finally
        {
            windowGate.Release();
        }
    }

    internal void RefreshAuditoryState()
    {
        if (isReady == false)
            return;

        ApplyAuditoryState(ChatListening.Read(activity));
    }

    void ApplyAuditoryState(ChatListening state)
    {
        if (isReady == false)
            return;

        if (state == lastAuditoryState)
            return;

        lastAuditoryState = state;
        _ = RunGuardedAsync(() => PostAsync(new {
            type = "auditory",
            available = state.Available,
            microphone = state.Microphone,
            systemAudio = state.SystemAudio,
        }));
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

        string pluginId = pluginSystem.PluginContext.GetTypeAttachedPlugin(typeof(ChatWindow))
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
        sentPreviewIds.Clear();
        lastAuditoryState = default;
        isReady = false;

        try
        {
            await created.Launch();

            Task ready = await Task.WhenAny(readySource.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            if (ready != readySource.Task)
                logger.LogWarning("角色对话窗口未在超时前完成初始化，继续显示。");

            await created.ExecuteScriptAsync(MessageFilePreview.Script);
            stateChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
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

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.TryGetProperty("type", out JsonElement typeProperty) == false)
            return;

        switch (typeProperty.GetString())
        {
            case "ready":
                isReady = true;
                OnAvatarChanged();
                RefreshAuditoryState();
                stateChanged.TrySetResult();
                readySource?.TrySetResult(true);
                break;
            case "send" when root.TryGetProperty("text", out JsonElement input) && input.GetString() is string text:
                _ = RunGuardedAsync(() => SendAsync(text));
                break;
            case "select_attachment":
                bool folder = root.GetProperty("folder").GetBoolean();
                _ = RunGuardedAsync(() => SelectAttachmentAsync(folder));
                break;
            case "add_attachment" when TryGetString(root, "name", out string? fileName) && root.TryGetProperty("data", out JsonElement payload):
                string? data = payload.GetString();
                _ = RunGuardedAsync(() => AddAttachmentAsync(fileName, data));
                break;
            case "remove_attachment" when TryGetString(root, "id", out string? removeId):
                ChatFiles.Remove(characterName, removeId);
                break;
            case "open_attachment" when TryGetString(root, "id", out string? openId):
                _ = RunGuardedAsync(() => OpenAttachmentAsync(openId, false));
                break;
            case "reveal_attachment" when TryGetString(root, "id", out string? revealId):
                _ = RunGuardedAsync(() => OpenAttachmentAsync(revealId, true));
                break;
            case "toggle_microphone":
                _ = RunGuardedAsync(async () => {
                    ChatListening state = await ChatListening.ToggleAsync(activity, microphone: true);
                    ApplyAuditoryState(state);
                });
                break;
            case "toggle_system_audio":
                _ = RunGuardedAsync(async () => {
                    ChatListening state = await ChatListening.ToggleAsync(activity, microphone: false);
                    ApplyAuditoryState(state);
                });
                break;
            case "toggle_history" when root.TryGetProperty("expanded", out JsonElement expandedProperty):
                _ = RunGuardedAsync(() => SetHistoryExpandedAsync(expandedProperty.GetBoolean()));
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
        ChatWindowSettings settings = storageSystem.GetObject(ChatWindowSettings.StorageKey, new ChatWindowSettings())
            ?? new ChatWindowSettings();
        if (ChatFiles.Send(statistics, characterName, settings.UserTag, message) == false)
        {
            await PostAsync(new { type = "send-error", message = "角色当前未在运行" });
            return;
        }

        await PostAsync(new { type = "sent" });
    }

    async Task OpenAttachmentAsync(string id, bool reveal)
    {
        ChatAttachment attachment = ChatFiles.Find(statistics, characterName, id);
        if (reveal || attachment.IsFolder)
            await ChatFiles.RevealAsync(alifeApplication, attachment);
        else
            await PostAsync(new { type = "preview", id, file = await ChatFiles.PreviewAsync(attachment) });
    }

    async Task SelectAttachmentAsync(bool folder)
    {
        string? warning = await ChatFiles.SelectAsync(alifeApplication, characterName, folder);
        if (warning != null)
            await PostAsync(new { type = "notice", message = warning });
    }

    async Task AddAttachmentAsync(string fileName, string? data)
    {
        try
        {
            await ChatFiles.AddAsync(characterName, fileName, data);
        }
        finally
        {
            await PostAsync(new { type = "attachment_received" });
        }
    }

    void OnAvatarChanged()
    {
        if (isReady)
            _ = RunGuardedAsync(() => PostAsync(new { type = "avatar", image = clientDataStore.GetAvatar(character) }));
    }

    void OnDisplayChanged() => stateChanged.TrySetResult();

    void OnStateChanged(string name)
    {
        if (name == characterName)
            stateChanged.TrySetResult();
    }

    async Task PushStateAsync()
    {
        if (isReady == false || window == null)
            return;

        List<ChatMessage> messages = statistics.GetMessages(characterName);
        IReadOnlyList<ChatAttachment> pendingAttachments = ChatFiles.Pending(characterName);
        List<object> previews = [];
        List<string> previewIds = [];
        void CollectPreview(ChatAttachment attachment)
        {
            if (attachment.IsImage == false || attachment.PreviewDataUri == null ||
                sentPreviewIds.Contains(attachment.Id) || previewIds.Contains(attachment.Id))
                return;
            previewIds.Add(attachment.Id);
            previews.Add(new { id = attachment.Id, dataUri = attachment.PreviewDataUri });
        }
        static object CreateAttachmentState(ChatAttachment attachment) => new {
            id = attachment.Id,
            fileName = attachment.FileName,
            size = attachment.Size,
            isFolder = attachment.IsFolder,
            isImage = attachment.IsImage,
        };

        ChatMessage[] history;
        lock (messages)
            history = [.. messages];
        List<object> richUpdates = [];
        object[] snapshot = history
            .Select(message => {
                string? reasoning = null;
                if (message.IsInputting && message.Content.Length == 0)
                {
                    reasoning = message.Reasoning;
                    if (reasoning.Length > ReasoningPreviewLength)
                        reasoning = reasoning[^ReasoningPreviewLength..];
                }

                ChatAttachment[] files = ChatFiles.ForMessage(message);
                foreach (ChatAttachment attachment in files)
                    CollectPreview(attachment);

                string? rich = MessageContentRendering.RenderForMessage(message, message.DisplayContents, activity);
                int? richId = null;
                if (rich != null)
                {
                    if (richEntries.TryGetValue(message, out RichEntry? entry) == false)
                    {
                        entry = new RichEntry { Id = ++nextRichId };
                        richEntries.Add(message, entry);
                    }
                    richId = entry.Id;
                    if (entry.Html != rich)
                    {
                        entry.Html = rich;
                        richUpdates.Add(new { id = entry.Id, html = rich });
                    }
                }
                else
                    richEntries.Remove(message);

                return (object)new {
                    sender = message.IsUser ? "我" : characterName,
                    content = message.Content,
                    formatted = richId == null ? MessageDisplay.Format(message, activity)?.Value : null,
                    richId,
                    reasoning,
                    fromUser = message.IsUser,
                    inputting = message.IsInputting,
                    attachments = files.Select(CreateAttachmentState).ToArray(),
                };
            })
            .ToArray();
        {
            HashSet<ChatMessage> currentMessages = [.. history];
            List<ChatMessage> stale = [];
            foreach (ChatMessage key in richEntries.Keys)
                if (currentMessages.Contains(key) == false)
                    stale.Add(key);
            foreach (ChatMessage key in stale)
                richEntries.Remove(key);
        }
        foreach (ChatAttachment attachment in pendingAttachments)
            CollectPreview(attachment);
        object[] pendingSnapshot = pendingAttachments.Select(CreateAttachmentState).ToArray();

        string json = JsonSerializer.Serialize(new {
            type = "state",
            characterName,
            messages = snapshot,
            pendingAttachments = pendingSnapshot,
            previews = previews.ToArray(),
            richUpdates = richUpdates.ToArray(),
            maxAttachmentBytes = ChatFiles.MaxBytes,
        });
        if (json == lastStateJson)
            return;

        await PostJsonAsync(json);
        lastStateJson = json;
        foreach (string id in previewIds)
            sentPreviewIds.Add(id);
    }

    async Task StateLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (cancellationToken.IsCancellationRequested == false)
            {
                await stateChanged.Task.WaitAsync(cancellationToken);
                await Task.Delay(StatePushIntervalMs, cancellationToken);
                stateChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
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

    async Task RunGuardedAsync(Func<Task> action)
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

    async Task SetHistoryExpandedAsync(bool expanded)
    {
        int height = expanded ? DefaultHeight : MinCollapsedHeight;
        Rectangle next = new(bounds.X, Math.Max(0, bounds.Bottom - height), bounds.Width, height);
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
    ChatListening lastAuditoryState;
    IAlifeWindow? window;
    TaskCompletionSource<bool>? readySource;
    CancellationTokenSource? stateLoopCancellation;
    Rectangle bounds;
    Rectangle dragStartBounds;
    string characterName => character.Name;
    string lastStateJson = "";
    readonly HashSet<string> sentPreviewIds = new();
    readonly Dictionary<ChatMessage, RichEntry> richEntries = new();
    int nextRichId;
    bool dragging;
    bool isReady;
    bool messageSubscribed;
    bool disposed;
    volatile TaskCompletionSource stateChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);

    sealed class RichEntry
    {
        public int Id { get; init; }
        public string? Html { get; set; }
    }
}
