using System.Collections.Concurrent;
using System.Text;
using Alife.Foundation;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using ChatMessageContent = Microsoft.SemanticKernel.ChatMessageContent;

namespace Alife.Framework;

public class ChatMessage
{
    /// <summary>
    /// 只在追加内容后重新生成字符串，避免流式读取时反复复制整条消息。
    /// </summary>
    public string Content
    {
        get
        {
            lock (textLock)
                return content ??= contentBuilder.ToString();
        }
        init => AppendContent(value);
    }
    public string Reasoning
    {
        get
        {
            lock (textLock)
                return reasoning ??= reasoningBuilder.ToString();
        }
    }
    public bool HasReasoning
    {
        get
        {
            lock (textLock)
                return reasoningBuilder.Length != 0;
        }
    }
    public string? ThinkingReason { get; set; }
    public bool IsUser { get; set; }
    public bool IsInputting { get; set; }
    public bool IsReasoning { get; set; }

    /// <summary>本轮实际进入模型上下文的原始消息，用于界面还原多模态内容与角色顺序。</summary>
    public ChatMessageContent[]? SourceContents { get; set; }
    /// <summary>界面使用的不可变内容列表快照，避免与历史中的原地增删并发。</summary>
    public ChatMessageContent[]? DisplayContents { get; set; }

    public void AppendContent(string text)
    {
        lock (textLock)
        {
            contentBuilder.Append(text);
            content = null;
        }
    }
    public void AppendReasoning(string text)
    {
        lock (textLock)
        {
            reasoningBuilder.Append(text);
            reasoning = null;
        }
    }

    readonly object textLock = new();
    readonly StringBuilder contentBuilder = new();
    readonly StringBuilder reasoningBuilder = new();
    string? content;
    string? reasoning;
}

public static class ChatMessageContentSnapshot
{
    public static ChatMessageContent Copy(ChatMessageContent content)
    {
        ChatMessageContent snapshot = new(content.Role, new ChatMessageContentItemCollection(),
            content.ModelId, content.InnerContent, content.Encoding, content.Metadata);
        foreach (KernelContent item in content.Items)
            snapshot.Items.Add(item);
        return snapshot;
    }

    public static ChatMessageContent[] CopyAll(IReadOnlyList<ChatMessageContent> contents)
    {
        ChatMessageContent[] snapshots = new ChatMessageContent[contents.Count];
        for (int index = 0; index < contents.Count; index++)
            snapshots[index] = Copy(contents[index]);
        return snapshots;
    }
}

public sealed class ChatHistorySnapshotBoundary
{
    public void OnEditing()
    {
        lock (sync)
        {
        }
    }

    public void CaptureIfIdle(Func<bool> isEditing, Action capture)
    {
        lock (sync)
        {
            if (isEditing() == false)
                capture();
        }
    }

    readonly object sync = new();
}

/// <summary>
/// 订阅已激活角色的 ChatBot，按角色维护对话消息、流式状态与条数上限。
/// </summary>
public sealed class ChatMessageStatistics
{
    public ChatMessageStatistics(ChatActivitySystem system, StorageSystem storageSystem)
    {
        this.storageSystem = storageSystem;
        maxMessageCount = storageSystem.GetSetting(MaxMessageCountKey, 100);

        system.ActivatingCreated += OnActivityCreated;
        system.Deactivated += OnActivityDeactivated;
        system.ActivationFailed += OnActivationFailed;

        // 插件可能在角色已经激活后热加载，补挂当前活动
        foreach (ChatActivity activity in system.GetAllChatActivities())
            Attach(activity);
    }

    public event Action? ChatbotMapUpdated;
    public event Action<string>? MessageChanged;
    public event Action<string, Exception>? ChatExceptionThrew;

    /// <summary>消息列表的保留上限，变更后立即持久化。</summary>
    public int MaxMessageCount
    {
        get => maxMessageCount;
        set
        {
            maxMessageCount = value;
            storageSystem.SetSetting(MaxMessageCountKey, value);
        }
    }

    public List<ChatMessage> GetMessages(string name)
    {
        return messagesMap.GetOrAdd(name, _ => new List<ChatMessage>());
    }
    public void ClearMessages(string name)
    {
        if (messagesMap.TryGetValue(name, out List<ChatMessage>? list))
        {
            lock (list)
                list.Clear();

            MessageChanged?.Invoke(name);
        }
    }
    public void RefreshMessages(string name) => MessageChanged?.Invoke(name);

