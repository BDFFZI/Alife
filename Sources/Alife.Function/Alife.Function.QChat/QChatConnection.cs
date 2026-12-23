using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Alife.Function.QChat;

sealed class QChatConnection(ILogger logger, CancellationToken lifetime, string apiUrl = "https://api.bot.qq.com/") : IAsyncDisposable
{
    public Session? Current => active is { Client.IsConnected: true } session ? session : null;
    public IOneBotClient? Active => Current?.Client;

    public void Update(QChatServiceConfig config)
    {
        if (attempt.IsCompleted == false || lifetime.IsCancellationRequested)
            return;

        bool lostPrimary = active is { Client.IsConnected: false } && onBackup == false;
        bool retry = config.AutoReconnectSeconds > 0 && (Active == null || onBackup) &&
                     (DateTime.UtcNow - lastAttempt).TotalSeconds >= config.AutoReconnectSeconds;
        if (lostPrimary || retry)
            _ = StartAsync(config, false);
    }

    public Task ReconnectAsync(QChatServiceConfig config) => StartAsync(config, true);

    public async ValueTask DisposeAsync()
    {
        Task pending;
        lock (gate)
            pending = attempt;
        await pending;
        if (active != null)
            await active.DisposeAsync();
        active = null;
        http.Dispose();
    }

    readonly Lock gate = new();
    readonly HttpClient http = new() { BaseAddress = new Uri(apiUrl) };
    readonly ConcurrentDictionary<(OneBotMessageType, long), OfficialBotBackend.Reply> officialReplies = new();
    volatile Session? active;
    volatile Task attempt = Task.CompletedTask;
    bool onBackup;
    DateTime lastAttempt;

    Task StartAsync(QChatServiceConfig config, bool manual)
    {
        lock (gate)
        {
            if (attempt.IsCompleted && lifetime.IsCancellationRequested == false)
                attempt = ConnectAsync(config, manual);
            return attempt;
        }
    }

    async Task ConnectAsync(QChatServiceConfig config, bool manual)
    {
        bool hasBackup = string.IsNullOrWhiteSpace(config.OfficialAppId) == false &&
                         string.IsNullOrWhiteSpace(config.OfficialAppSecret) == false;
        bool lostPrimary = manual == false && active is { Client.IsConnected: false } && onBackup == false;
        try
        {
            if (active != null && (manual || active.Client.IsConnected == false))
            {
                Session previous = active;
                active = null;
                await previous.DisposeAsync();
            }

            // 已确认主连接掉线，直接进入备用。定时探测期间保留现有备用连接。
            if (lostPrimary == false)
            {
                OneBotClient primary = new(config.Url, config.Token) { OwnerId = config.OwnerId };
                if (await TryConnectAsync(primary, false, config.BotId))
                    return;
            }

            if (hasBackup && Active == null && lifetime.IsCancellationRequested == false)
                await TryConnectAsync(new OfficialBotBackend(config, http, logger, officialReplies), true);
        }
        finally
        {
            lastAttempt = DateTime.UtcNow;
        }
    }

    async Task<bool> TryConnectAsync(IOneBotClient backend, bool backup, long expectedBotId = 0)
    {
        Session session = new(backend);
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await backend.ConnectAsync(deadline.Token);
            if (expectedBotId != 0 && expectedBotId != backend.BotId)
                throw new InvalidOperationException("OneBot 已登录的账号与配置的机器人 QQ 号不一致。");
            if (Active != null && backend is IOneBotApi api)
            {
                OneBotStatus? status = await api.CallActionAsync<OneBotStatus>("get_status").WaitAsync(deadline.Token);
                if (status?.Online != true || status.IsUnavailable)
                    throw new InvalidOperationException("OneBot 账号离线或收发链路异常。");
            }
            deadline.Token.ThrowIfCancellationRequested();
            if (backend.IsConnected == false)
                throw new InvalidOperationException("QQ 连接在握手后断开");
        }
        catch (Exception error)
        {
            await session.DisposeAsync();
            if (Active == null && lifetime.IsCancellationRequested == false)
                logger.LogWarning(error, "{Backend} 连接失败", backend.Name);
            return false;
        }

        Session? previous = active;
        onBackup = backup;
        active = session;
        session.Start(logger);
        if (previous != null)
            await previous.DisposeAsync();
        return true;
    }

    // 握手期间先缓存事件，只有选中的连接才解析。引用与文件查询需要同一条 WebSocket 继续接收回包。
    public sealed class Session : IAsyncDisposable
    {
        public IOneBotClient Client { get; }
        public ConcurrentQueue<(OneBotBasicMessageEvent Event, string Content, bool Mentioned)> Messages { get; } = new();

        public Session(IOneBotClient client)
        {
            Client = client;
            client.EventReceived += OnEventReceived;
        }

        public void Start(ILogger logger) => processing = ProcessAsync(logger);

        public async ValueTask DisposeAsync()
        {
            Client.EventReceived -= OnEventReceived;
            incoming.Writer.TryComplete();
            await Client.DisposeAsync();
            await processing;
        }

        readonly Channel<OneBotBasicMessageEvent> incoming = Channel.CreateUnbounded<OneBotBasicMessageEvent>();
        Task processing = Task.CompletedTask;

        void OnEventReceived(OneBotBaseEvent received)
        {
            if (received is OneBotMessageSentEvent || received is not OneBotBasicMessageEvent message || message.UserId == Client.BotId)
                return;
            if (message is OneBotPokeEvent poke && poke.SenderId == Client.BotId)
                return;
            if (message is OneBotMessageEvent or OneBotPokeEvent)
                incoming.Writer.TryWrite(message);
        }

        async Task ProcessAsync(ILogger logger)
        {
            await foreach (OneBotBasicMessageEvent message in incoming.Reader.ReadAllAsync())
            {
                if (Client.IsConnected == false)
                    break;
                if (message is OneBotPokeEvent poke)
                {
                    Messages.Enqueue((poke, $"戳了戳 {poke.TargetId}", poke.TargetId == Client.BotId));
                    continue;
                }
                try
                {
                    (string content, bool mentioned) = await ((OneBotMessageEvent)message).ReadAsync(Client);
                    Messages.Enqueue((message, content, mentioned));
                }
                catch (Exception error)
                {
                    logger.LogError(error, "解析 OneBot 消息失败");
                }
            }
        }
    }
}
