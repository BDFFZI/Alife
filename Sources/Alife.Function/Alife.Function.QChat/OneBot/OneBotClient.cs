using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.QChat;

/// <summary>
/// 基础的 OneBot v11 客户端，提供多态事件分发。
/// </summary>
public class OneBotClient(string url, string token = "") : IOneBotApi
{
    /// <summary>
    /// 事件接收回调。
    /// </summary>
    public event Action<OneBotBaseEvent>? EventReceived;

    /// <summary>
    /// 连接状态改变回调。
    /// </summary>
    public event Action<bool>? ConnectionStatusChanged;

    /// <summary>
    /// 当前 Bot 的 QQ 号。
    /// </summary>
    public long BotId { get; private set; }
    public long OwnerId { get; init; }
    public string Name => "OneBot";
    public string Instructions => $"你的 QQ 是 {BotId}，主人 QQ 是 {OwnerId}。目标用数字 QQ 号或群号。支持 CQ 码，群聊可用 [CQ:at,qq=发送者ID] 指定回复人。";

    /// <summary>
    /// 是否已连接。
    /// </summary>
    public bool IsConnected => ws.State == WebSocketState.Open && BotId != 0;

    /// <summary>
    /// WebSocket 地址。
    /// </summary>
    public string Url { get => url; set => url = value; }

    /// <summary>
    /// 认证 Token。
    /// </summary>
    public string Token { get => token; set => token = value; }


    public Task ConnectAsync() => ConnectAsync(CancellationToken.None);

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        await DisconnectAsync();
        ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        ws.Options.KeepAliveTimeout = TimeSpan.FromSeconds(10);
        if (string.IsNullOrEmpty(token) == false)
            ws.Options.SetRequestHeader("Authorization", $"Bearer {token}");
        await ws.ConnectAsync(new Uri(url), cancellationToken);

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(3000);
        OneBotBaseEvent? first = await ReceiveEventAsync(deadline.Token);
        if (first is not OneBotMetaEvent { MetaEventType: OneBotMetaType.Lifecycle, SubType: "connect", SelfId: > 0 })
            throw new ProtocolViolationException("[OneBotClient] 握手失败：无法识别首个报文。");

        if (first is OneBotMetaEvent { Status.IsUnavailable: true })
            throw new InvalidOperationException("OneBot 账号离线或收发链路异常。");

