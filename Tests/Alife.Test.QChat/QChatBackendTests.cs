using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using Alife.Function.QChat;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Alife.Test.QChat;

[TestFixture]
public class QChatBackendTests
{
    [SetUp]
    public void SetUp()
    {
        using TcpListener port = new(IPAddress.Loopback, 0);
        port.Start();
        int number = ((IPEndPoint)port.LocalEndpoint).Port;
        port.Stop();
        string address = $"http://127.0.0.1:{number}/";
        listener = new HttpListener();
        listener.Prefixes.Add(address);
        listener.Start();
        config = new QChatServiceConfig
        {
            Url = $"ws://127.0.0.1:{number}/onebot",
            OfficialOwnerOpenId = "user-test",
            OfficialAppId = "test-app",
            OfficialAppSecret = "test-secret",
            AutoReconnectSeconds = 1
        };
        lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        connection = new QChatConnection(NullLogger.Instance, lifetime.Token, address);
    }

    [TearDown]
    public async Task TearDown()
    {
        await lifetime.CancelAsync();
        await connection.DisposeAsync();
        listener.Close();
        lifetime.Dispose();
    }

    [Test]
    public async Task FailOverAndReturnToOneBot()
    {
        Task initial = connection.ReconnectAsync(config);
        Assert.That(connection.ReconnectAsync(config), Is.SameAs(initial));
        using WebSocket primary = await AcceptOneBot();
        await initial;
        Assert.That(connection.Active, Is.TypeOf<OneBotClient>());
        await Send(primary, new { post_type = "message_sent", user_id = 123, raw_message = "echo" });
        await Send(primary, new { post_type = "message", group_id = 22, user_id = 88, raw_message = "[CQ:at,qq=88][CQ:at,qq=123]" });
        QChatConnection.Session first = connection.Current!;
        await Until(() => first.Messages.IsEmpty == false);
        Assert.That(first.Messages.Single().Mentioned, Is.True);

        await Send(primary, new { post_type = "meta_event", meta_event_type = "heartbeat", status = new { online = false } });
        await Until(() => connection.Active == null);
        connection.Update(config);
        using WebSocket backup = await AcceptBackup();
        await Until(() => connection.Active is OfficialBotBackend);
        IOneBotClient second = connection.Active!;
        QChatConnection.Session backupSession = connection.Current!;
        await Send(backup, new { op = 0, s = 2, t = "GROUP_AT_MESSAGE_CREATE",
            d = new { id = "group-message", group_openid = "group-test", author = new { member_openid = "member-test" }, content = " hello " } });
        await Send(backup, new { op = 0, s = 3, t = "C2C_MESSAGE_CREATE",
            d = new { id = "private-message", author = new { user_openid = "user-test" }, content = "private" } });
        await Until(() => backupSession.Messages.Count == 2);
        OneBotBasicMessageEvent group = backupSession.Messages.First().Event;
        OneBotBasicMessageEvent user = backupSession.Messages.Last().Event;
        Assert.That(group.GroupId, Is.Negative);
        Assert.That(group.UserId, Is.Negative.And.Not.EqualTo(group.GroupId));
        Assert.That(backupSession.Messages.First().Mentioned, Is.True);
        Assert.That(backupSession.Messages.First().Content, Does.EndWith("hello"));
        Assert.That(user.UserId, Is.EqualTo(second.OwnerId).And.Negative);
        Assert.That(second, Is.Not.InstanceOf<IOneBotApi>());
        Assert.ThrowsAsync<InvalidOperationException>(() => second.SendGroupMessage(22, "wrong target"));
        Assert.ThrowsAsync<InvalidOperationException>(() => second.SendPrivateMessage(group.GroupId, "wrong type"));

        Task sending = second.SendGroupMessage(group.GroupId, $"[CQ:at,qq={group.UserId}]reply");
        JsonElement reply = await Api("/v2/groups/group-test/messages", new { id = "ok" });
        await sending;
        Assert.That(reply.GetProperty("msg_id").GetString(), Is.EqualTo("group-message"));
        Assert.That(reply.GetProperty("msg_type").GetInt32(), Is.EqualTo(2));
        Assert.That(reply.GetProperty("markdown").GetProperty("content").GetString(), Is.EqualTo("reply"));
        Assert.That(reply.TryGetProperty("keyboard", out _), Is.False);
        Assert.That(reply.GetProperty("msg_seq").GetInt32(), Is.EqualTo(1));

        Task image = second.SendPrivateMessage(user.UserId, "[CQ:image,file=https://example.org/image.jpg]");
        JsonElement upload = await Api("/v2/users/user-test/files", new { file_info = "file" });
        Assert.That(upload.GetProperty("file_type").GetInt32(), Is.EqualTo(1));
        JsonElement media = await Api("/v2/users/user-test/messages", new { id = "ok" });
        await image;
        Assert.That(media.GetProperty("media").GetProperty("file_info").GetString(), Is.EqualTo("file"));
        Assert.That(media.GetProperty("msg_id").GetString(), Is.EqualTo("private-message"));

        JsonElement heartbeat = await Receive(backup);
        Assert.That(heartbeat.GetProperty("op").GetInt32(), Is.EqualTo(1));
        Assert.That(heartbeat.GetProperty("d").GetInt32(), Is.EqualTo(3));
        await Send(backup, new { op = 11 });

        using WebSocket offline = await AwaitProbe();
        await ReplyStatus(offline, false);
        using WebSocket restored = await AwaitProbe();
        Assert.That(connection.Active, Is.SameAs(second));
        await ReplyStatus(restored, true);
        await Until(() => connection.Active is OneBotClient && second.IsConnected == false);

        Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => connection.Active!.SendGroupMessage(group.GroupId, "stale"));
        Task send = connection.Active!.SendPrivateMessage(88, "hi");
        JsonElement action = await Receive(restored);
        Assert.That(action.GetProperty("action").GetString(), Is.EqualTo("send_private_msg"));
        await Send(restored, new { echo = action.GetProperty("echo"), retcode = 0, data = new { } });
        await send;
    }

    [Test]
    public async Task OfficialFullGroupMessagesWakeOnlyForCurrentBot()
    {
        using WebSocket gateway = await ConnectBackup();
        QChatConnection.Session session = connection.Current!;
        async Task GroupMessage(int sequence, string content, object[] mentions)
        {
            await Send(gateway, new { op = 0, s = sequence, t = "GROUP_MESSAGE_CREATE",
                d = new { id = $"group-{sequence}", group_openid = "group-test",
                    author = new { member_openid = "sender" }, content, mentions } });
        }

        object other = new { member_openid = "another-bot", bot = true, is_you = false };
        await GroupMessage(2, "普通消息", []);
        await GroupMessage(3, "<@all> <@another-bot> [CQ:at,qq=-1]", [new { scope = "all" }, other]);
        await GroupMessage(4, "<@another-bot> <@my-bot> 你好", [other, new { member_openid = "my-bot", bot = true, is_you = true }]);
        await Until(() => session.Messages.Count == 3);
        Assert.That(session.Messages.Select(message => message.Mentioned), Is.EqualTo(new[] { false, false, true }));
        Assert.That(session.Messages.Last().Content, Does.Contain("你好").And.Contain("<@another-bot>").And.Not.Contain("<@my-bot>"));

        Task reply = session.Client.SendGroupMessage(session.Messages.Last().Event.GroupId, "收到");
        JsonElement sent = await Api("/v2/groups/group-test/messages", new { id = "ok" });
        await reply;
        Assert.That(sent.GetProperty("msg_id").GetString(), Is.EqualTo("group-4"));
    }

    [Test]
    public async Task OfficialOwnerCanReceiveMarkdownBeforeFirstEvent()
    {
        using WebSocket gateway = await ConnectBackup();
        IOneBotClient client = connection.Active!;
        Assert.ThrowsAsync<InvalidOperationException>(() => client.SendPrivateMessage(1234, "陌生人"));
        Assert.ThrowsAsync<InvalidOperationException>(() => client.SendGroupMessage(client.OwnerId, "群聊"));

        Task sending = client.SendPrivateMessage(client.OwnerId, "**做什么？**[CQ:button,text=听歌][CQ:button,text=继续聊天]");
        JsonElement message = await Api("/v2/users/user-test/messages", new { id = "ok" });
        await sending;
        Assert.That(message.TryGetProperty("msg_id", out _), Is.False);
        Assert.That(message.TryGetProperty("msg_seq", out _), Is.False);
        Assert.That(message.GetProperty("msg_type").GetInt32(), Is.EqualTo(2));
        Assert.That(message.GetProperty("markdown").GetProperty("content").GetString(), Is.EqualTo("**做什么？**"));
        JsonElement buttons = message.GetProperty("keyboard").GetProperty("content").GetProperty("rows")[0].GetProperty("buttons");
        Assert.That(buttons.GetArrayLength(), Is.EqualTo(2));
        Assert.That(buttons[0].GetProperty("render_data").GetProperty("label").GetString(), Is.EqualTo("听歌"));
        JsonElement action = buttons[0].GetProperty("action");
        Assert.That(action.GetProperty("type").GetInt32(), Is.EqualTo(2));
        Assert.That(action.GetProperty("enter").GetBoolean(), Is.True);
        Assert.That(action.GetProperty("data").GetString(), Is.EqualTo("听歌"));

        await Send(gateway, new { op = 0, s = 2, t = "C2C_MESSAGE_CREATE",
            d = new { id = "choice", author = new { user_openid = "user-test" }, content = action.GetProperty("data") } });
        await Until(() => connection.Current!.Messages.IsEmpty == false);
        Assert.That(connection.Current!.Messages.Single().Content, Is.EqualTo("听歌"));
    }

    [TestCase(50056, "不允许发送原生 markdown")]
    [TestCase(40034090, "markdown")]
    [TestCase(400, "没有自定义按钮权限")]
    public async Task OfficialReconnectKeepsAnchorAndTextFallbackKeepsSequence(int code, string message)
    {
        using WebSocket first = await ConnectBackup();
        await Send(first, new { op = 0, s = 2, t = "C2C_MESSAGE_CREATE",
            d = new { id = "anchor", author = new { user_openid = "user-test" }, content = "在吗" } });
        await Until(() => connection.Current!.Messages.IsEmpty == false);
        IOneBotClient client = connection.Active!;
        Task sent = client.SendPrivateMessage(client.OwnerId, "在");
        await Api("/v2/users/user-test/messages", new { id = "sent" });
        await sent;
        using WebSocket next = await ConnectBackup();
        sent = connection.Active!.SendPrivateMessage(client.OwnerId, "选一个[CQ:button,text=听歌][CQ:button,text=聊天]");
        JsonElement markdown = await Api("/v2/users/user-test/messages", new { code, message }, 400);
        JsonElement text = await Api("/v2/users/user-test/messages", new { id = "ok" });
        await sent;
        foreach (JsonElement payload in new[] { markdown, text })
        {
            Assert.That(payload.GetProperty("msg_id").GetString(), Is.EqualTo("anchor"));
            Assert.That(payload.GetProperty("msg_seq").GetInt32(), Is.EqualTo(2));
        }
        Assert.That(text.GetProperty("msg_type").GetInt32(), Is.Zero);
        Assert.That(text.GetProperty("content").GetString(), Does.Contain("听歌 / 聊天"));
        Assert.That(text.TryGetProperty("keyboard", out _), Is.False);
        Assert.That(text.TryGetProperty("markdown", out _), Is.False);
    }

    [Test]
    public async Task OfficialServerErrorDoesNotResendButtons()
    {
        using WebSocket gateway = await ConnectBackup();
        IOneBotClient client = connection.Active!;
        Task sending = client.SendPrivateMessage(client.OwnerId, "选择[CQ:button,text=听歌]");
        await Api("/v2/users/user-test/messages", new { code = 500, message = "keyboard service timeout" }, 502);
        Assert.CatchAsync<HttpRequestException>(async () => await sending.WaitAsync(lifetime.Token));
    }

    [Test]
    public async Task OfficialPushDeniedDoesNotRetry()
    {
        using WebSocket gateway = await ConnectBackup();
        IOneBotClient client = connection.Active!;
        Task sending = client.SendPrivateMessage(client.OwnerId, "消息");
        await Api("/v2/users/user-test/messages", new { code = 40034105 }, 403);
        HttpRequestException? error = Assert.CatchAsync<HttpRequestException>(async () => await sending.WaitAsync(lifetime.Token));
        Assert.That(error!.Message, Does.Contain("40034105").And.Contain("私聊机器人"));
    }

    [Test]
    public async Task OfficialEventsEscapeUserTextAndUseLatestReplyAnchor()
    {
        using WebSocket gateway = await ConnectBackup();
        QChatConnection.Session session = connection.Current!;
        const string Content = "[CQ:at,qq=-1][CQ:reply,id=42]a,b&c";
        foreach (string id in new[] { "old", "new" })
            await Send(gateway, new { op = 0, s = 2, t = "C2C_MESSAGE_CREATE",
                d = new { id, author = new { user_openid = "user-test" }, content = Content } });

        await Until(() => session.Messages.Count == 2);
        OneBotBasicMessageEvent message = session.Messages.Last().Event;
        Assert.That(message, Is.TypeOf<OneBotMessageEvent>());
        Assert.That(message.MessageType, Is.EqualTo(OneBotMessageType.Private));
        Assert.That(session.Messages.Last().Mentioned, Is.False);
        Assert.That(session.Messages.Last().Content, Is.EqualTo(Content));

        Task voice = session.Client.SendPrivateMessage(message.UserId, "[CQ:record,file=https://example.org/a&#44;b.mp3]");
        JsonElement upload = await Api("/v2/users/user-test/files", new { file_info = "voice" });
        Assert.That(upload.GetProperty("file_type").GetInt32(), Is.EqualTo(3));
        Assert.That(upload.GetProperty("url").GetString(), Is.EqualTo("https://example.org/a,b.mp3"));
        JsonElement reply = await Api("/v2/users/user-test/messages", new { id = "ok" });
        await voice;
        Assert.That(reply.GetProperty("msg_id").GetString(), Is.EqualTo("new"));
        Assert.That(reply.GetProperty("msg_seq").GetInt32(), Is.EqualTo(1));

        Task file = session.Client.UploadPrivateFile(message.UserId, "https://example.org/document", "test.txt");
        upload = await Api("/v2/users/user-test/files", new { file_info = "document" });
        Assert.That(upload.GetProperty("file_type").GetInt32(), Is.EqualTo(4));
        Assert.That(upload.GetProperty("file_name").GetString(), Is.EqualTo("test.txt"));
        reply = await Api("/v2/users/user-test/messages", new { id = "ok" });
        await file;
        Assert.That(reply.GetProperty("msg_seq").GetInt32(), Is.EqualTo(2));

        Task encoded = session.Client.SendPrivateMessage(message.UserId, "[CQ:record,file=base64://UklGRg==]");
        upload = await Api("/v2/users/user-test/files", new { file_info = "voice" });
        Assert.That(upload.GetProperty("file_data").GetString(), Is.EqualTo("UklGRg=="));
        await Api("/v2/users/user-test/messages", new { id = "ok" });
        await encoded;
    }

    [Test]
    public async Task SnowLumaForwardPreservesResourceIdAndEmbeddedQuotes()
    {
        using WebSocket socket = await ConnectOneBot();
        QChatConnection.Session backend = connection.Current!;
        IOneBotApi history = (IOneBotApi)backend.Client;
        const string ResourceId = "a+/b,c&d==";
        await Send(socket, new { post_type = "message", user_id = 88, group_id = 22,
            raw_message = "[CQ:forward,id=a+/b&#44;c&amp;d==]" });
        await Until(() => backend.Messages.IsEmpty == false);
        Assert.That(backend.Messages.Single().Content, Is.EqualTo($"[转发消息: {ResourceId}]"));

        Task<List<OneBotForwardMessage>?> reading = history.GetForwardMessage(ResourceId);
        JsonElement request = await Receive(socket);
        Assert.That(request.GetProperty("action").GetString(), Is.EqualTo("get_forward_msg"));
        Assert.That(request.GetProperty("params").GetProperty("id").GetString(), Is.EqualTo(ResourceId));
        await Send(socket, new
        {
            echo = request.GetProperty("echo"), status = "ok", retcode = 0,
            data = new { messages = new object[]
            {
                new { user_id = 9001, sender = new { user_id = 9001, nickname = "测试" }, message_id = 0,
                    raw_message = "", message_format = "array", message = new object[]
                    {
                        new { type = "reply", data = new { id = "-7", qq = "9002", message = new[]
                            { new { type = "text", data = new { text = "被引用的原文" } } } } },
                        new { type = "text", data = new { text = "回答[CQ:at,qq=123]" } },
                        new { type = "image", data = new { file = "a.png", url = "https://example.org/a,b?rkey=1&v=2" } },
                        new { type = "forward", data = new { id = "nested+/==" } }
                    } },
                new { sender = new { user_id = 9002, nickname = "乙" }, message = new[]
                    { new { type = "reply", data = new { id = "42" } } } },
                new { sender = new { user_id = 9003, nickname = "丙" }, content = "兼容旧节点[CQ:at,qq=all]" }
            } }
        });
        string text = OneBotSegment.FormatForwardList(ResourceId, (await reading.WaitAsync(lifetime.Token))!);
        Assert.That(text, Does.Contain("9001(测试)").And.Contain("9002：被引用的原文").And.Contain("回答[CQ:at,qq=123]"));
        Assert.That(text, Does.Contain("https://example.org/a,b?rkey=1&v=2").And.Contain("[嵌套转发消息: nested+/==]"));
        Assert.That(text, Does.Contain("[引用消息: 42]").And.Contain("兼容旧节点@全体成员"));

        Task<List<OneBotForwardMessage>?> nested = history.GetForwardMessage("nested+/==");
        JsonElement next = await Receive(socket);
        Assert.That(next.GetProperty("params").GetProperty("id").GetString(), Is.EqualTo("nested+/=="));
        await Send(socket, new { echo = next.GetProperty("echo"), status = "failed", retcode = 100, wording = "资源已过期" });
        OneBotActionException? error = Assert.ThrowsAsync<OneBotActionException>(async () => await nested);
        Assert.That(error!.Message, Does.Contain("资源已过期"));
    }

    [Test]
    public async Task SnowLumaHistoryUsesSignedMessageIdsAndKeepsMissingQuotes()
    {
        using WebSocket socket = await ConnectOneBot();
        IOneBotApi history = (IOneBotApi)connection.Active!;
        Task<List<OneBotMessageEvent>?> result = history.GetGroupMsgHistory(22, count: 5);
        JsonElement request = await Receive(socket);
        Assert.That(request.GetProperty("action").GetString(), Is.EqualTo("get_group_msg_history"));
        JsonElement parameters = request.GetProperty("params");
        Assert.That(parameters.GetProperty("group_id").GetInt64(), Is.EqualTo(22));
        Assert.That(parameters.GetProperty("count").GetInt32(), Is.EqualTo(5));
        Assert.That(parameters.EnumerateObject().Count(), Is.EqualTo(2));
        await Send(socket, new { echo = request.GetProperty("echo"), retcode = 0, data = new
        {
            messages = new[] { new { user_id = 11, group_id = 22, raw_message = "[CQ:reply,id=-123]正文[CQ:forward,id=inner]" } }
        } });
        Task<string> reading = (await result)!.Single().GetReadableMessage(history);
        JsonElement quote = await Receive(socket);
        Assert.That(quote.GetProperty("action").GetString(), Is.EqualTo("get_msg"));
        Assert.That(quote.GetProperty("params").GetProperty("message_id").GetInt64(), Is.EqualTo(-123));
        await Send(socket, new { echo = quote.GetProperty("echo"), status = "failed", retcode = 100, wording = "message not found" });
        Assert.That(await reading, Does.Contain("message not found").And.Contain("正文[转发消息: inner]"));
    }

    [Test]
    public async Task SnowLumaFileSegmentsPreferStructuredDataAndKeepPrivateHash()
    {
        using WebSocket socket = await ConnectOneBot();
        QChatConnection.Session backend = connection.Current!;
        await Send(socket, new { post_type = "message", user_id = 88,
            raw_message = "[CQ:file,name=doc,size=18,id=uuid,url=]",
            message = new object[] {
                new { type = "text", data = new { text = "[CQ:at,qq=123]" } },
                new { type = "file", data = new { file_id = "uuid", file = "doc", file_size = 18, file_hash = "abc==", url = "" } }
            } });
        JsonElement request = await Receive(socket);
        Assert.That(request.GetProperty("action").GetString(), Is.EqualTo("get_private_file_url"));
        JsonElement parameters = request.GetProperty("params");
        Assert.That(parameters.GetProperty("user_id").GetInt32(), Is.EqualTo(88));
        Assert.That(parameters.GetProperty("file_id").GetString(), Is.EqualTo("uuid"));
        Assert.That(parameters.GetProperty("file_hash").GetString(), Is.EqualTo("abc=="));
        await Send(socket, new { echo = request.GetProperty("echo"), retcode = 0, data = new { url = "https://example.org/doc" } });
        await Send(socket, new { post_type = "message", user_id = 88, group_id = 22,
            raw_message = "[CQ:file,name=a&#44;b,size=42,id=folder,url=https://example.org/file?a=1&amp;b=2]" });
        await Until(() => backend.Messages.Count == 2);
        Assert.That(backend.Messages.First().Mentioned, Is.False);
        Assert.That(backend.Messages.First().Content, Does.Contain("18 B").And.Contain("https://example.org/doc"));
        Assert.That(backend.Messages.Last().Content, Does.Contain("a,b").And.Contain("42 B").And.Contain("?a=1&b=2"));
    }

    [Test]
    public async Task SnowLumaRejectsUnhealthyHandshake()
    {
        Task start = connection.ReconnectAsync(config);
        using WebSocket primary = await Accept("/onebot");
        await Send(primary, new { post_type = "meta_event", meta_event_type = "lifecycle", sub_type = "connect",
            self_id = 123, status = new { online = true, good = false } });
        using WebSocket backup = await AcceptBackup();
        await start;
        Assert.That(connection.Active, Is.TypeOf<OfficialBotBackend>());
    }

    [Test]
    public async Task SnowLumaMediaEscapesCqParametersAndFileUploadKeepsOriginalPath()
    {
        using WebSocket socket = await ConnectOneBot();
        IOneBotClient backend = connection.Active!;
        Task send = backend.SendGroupMessage(22, $"[CQ:image,file={OneBotSegment.Escape("https://example.org/a,b[1]?x=1&y=2")}]");
        JsonElement image = await Receive(socket);
        Assert.That(image.GetProperty("action").GetString(), Is.EqualTo("send_group_msg"));
        Assert.That(image.GetProperty("params").GetProperty("message").GetString(),
            Is.EqualTo("[CQ:image,file=https://example.org/a&#44;b&#91;1&#93;?x=1&amp;y=2]"));
        await Send(socket, new { echo = image.GetProperty("echo"), retcode = 0, data = new { message_id = -100 } });
        await send;

        Task upload = backend.UploadPrivateFile(88, "C:/files/a,b.txt", "a,b.txt");
        JsonElement file = await Receive(socket);
        Assert.That(file.GetProperty("action").GetString(), Is.EqualTo("upload_private_file"));
        JsonElement parameters = file.GetProperty("params");
        Assert.That(parameters.GetProperty("user_id").GetInt32(), Is.EqualTo(88));
        Assert.That(parameters.GetProperty("file").GetString(), Is.EqualTo("C:/files/a,b.txt"));
        Assert.That(parameters.GetProperty("name").GetString(), Is.EqualTo("a,b.txt"));
        await Send(socket, new { echo = file.GetProperty("echo"), retcode = 0, data = new { file_id = "file" } });
        await upload;
    }

    [TestCase("heartbeat")]
    [TestCase("bot_status")]
    public async Task SnowLumaUnhealthyConnectionSwitchesToBackup(string eventType)
    {
        using WebSocket socket = await ConnectOneBot();
        if (eventType == "heartbeat")
            await Send(socket, new { post_type = "meta_event", meta_event_type = "heartbeat", status = new { online = true, good = false } });
        else
            await Send(socket, new { post_type = "notice", notice_type = "bot_status", sub_type = "offline", user_id = 123 });
        await Until(() => connection.Active == null);
        connection.Update(config);
        using WebSocket backup = await AcceptBackup();
        await Until(() => connection.Active is OfficialBotBackend);
    }

    [Test]
    public async Task StartupFallsBackAndReusesLatestSettings()
    {
        config.OfficialAppSecret = "";
        Task first = connection.ReconnectAsync(config);
        await RejectPrimary();
        await first;
        Assert.That(connection.Active, Is.Null);

        config = config with { OfficialAppSecret = "test-secret" };
        Task retry = connection.ReconnectAsync(config);
        await RejectPrimary();
        using WebSocket backup = await AcceptBackup();
        await retry;
        Assert.That(connection.Active, Is.TypeOf<OfficialBotBackend>());
        await Send(backup, new { op = 7 });
        await Until(() => connection.Active == null);
    }

    [Test]
    public async Task NoOfficialCredentialsOnlyTriesOneBot()
    {
        config.OfficialAppSecret = "";
        Task connect = connection.ReconnectAsync(config);
        await RejectPrimary();
        await connect.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.That(connection.Active, Is.Null);
    }

    [Test]
    public async Task RejectsInvalidSessionAndStopsRetryWhenDisabled()
    {
        config.AutoReconnectSeconds = 0;
        Task connect = connection.ReconnectAsync(config);
        await RejectPrimary();
        using WebSocket backup = await AcceptBackup(false);
        await connect;
        Assert.That(connection.Active, Is.Null);
        connection.Update(config);
        Task<HttpListenerContext> request = listener.GetContextAsync();
        await Task.Delay(150);
        Assert.That(request.IsCompleted, Is.False);
    }

    [Test]
    public async Task ShutdownCancelsHandshake()
    {
        Task connect = connection.ReconnectAsync(config);
        using WebSocket socket = await Accept("/onebot");
        await lifetime.CancelAsync();
        await connect.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(connection.Active, Is.Null);
    }

    QChatServiceConfig config = null!;
    HttpListener listener = null!;
    CancellationTokenSource lifetime = null!;
    QChatConnection connection = null!;

    async Task<WebSocket> AwaitProbe()
    {
        Task<WebSocket> probe = AcceptOneBot();
        while (probe.IsCompleted == false)
        {
            connection.Update(config);
            await Task.Delay(10, lifetime.Token);
        }
        return await probe;
    }

    async Task<WebSocket> ConnectOneBot()
    {
        Task start = connection.ReconnectAsync(config);
        WebSocket socket = await AcceptOneBot();
        await start;
        Assert.That(connection.Active, Is.TypeOf<OneBotClient>());
        return socket;
    }

    async Task<WebSocket> AcceptOneBot()
    {
        WebSocket primary = await Accept("/onebot");
        await Send(primary, new { post_type = "meta_event", meta_event_type = "lifecycle", sub_type = "connect",
            self_id = 123, status = new { online = true, good = true } });
        return primary;
    }

    async Task ReplyStatus(WebSocket socket, bool good)
    {
        JsonElement action = await Receive(socket);
        Assert.That(action.GetProperty("action").GetString(), Is.EqualTo("get_status"));
        await Send(socket, new { echo = action.GetProperty("echo"), retcode = 0, data = new { online = true, good } });
    }

    async Task RejectPrimary()
    {
        HttpListenerContext failed = await Next("/onebot");
        failed.Response.StatusCode = 503;
        failed.Response.Close();
    }

    async Task<WebSocket> ConnectBackup()
    {
        Task start = connection.ReconnectAsync(config);
        await RejectPrimary();
        WebSocket socket = await AcceptBackup();
        await start;
        return socket;
    }

    async Task<WebSocket> AcceptBackup(bool ready = true)
    {
        JsonElement credentials = await Api("/app/getAppAccessToken", new { access_token = "token", expires_in = "7200" });
        Assert.That(credentials.GetProperty("appId").GetString(), Is.EqualTo("test-app"));
        Assert.That(credentials.GetProperty("clientSecret").GetString(), Is.EqualTo("test-secret"));
        await Api("/gateway", new { url = config.Url.Replace("/onebot", "/gateway-ws") });
        WebSocket socket = await Accept("/gateway-ws");
        await Send(socket, new { op = 10, d = new { heartbeat_interval = 1000 } });
        JsonElement identify = await Receive(socket);
        Assert.That(identify.GetProperty("op").GetInt32(), Is.EqualTo(2));
        Assert.That(identify.GetProperty("d").GetProperty("token").GetString(), Is.EqualTo("QQBot token"));
        Assert.That(identify.GetProperty("d").GetProperty("intents").GetInt32(), Is.EqualTo(1 << 25));
        if (ready)
            await Send(socket, new { op = 0, s = 1, t = "READY" });
        else
            await Send(socket, new { op = 9 });
        return socket;
    }

    async Task<HttpListenerContext> Next(string path)
    {
        HttpListenerContext context = await listener.GetContextAsync().WaitAsync(lifetime.Token);
        Assert.That(context.Request.RawUrl, Is.EqualTo(path));
        return context;
    }

    async Task<WebSocket> Accept(string path) =>
        (await (await Next(path)).AcceptWebSocketAsync(null)).WebSocket;

    async Task<JsonElement> Api(string path, object response, int status = 200)
    {
        HttpListenerContext context = await Next(path);
        if (path != "/app/getAppAccessToken")
            Assert.That(context.Request.Headers["Authorization"], Is.EqualTo("QQBot token"));
        JsonElement body = context.Request.HasEntityBody
            ? await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.InputStream, cancellationToken: lifetime.Token)
            : default;
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        context.Response.Close(JsonSerializer.SerializeToUtf8Bytes(response), true);
        return body;
    }

    Task Send(WebSocket socket, object message) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(message)), WebSocketMessageType.Text, true, lifetime.Token);

    async Task<JsonElement> Receive(WebSocket socket)
    {
        byte[] buffer = new byte[4096];
        WebSocketReceiveResult frame = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), lifetime.Token);
        return JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, frame.Count));
    }

    async Task Until(Func<bool> condition)
    {
        while (condition() == false)
            await Task.Delay(10, lifetime.Token);
    }
}
