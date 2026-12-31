using System;
using System.Collections.Generic;
using Alife.Framework;

namespace Alife.Function.Neighbor;

public class WorldGroupMessage
{
    public string Sender { get; set; } = "";
    public string Content { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
    public bool FromUser { get; set; }
}

public static class GroupChatLog
{
    public static event Action? Changed;

    public static string MessagePrefix
    {
        get => messagePrefix ??= storageSystem?.GetObject<string>(PrefixStoragePath) ?? DefaultPrefix;
        set
        {
            messagePrefix = value;
            storageSystem?.SetObject(PrefixStoragePath, value);
        }
    }

    [InitializeOnLoad]
    public static void Initialize(StorageSystem system)
    {
        storageSystem = system;
    }

    public static void ExpectOwnMessage(string fullText, string content)
    {
        lock (syncRoot)
        {
            PurgeExpiredOwnMessages();
            ownMessages.Add(new PendingOwnMessage { Full = fullText, Content = content, Time = DateTime.Now });
        }
    }

    public static void RecordBroadcast(string broadcastText)
    {
        string sender;
        string content;
        bool fromUser = false;
        lock (syncRoot)
        {
            PurgeExpiredOwnMessages();
            int index = ownMessages.FindIndex(entry => entry.Full == broadcastText);
            if (index >= 0)
            {
                (sender, _) = ParseBroadcastText(broadcastText);
                content = ownMessages[index].Content;
                fromUser = true;
                ownMessages.RemoveAt(index);
            }
            else
            {
                (sender, content) = ParseBroadcastText(broadcastText);
            }

            Append(sender, content, fromUser);
        }

        Changed?.Invoke();
    }

    public static void Clear()
    {
        lock (syncRoot)
        {
            log.Clear();
            ownMessages.Clear();
        }

        Changed?.Invoke();
    }

    public static List<WorldGroupMessage> GetAll()
    {
        lock (syncRoot)
            return [.. log];
    }

    static (string Sender, string Content) ParseBroadcastText(string broadcastText)
    {
        const string head = "[来自";
        const string tail = "的广播消息]";
        if (broadcastText.StartsWith(head))
        {
            int end = broadcastText.IndexOf(tail, head.Length, StringComparison.Ordinal);
            if (end > head.Length)
                return (broadcastText.Substring(head.Length, end - head.Length), broadcastText.Substring(end + tail.Length));
        }
        return ("", broadcastText);
    }

    static void Append(string sender, string content, bool fromUser)
    {
        log.Add(new WorldGroupMessage {
            Sender = sender,
            Content = content,
            Time = DateTime.Now,
            FromUser = fromUser
        });
        if (log.Count > MaxCount)
            log.RemoveRange(0, log.Count - MaxCount);
    }

    static void PurgeExpiredOwnMessages()
    {
        DateTime deadline = DateTime.Now - OwnMessageLifetime;
        ownMessages.RemoveAll(entry => entry.Time < deadline);
    }

    const int MaxCount = 200;
    const string PrefixStoragePath = "Neighbor/GroupMessagePrefix";
    const string DefaultPrefix = "[来自用户的广播消息]";
    static readonly TimeSpan OwnMessageLifetime = TimeSpan.FromSeconds(10);
    static readonly object syncRoot = new();
    static readonly List<WorldGroupMessage> log = new();
    static readonly List<PendingOwnMessage> ownMessages = new();
    static StorageSystem? storageSystem;
    static string? messagePrefix;

    sealed class PendingOwnMessage
    {
        public required string Full { get; init; }
        public required string Content { get; init; }
        public required DateTime Time { get; init; }
    }
}
