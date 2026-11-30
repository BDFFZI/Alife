using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Alife.Framework;

namespace Alife.Function.ChatWindow;

public class ChatMessage
{
    /// <summary>
    /// 取值命中缓存时返回同一字符串实例，Blazor 比较文本帧会直接命中引用相等，
    /// 长对话不会在每次流式刷新时把所有历史消息重新复制一遍。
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

public static class ChatMessageStatistics
{
    [InitializeOnLoad]
    public static void Initialize(ChatActivitySystem system, StorageSystem storageSystem)
    {
        ChatMessageStatistics.storageSystem = storageSystem;
        maxMessageCount = storageSystem.GetSetting(maxMessageCountKey, 100);

        system.ActivatingCreated += OnActivityCreated;
        system.Deactivated += OnActivityDeactivated;
        system.ActivationFailed += OnActivationFailed;

        //插件可能在角色已经激活后热加载，补挂当前活动
        foreach (ChatActivity activity in system.GetAllChatActivities())
            Attach(activity);
    }

    [UninitializeOnUnload]
    public static void Uninitialize(ChatActivitySystem system)
    {
        system.ActivatingCreated -= OnActivityCreated;
        system.Deactivated -= OnActivityDeactivated;
        system.ActivationFailed -= OnActivationFailed;

        foreach (ChatBot bot in botEvents.Keys.ToArray())
            Detach(bot);

        chatbotMap.Clear();
        messagesMap.Clear();
        draftMap.Clear();
    }

    public static event Action? ChatbotMapUpdated;
    public static event Action<string>? MessageChanged;
    public static event Action<string, Exception>? ChatExceptionThrew;

    /// <summary>消息列表的保留上限，变更后立即持久化。</summary>
    public static int MaxMessageCount
    {
        get => maxMessageCount;
        set
        {
            maxMessageCount = value;
            storageSystem.SetSetting(maxMessageCountKey, value);
        }
    }

    public static List<ChatMessage> GetMessages(string name)
    {
        return messagesMap.GetOrAdd(name, _ => new List<ChatMessage>());
    }
    public static void ClearMessages(string name)
    {
        if (messagesMap.TryGetValue(name, out List<ChatMessage>? list))
        {
            lock (list)
                list.Clear();

            MessageChanged?.Invoke(name);
        }
    }
    public static bool SendMessage(string name, string message)
    {
        if (chatbotMap.TryGetValue(name, out ChatBot? bot) == false)
            return false;

        bot.Chat(message);
        return true;
    }

    public static string GetDraft(string name) => draftMap.GetValueOrDefault(name) ?? "";
    public static void SetDraft(string name, string draft) => draftMap[name] = draft;

    static readonly ConcurrentDictionary<string, ChatBot> chatbotMap = new();
    static readonly ConcurrentDictionary<string, List<ChatMessage>> messagesMap = new();
    static readonly Dictionary<string, string> draftMap = new();
    static readonly Dictionary<ChatBot, BotEvents> botEvents = new();
    static StorageSystem storageSystem = null!;
    static int maxMessageCount;

    const string maxMessageCountKey = "ChatMessageStatistics/MaxMessageCount";

    /// <summary>
    /// 确保指定Activity的ChatBot事件已挂接到UI消息列表。
    /// 幂等操作，重复调用安全。
    /// </summary>
    static void OnActivityCreated(ChatActivity activity)
    {
        Attach(activity);
        ChatbotMapUpdated?.Invoke();
    }
    static void Attach(ChatActivity activity)
    {
        if (botEvents.ContainsKey(activity.ChatBot))
            return;

        string name = activity.Character.Name;
        List<ChatMessage> messages = GetMessages(name);
        chatbotMap[name] = activity.ChatBot; // 幂等：直接赋值覆盖，避免重复激活时抛异常

        BotEvents events = new() {
            ChatSent = message => {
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
                    messages.Add(new ChatMessage { Content = message, IsUser = true });
                    messages.Add(new ChatMessage {
                        IsUser = false,
                        IsInputting = true,
                        ThinkingReason = thinkingReason,
                    });
                    TrimMessages(name);
                }

                MessageChanged?.Invoke(name);
            },
            ChatReceived = obj => {
                lock (messages)
                {
                    ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                    if (aiMessage == null)
                        return;

                    aiMessage.IsReasoning = false;
                    aiMessage.AppendContent(obj);
                }

                MessageChanged?.Invoke(name);
            },
            ReasoningReceived = obj => {
                lock (messages)
                {
                    ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                    if (aiMessage == null)
                        return;

                    aiMessage.IsReasoning = true;
                    aiMessage.AppendReasoning(obj);
                }

                MessageChanged?.Invoke(name);
            },
            ChatOver = () => {
                lock (messages)
                {
                    ChatMessage? aiMessage = messages.FindLast(m => m is { IsUser: false, IsInputting: true });
                    if (aiMessage == null)
                        return;

                    aiMessage.IsReasoning = false;
                    aiMessage.IsInputting = false;
                }

                MessageChanged?.Invoke(name);
            },
            ChatExceptionThrow = exception => {
                if (exception is OperationCanceledException)
                    return;

                ChatExceptionThrew?.Invoke(name, exception);
            },
        };

        botEvents[activity.ChatBot] = events;
        activity.ChatBot.ChatSent += events.ChatSent;
        activity.ChatBot.ChatReceived += events.ChatReceived;
        activity.ChatBot.ReasoningReceived += events.ReasoningReceived;
        activity.ChatBot.ChatOver += events.ChatOver;
        activity.ChatBot.ChatExceptionThrow += events.ChatExceptionThrow;
    }
    static void Detach(ChatBot bot)
    {
        if (botEvents.Remove(bot, out BotEvents? events) == false)
            return;

        bot.ChatSent -= events.ChatSent;
        bot.ChatReceived -= events.ChatReceived;
        bot.ReasoningReceived -= events.ReasoningReceived;
        bot.ChatOver -= events.ChatOver;
        bot.ChatExceptionThrow -= events.ChatExceptionThrow;
    }
    static void OnActivationFailed(Character character, Exception _)
    {
        if (chatbotMap.TryRemove(character.Name, out ChatBot? bot))
            Detach(bot);

        ChatbotMapUpdated?.Invoke();
    }
    static void OnActivityDeactivated(ChatActivity activity)
    {
        string name = activity.Character.Name;
        chatbotMap.TryRemove(name, out _);
        Detach(activity.ChatBot);
        ChatbotMapUpdated?.Invoke();
    }

    static void TrimMessages(string name)
    {
        if (messagesMap.TryGetValue(name, out List<ChatMessage>? list) && list.Count > MaxMessageCount)
        {
            list.RemoveRange(0, list.Count - MaxMessageCount);
        }
    }

    sealed class BotEvents
    {
        public required Action<string> ChatSent { get; init; }
        public required Action<string> ChatReceived { get; init; }
        public required Action<string> ReasoningReceived { get; init; }
        public required Action ChatOver { get; init; }
        public required Action<Exception> ChatExceptionThrow { get; init; }
    }
}