    /// <summary>若给出 displayMessage，模型收到 message，用户界面保留传入的消息实例。</summary>
    public bool SendMessage(string name, string message, ChatMessage? displayMessage = null)
    {
        if (chatbotMap.TryGetValue(name, out ChatBot? bot) == false)
            return false;

        if (displayMessage == null)
        {
            bot.Chat(message);
            return true;
        }

        if (botEvents.TryGetValue(bot, out BotEvents? events) == false)
            return false;

        ChatMessageContent content = new(AuthorRole.User, message);
        lock (outgoingLock)
            outgoingRegistrations[content] = new OutgoingRegistration(displayMessage, events, GetMessages(name));
        _ = SendWithDisplayMessageAsync(bot, content);
        return true;
    }

    readonly ConcurrentDictionary<string, ChatBot> chatbotMap = new();
    readonly ConcurrentDictionary<string, List<ChatMessage>> messagesMap = new();
    readonly ConcurrentDictionary<ChatBot, BotEvents> botEvents = new();
    readonly Dictionary<ChatMessageContent, OutgoingRegistration> outgoingRegistrations = new(ReferenceEqualityComparer.Instance);
    readonly StorageSystem storageSystem;
    readonly object outgoingLock = new();
    int maxMessageCount;

    const string MaxMessageCountKey = "ChatMessageStatistics/MaxMessageCount";

    /// <summary>
    /// 确保指定 Activity 的 ChatBot 事件已挂接到消息列表。
    /// 幂等操作，重复调用安全。
    /// </summary>
    void OnActivityCreated(ChatActivity activity)
    {
        Attach(activity);
        ChatbotMapUpdated?.Invoke();
    }
    void Attach(ChatActivity activity)
    {
        if (botEvents.ContainsKey(activity.ChatBot))
            return;

        string name = activity.Character.Name;
        List<ChatMessage> messages = GetMessages(name);

        BotEvents events = new();
        events.ChatContentSend = content => {
            OutgoingRegistration? registration;
            lock (outgoingLock)
                outgoingRegistrations.TryGetValue(content, out registration);

            lock (messages) {
                events.PendingOutgoing = registration?.Message;
                events.PendingUserContent = content;
                events.PendingUserDisplay = null;
                events.PendingReply = null;
                events.PendingReplyContents.Clear();
            }
        };
        events.ChatSent = message => {
            string? thinkingReason = null;
            if (activity.ChatBot.LanguageModel != null)
            {
                activity.ChatBot.LanguageModel.GetThinkingRequester().Query(list => {
                    if (list.Count > 0)
                        thinkingReason = string.Join(" | ", list.Select(marker => marker.Reason));
                });
            }

            lock (messages)
            {
                ChatMessage userMessage = events.PendingOutgoing ?? new ChatMessage { Content = message, IsUser = true };
                if (events.PendingUserContent != null)
                    userMessage.SourceContents = [events.PendingUserContent];
                if (events.PendingUserDisplay != null)
                    userMessage.DisplayContents = [events.PendingUserDisplay];
                events.PendingOutgoing = null;
                events.PendingUserContent = null;
                events.PendingUserDisplay = null;
                messages.Add(userMessage);

                ChatMessage replyMessage = new() {
                    IsUser = false,
                    IsInputting = true,
                    ThinkingReason = thinkingReason,
                };
                messages.Add(replyMessage);
                events.PendingReply = replyMessage;
                events.PendingReplyContents.Clear();
                TrimMessages(name);
            }

            MessageChanged?.Invoke(name);
        };
        events.ChatHistoryAdd = content => {
            lock (messages)
            {
                if (ReferenceEquals(content, events.PendingUserContent))
                {
                    events.PendingUserDisplay = ChatMessageContentSnapshot.Copy(content);
                    return;
                }
                if (events.PendingReply == null)
                    return;
                events.PendingReplyContents.Add(content);
                events.PendingReply.SourceContents = [.. events.PendingReplyContents];
                events.PendingReply.DisplayContents = ChatMessageContentSnapshot.CopyAll(events.PendingReplyContents);
            }
        };
        events.ChatHistoryEditing = () => events.SnapshotBoundary.OnEditing();
        events.ChatHistoryEdited = () => {
            bool updated = false;
            events.SnapshotBoundary.CaptureIfIdle(
                () => activity.ChatBot.IsChatHistoryOccupied,
                () => {
                    lock (messages)
                    {
                        foreach (ChatMessage message in messages)
                            if (message.SourceContents is { } sources)
                                message.DisplayContents = ChatMessageContentSnapshot.CopyAll(sources);
                    }
                    updated = true;
                });
            if (updated)
                MessageChanged?.Invoke(name);
        };
        events.ChatReceived = obj => {
            lock (messages)
            {
                ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                if (aiMessage == null)
                    return;

                aiMessage.IsReasoning = false;
                aiMessage.AppendContent(obj);
            }

            MessageChanged?.Invoke(name);
        };
        events.ReasoningReceived = obj => {
            lock (messages)
            {
                ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                if (aiMessage == null)
                    return;

                aiMessage.IsReasoning = true;
                aiMessage.AppendReasoning(obj);
            }

            MessageChanged?.Invoke(name);
        };
        events.ChatOver = () => {
            bool updated = false;
            lock (messages)
            {
                ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                if (aiMessage != null)
                {
                    aiMessage.IsReasoning = false;
                    aiMessage.IsInputting = false;
                    updated = true;
                }
                events.PendingReply = null;
                events.PendingReplyContents.Clear();
            }

            if (updated)
                MessageChanged?.Invoke(name);
        };
        events.ChatExceptionThrow = exception => {
            if (exception is OperationCanceledException)
                return;

            ChatExceptionThrew?.Invoke(name, exception);
        };

        botEvents[activity.ChatBot] = events;
        chatbotMap[name] = activity.ChatBot; // 幂等：直接赋值覆盖，避免重复激活时抛异常
        activity.ChatBot.ChatContentSend += events.ChatContentSend;
        activity.ChatBot.ChatSent += events.ChatSent;
        activity.ChatBot.ChatHistoryAdd += events.ChatHistoryAdd;
        activity.ChatBot.ChatHistoryEditing += events.ChatHistoryEditing;
        activity.ChatBot.ChatHistoryEdited += events.ChatHistoryEdited;
        activity.ChatBot.ChatReceived += events.ChatReceived;
        activity.ChatBot.ReasoningReceived += events.ReasoningReceived;
        activity.ChatBot.ChatOver += events.ChatOver;
        activity.ChatBot.ChatExceptionThrow += events.ChatExceptionThrow;
    }
    void Detach(ChatBot bot)
    {
        if (botEvents.TryRemove(bot, out BotEvents? events) == false)
            return;

        bot.ChatContentSend -= events.ChatContentSend;
        bot.ChatSent -= events.ChatSent;
        bot.ChatHistoryAdd -= events.ChatHistoryAdd;
        bot.ChatHistoryEditing -= events.ChatHistoryEditing;
        bot.ChatHistoryEdited -= events.ChatHistoryEdited;
        bot.ChatReceived -= events.ChatReceived;
        bot.ReasoningReceived -= events.ReasoningReceived;
        bot.ChatOver -= events.ChatOver;
        bot.ChatExceptionThrow -= events.ChatExceptionThrow;
    }
    void OnActivationFailed(Character character, Exception _)
    {
        if (chatbotMap.TryRemove(character.Name, out ChatBot? bot))
            Detach(bot);

        ChatbotMapUpdated?.Invoke();
    }
    void OnActivityDeactivated(ChatActivity activity)
    {
        string name = activity.Character.Name;
        chatbotMap.TryRemove(name, out _);
        Detach(activity.ChatBot);
        ChatbotMapUpdated?.Invoke();
    }

