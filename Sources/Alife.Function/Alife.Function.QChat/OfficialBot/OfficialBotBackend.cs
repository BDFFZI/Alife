using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Alife.Function.QChat;

sealed class OfficialBotBackend(QChatServiceConfig config, HttpClient http, ILogger logger,
    ConcurrentDictionary<(OneBotMessageType, long), OfficialBotBackend.Reply> replies) : IOneBotClient
{
    public event Action<OneBotBaseEvent>? EventReceived;

    public string Name => "QQ 官方机器人";
    public long BotId => -1;
    public long OwnerId => string.IsNullOrWhiteSpace(ownerOpenId) ? 0 : Alias("user", ownerOpenId);
    public string Instructions => $"""
        当前使用 QQ 官方机器人。回复时 targetId 照抄会话标签中的负数 ID，保留负号。主人私聊 ID：{(OwnerId == 0 ? "未设置" : OwnerId)}。
        给主人发私聊用 type="Private" 和主人私聊 ID。主动消息受 QQ 权限及额度限制，发送失败不要重复发送。
        QChat 正文默认使用 Markdown，直接写正文，不要包裹整段代码块。群聊无需 @。图片和文件分别用 QImage 和 QFile。
        需要用户选择时，在正文末尾附加指令按钮，例如：**接下来做什么？**[CQ:button,text=继续][CQ:button,text=换个话题]
        每个按钮用简短文字，点击会将该文字作为用户消息发送。按钮不可与语音、图片或文件混发。
        """;
    public bool IsConnected => socket.State == WebSocketState.Open && receiveTask.IsCompleted == false;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        JsonElement gateway = await api.RequestAsync("gateway", null, cancellationToken);
        Uri address = new(gateway.GetProperty("url").GetString()!);
        await socket.ConnectAsync(address, cancellationToken);
        JsonElement hello = await ReceiveAsync(cancellationToken);
        if (hello.GetProperty("op").GetInt32() != 10)
            throw new InvalidDataException("QQ 网关未返回 Hello。");

        int interval = hello.GetProperty("d").GetProperty("heartbeat_interval").GetInt32();
        await SendGatewayAsync(new
        {
            op = 2,
            d = new { token = $"QQBot {api.AccessToken}", intents = 1 << 25, shard = new[] { 0, 1 } }
        }, cancellationToken);

        JsonElement ready = await ReceiveAsync(cancellationToken);
        if (ready.GetProperty("op").GetInt32() != 0 || ready.GetProperty("t").GetString() != "READY")
            throw new InvalidDataException("QQ 网关鉴权失败，请检查机器人凭据和群聊、私聊事件权限。");

        sequence = ready.GetProperty("s").GetInt32();
        receiveTask = RunAsync(interval);
    }

    public Task SendPrivateMessage(long userId, string message) =>
        SendMessageAsync(OneBotMessageType.Private, userId, message);

    public Task SendGroupMessage(long groupId, string message) =>
        SendMessageAsync(OneBotMessageType.Group, groupId, message);

    public Task UploadPrivateFile(long userId, string filePath, string name) =>
        SendFileAsync(OneBotMessageType.Private, userId, filePath, OfficialFileType.File, name);

    public Task UploadGroupFile(long groupId, string filePath, string name) =>
        SendFileAsync(OneBotMessageType.Group, groupId, filePath, OfficialFileType.File, name);

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await stop.CancelAsync();
        socket.Dispose();
        await receiveTask;
        stop.Dispose();
    }

    internal sealed class Reply(string openId, string id)
    {
        public string OpenId { get; } = openId;
        public string Id { get; } = id;
        public DateTime ReceivedAt { get; } = DateTime.UtcNow;
        public int NextSequence() => Interlocked.Increment(ref sequence);

        int sequence;
    }

    readonly string appId = config.OfficialAppId.Trim();
    readonly string ownerOpenId = config.OfficialOwnerOpenId.Trim();
    readonly OfficialBotApi api = new(config.OfficialAppId.Trim(), config.OfficialAppSecret.Trim(), http, logger);
    readonly byte[] receiveBuffer = new byte[8192];
    readonly ClientWebSocket socket = new();
    readonly CancellationTokenSource stop = new();
    bool disposed;
    Task receiveTask = Task.CompletedTask;
    volatile int sequence;
    volatile bool awaitingAck;

    // 同一角色重连时沿用回复记录。别名包含 AppID，避免不同应用和真实 QQ 号共用会话。
    long Alias(string scope, string openId)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{appId}:{scope}:{openId}"));
        return BinaryPrimitives.ReadInt64LittleEndian(hash) | long.MinValue;
    }

    Task SendMessageAsync(OneBotMessageType type, long targetId, string message)
    {
        StringBuilder text = new();
        List<string> buttons = [];
        (string Path, OfficialFileType Type)? file = null;
        foreach (OneBotSegment.Segment segment in OneBotSegment.ParseCq(message))
        {
            if (segment.Type == "text")
                text.Append(segment["text"]);
            else if (segment.Type == "at" && type == OneBotMessageType.Group)
                continue; // 官方群聊通过 msg_id 回复，不发送虚拟号码。
            else if (segment.Type == "button" && segment["text"]?.Trim() is { Length: > 0 } label)
                buttons.Add(label);
            else if (segment.Type is "image" or "record" && file == null && segment["file"] is { } path)
            {
                file = (path, segment.Type == "image" ? OfficialFileType.Image : OfficialFileType.Voice);
            }
            else
                throw new NotSupportedException($"QQ 官方机器人无法发送此 CQ 消息段：{segment.Type}");
        }
        string content = text.ToString().Trim();
        if (file is { } media)
        {
            if (content.Length > 0 || buttons.Count > 0)
                throw new NotSupportedException("QQ 官方机器人需要单独发送文本和媒体文件。");
            return SendFileAsync(type, targetId, media.Path, media.Type);
        }
        if (content.Length == 0)
            throw new ArgumentException("QQ 官方机器人不能发送空消息。");

        (string pathPrefix, Dictionary<string, object> payload) = CreateMessage(type, targetId);
        return api.SendMarkdownAsync($"{pathPrefix}/messages", payload, content, buttons, stop.Token);
    }

    async Task SendFileAsync(OneBotMessageType type, long targetId, string content, OfficialFileType mediaType, string? name = null)
    {
        (string path, Dictionary<string, object> payload) = CreateMessage(type, targetId);
        string file = await api.UploadAsync(path, mediaType, content, name, stop.Token);
        payload["msg_type"] = 7;
        payload["media"] = new { file_info = file };
        await api.RequestAsync($"{path}/messages", payload, stop.Token);
    }

    (string Path, Dictionary<string, object> Payload) CreateMessage(OneBotMessageType type, long targetId)
    {
        bool owner = type == OneBotMessageType.Private && targetId != 0 && targetId == OwnerId;
        replies.TryGetValue((type, targetId), out Reply? reply);
        if (owner && reply != null && DateTime.UtcNow - reply.ReceivedAt >= TimeSpan.FromHours(1))
            reply = null;
        if (reply == null && owner == false)
            throw new InvalidOperationException("请使用官方机器人收到的对应会话 ID，或配置主人私聊 OpenID。");

        string scope = type == OneBotMessageType.Group ? "groups" : "users";
        string path = $"v2/{scope}/{Uri.EscapeDataString(reply?.OpenId ?? ownerOpenId)}";
        Dictionary<string, object> payload = new();
        if (reply != null)
        {
            payload["msg_id"] = reply.Id;
            payload["msg_seq"] = reply.NextSequence();
        }
        return (path, payload);
    }

    async Task RunAsync(int interval)
    {
        Task heartbeat = HeartbeatAsync(interval);
        try
        {
            while (stop.IsCancellationRequested == false)
            {
                JsonElement packet = await ReceiveAsync(stop.Token);
                switch (packet.GetProperty("op").GetInt32())
                {
                    case 0:
                        sequence = packet.GetProperty("s").GetInt32();
                        Dispatch(packet.GetProperty("t").GetString(), packet.GetProperty("d"));
                        break;
                    case 7:
                    case 9:
                        return;
                    case 11:
                        awaitingAck = false;
                        break;
                }
            }
        }
        catch (Exception error)
        {
            if (stop.IsCancellationRequested == false)
                logger.LogWarning(error, "QQ 官方机器人网关断开");
        }
        finally
        {
            await stop.CancelAsync();
            await heartbeat;
        }
    }

    async Task HeartbeatAsync(int interval)
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(interval));
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                if (awaitingAck)
                    throw new TimeoutException("QQ 网关心跳未确认。");
                awaitingAck = true;
                await SendGatewayAsync(new { op = 1, d = sequence }, stop.Token);
            }
        }
        catch (Exception error)
        {
            if (stop.IsCancellationRequested == false)
            {
                logger.LogWarning(error, "QQ 官方机器人心跳失败");
                socket.Abort();
            }
        }
    }

    void Dispatch(string? eventName, JsonElement data)
    {
        if (eventName is not ("C2C_MESSAGE_CREATE" or "GROUP_AT_MESSAGE_CREATE" or "GROUP_MESSAGE_CREATE"))
            return;

        bool group = eventName != "C2C_MESSAGE_CREATE";
        JsonElement author = data.GetProperty("author");
        if (author.TryGetProperty("bot", out JsonElement bot) && bot.ValueKind == JsonValueKind.True)
            return;

        string userId = author.GetProperty(group ? "member_openid" : "user_openid").GetString()!;
        string? groupId = group ? data.GetProperty("group_openid").GetString() : null;
        string name = group && author.TryGetProperty("username", out JsonElement username) ? username.ToString() : userId;
        bool mentioned = eventName == "GROUP_AT_MESSAGE_CREATE";
        string body = data.GetProperty("content").GetString() ?? "";
        // 全量模式下 @ 也走普通群消息事件，QQ 在 mentions 中标记当前机器人。
        if (eventName == "GROUP_MESSAGE_CREATE" && data.TryGetProperty("mentions", out JsonElement mentions) &&
            mentions.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement mention in mentions.EnumerateArray())
            {
                if (mention.TryGetProperty("is_you", out JsonElement self) == false || self.ValueKind != JsonValueKind.True)
                    continue;

                mentioned = true;
                if (mention.TryGetProperty("member_openid", out JsonElement member))
                    body = body.Replace($"<@{member.GetString()}>", "");
                break;
            }
        }
        StringBuilder content = new(body.Trim());
        if (data.TryGetProperty("attachments", out JsonElement attachments) && attachments.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement attachment in attachments.EnumerateArray())
                content.Append($"[附件: {attachment.GetProperty("url").GetString()}]");
        }

        long user = Alias(group ? "member" : "user", userId);
        OneBotMessageEvent message = new()
        {
            Time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            SelfId = BotId,
            UserId = user,
            GroupId = group ? Alias("group", groupId!) : 0,
            GroupName = groupId,
            Sender = new OneBotSender { UserId = user, Nickname = name },
            RawMessage = (mentioned ? $"[CQ:at,qq={BotId}] " : "") +
                         OneBotSegment.Escape(content.ToString())
        };
        replies[(message.MessageType, group ? message.GroupId : user)] = new(groupId ?? userId, data.GetProperty("id").GetString()!);
        EventReceived?.Invoke(message);
    }

    Task SendGatewayAsync(object payload, CancellationToken cancellationToken) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(payload)), WebSocketMessageType.Text, true, cancellationToken);

    async Task<JsonElement> ReceiveAsync(CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        WebSocketReceiveResult frame;
        do
        {
            frame = await socket.ReceiveAsync(new ArraySegment<byte>(receiveBuffer), cancellationToken);
            if (frame.MessageType == WebSocketMessageType.Close)
                throw new WebSocketException($"QQ 网关关闭连接（{frame.CloseStatus}）");
            buffer.Write(receiveBuffer, 0, frame.Count);
        } while (frame.EndOfMessage == false);
        return JsonSerializer.Deserialize<JsonElement>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }
}