        BotId = first.SelfId;
        ConnectionStatusChanged?.Invoke(true);
        receiveTask = ReceiveLoopAsync();
    }

    public ValueTask DisposeAsync() => DisconnectAsync();

    public Task SendPrivateMessage(long userId, string message) =>
        SendAsync("send_private_msg", userId, new { user_id = userId, message });

    public Task SendGroupMessage(long groupId, string message) =>
        SendAsync("send_group_msg", groupId, new { group_id = groupId, message });

    public Task UploadPrivateFile(long userId, string filePath, string name) =>
        SendAsync("upload_private_file", userId, new UploadFileParams { UserId = userId, File = filePath, Name = name });

    public Task UploadGroupFile(long groupId, string filePath, string name) =>
        SendAsync("upload_group_file", groupId, new UploadFileParams { GroupId = groupId, File = filePath, Name = name });

    public async Task SendActionAsync(string action, object? @params = null, string? echo = null)
    {
        OneBotAction payload = new() { Action = action, Params = @params, Echo = echo };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload);
        await sendLock.WaitAsync();
        try
        {
            await ws.SendAsync(new ArraySegment<byte>(json), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        finally
        {
            sendLock.Release();
        }
    }

    public async Task<T?> CallActionAsync<T>(string action, object? @params = null)
    {
        string echo = Guid.NewGuid().ToString();
        TaskCompletionSource<JsonElement> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingActions[echo] = completion;
        JsonElement result;
        try
        {
            await SendActionAsync(action, @params, echo);
            result = await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            pendingActions.TryRemove(echo, out _);
        }
        OneBotResponse<T> response = result.Deserialize<OneBotResponse<T>>()!;
        if (response.Status == "failed" || response.RetCode is not (0 or 1))
            throw new OneBotActionException(action, response.RetCode, response.Wording ?? response.Message);
        return response.Data;
    }


    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    string url = url;
    string token = token;
    readonly SemaphoreSlim sendLock = new(1, 1);
    readonly byte[] buffer = new byte[1024 * 64];
    readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> pendingActions = new();
    ClientWebSocket ws = new();
    Task receiveTask = Task.CompletedTask;

    async Task SendAsync(string action, long targetId, object parameters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetId);
        try
        {
            await CallActionAsync<object>(action, parameters);
        }
        catch (Exception error) when (error is TimeoutException or WebSocketException)
        {
            ws.Abort();
            throw;
        }
    }

    async ValueTask DisconnectAsync()
    {
        ws.Dispose();
        await receiveTask;
    }

    async Task ReceiveLoopAsync()
    {
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                OneBotBaseEvent? ev = await ReceiveEventAsync();
                if (ev is OneBotMetaEvent { Status.IsUnavailable: true } or
                    OneBotMetaEvent { MetaEventType: OneBotMetaType.Lifecycle, SubType: "disable" } or
                    OneBotNoticeEvent { NoticeType: "bot_status", SubType: "offline" })
                    break;
                if (ev != null)
                    AlifeUtility.SafeInvoke(() => EventReceived?.Invoke(ev));
            }
        }
        catch (Exception error)
        {
            if (ws.State != WebSocketState.Aborted && ws.State != WebSocketState.Closed)
                AlifeLog.LogError(error);
        }
        finally
        {
            BotId = 0;
            foreach (TaskCompletionSource<JsonElement> pending in pendingActions.Values)
                pending.TrySetCanceled();
            AlifeUtility.SafeInvoke(() => ConnectionStatusChanged?.Invoke(false));
        }
    }

    async Task<OneBotBaseEvent?> ReceiveEventAsync(CancellationToken ct = default)
    {
        using MemoryStream ms = new();
        WebSocketReceiveResult result;
        do
        {
            result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        string json = Encoding.UTF8.GetString(ms.ToArray());

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);

            // 如果包含 echo，说明是 API 的响应
            if (doc.RootElement.TryGetProperty("echo", out JsonElement echoElem))
            {
                string echo = echoElem.GetString() ?? "";
                if (pendingActions.TryRemove(echo, out TaskCompletionSource<JsonElement>? tcs))
                {
                    tcs.TrySetResult(doc.RootElement.Clone());
                }

                return null;
            }

            string? type = doc.RootElement.TryGetProperty("post_type", out JsonElement typeElem) ? typeElem.GetString() : "";
            string? subType = doc.RootElement.TryGetProperty("sub_type", out JsonElement subtypeElem) ? subtypeElem.GetString() : "";
            OneBotBaseEvent? ev = type switch
            {
                "message" => doc.RootElement.Deserialize<OneBotMessageEvent>(JsonOptions),
                "message_sent" => doc.RootElement.Deserialize<OneBotMessageSentEvent>(JsonOptions),
                "meta_event" => doc.RootElement.Deserialize<OneBotMetaEvent>(JsonOptions),
                "notice" => subType switch
                {
                    "poke" => doc.RootElement.Deserialize<OneBotPokeEvent>(JsonOptions),
                    _ => doc.RootElement.Deserialize<OneBotNoticeEvent>(JsonOptions)
                },
                "request" => doc.RootElement.Deserialize<OneBotRequestEvent>(JsonOptions),
                _ => null
            };
            if (ev != null) ev.RawJson = json;
            return ev;
        }
        catch (Exception ex)
        {
            AlifeLog.LogError(ex);
            return null;
        }
    }
}

sealed class OneBotActionException(string action, int code, string reason)
    : Exception($"OneBot {action} 调用失败（{code}）：{reason}");