    void TrimMessages(string name)
    {
        if (messagesMap.TryGetValue(name, out List<ChatMessage>? list) && list.Count > MaxMessageCount)
        {
            list.RemoveRange(0, list.Count - MaxMessageCount);
        }
    }
    async Task SendWithDisplayMessageAsync(ChatBot bot, ChatMessageContent content)
    {
        try
        {
            await bot.ChatAsync(content);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            AlifeLog.LogError(exception);
        }
        finally
        {
            OutgoingRegistration? registration;
            lock (outgoingLock)
                outgoingRegistrations.Remove(content, out registration);
            if (registration != null)
            {
                lock (registration.Messages)
                {
                    if (ReferenceEquals(registration.Events.PendingOutgoing, registration.Message))
                        registration.Events.PendingOutgoing = null;
                }
            }
        }
    }
    sealed class BotEvents
    {
        public Action<ChatMessageContent> ChatContentSend { get; set; } = null!;
        public Action<string> ChatSent { get; set; } = null!;
        public Action<ChatMessageContent> ChatHistoryAdd { get; set; } = null!;
        public Action ChatHistoryEditing { get; set; } = null!;
        public Action ChatHistoryEdited { get; set; } = null!;
        public Action<string> ChatReceived { get; set; } = null!;
        public Action<string> ReasoningReceived { get; set; } = null!;
        public Action ChatOver { get; set; } = null!;
        public Action<Exception> ChatExceptionThrow { get; set; } = null!;
        public ChatMessage? PendingOutgoing { get; set; }
        public ChatMessageContent? PendingUserContent { get; set; }
        public ChatMessageContent? PendingUserDisplay { get; set; }
        public ChatMessage? PendingReply { get; set; }
        public List<ChatMessageContent> PendingReplyContents { get; } = [];
        public ChatHistorySnapshotBoundary SnapshotBoundary { get; } = new();
    }
    sealed record OutgoingRegistration(ChatMessage Message, BotEvents Events, List<ChatMessage> Messages);
}
