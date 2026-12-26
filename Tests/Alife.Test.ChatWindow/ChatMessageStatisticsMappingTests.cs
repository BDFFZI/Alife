using System.Net;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.MessageRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;
using ChatMessageContent = Microsoft.SemanticKernel.ChatMessageContent;

namespace Alife.Test.ChatWindow;

[TestFixture]
public class ChatMessageStatisticsMappingTests
{
    [OneTimeSetUp]
    public void OneTimeSetup()
    {
        root = Path.Combine(Path.GetTempPath(), "alife-chatwindow-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Storage"));
        Directory.CreateDirectory(Path.Combine(root, "Runtime"));
        Directory.CreateDirectory(Path.Combine(root, "Temp"));
        foundation = new TestFoundation(root);
        ServiceCollection services = new();
        services.AddSingleton<IAlifeFoundation>(foundation);
        provider = services.BuildServiceProvider();
        provider.InitAlifeFoundation();
    }

    [OneTimeTearDown]
    public void OneTimeTeardown()
    {
        provider.Dispose();
    }

    [SetUp]
    public void Setup()
    {
        storage = new StorageSystem();
        configuration = new ConfigurationSystem(storage);
        characters = new CharacterSystem(storage);
        modules = new ModuleSystem(storage);
        activities = new ChatActivitySystem(storage, configuration, characters, modules, provider);
        statistics = new ChatMessageStatistics(activities, storage);
    }

    [TearDown]
    public async Task Teardown()
    {
        if (activity != null)
        {
            await activities.Deactivate(activity.Character);
            activity = null;
        }
        if (character != null)
        {
            characters.DeleteCharacter(character);
            character = null;
        }
    }

    [Test]
    public async Task VisionPokeBeforeWindowIsMappedWithRealImageAndAssistantReply()
    {
        (character, activity) = await ActivateAsync(Simple("收到"));
        byte[] imageData = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        ChatMessageContent vision = new(AuthorRole.User, "vision description");
        vision.Items.Add(new ImageContent(imageData, "image/png"));

        activity.ChatBot.Poke(vision);
        await WaitUntilAsync(() => {
            List<ChatMessage> messages = statistics.GetMessages(character.Name);
            lock (messages)
                return messages.Count >= 2 && messages[^1].IsInputting == false;
        });

        List<ChatMessage> list = statistics.GetMessages(character.Name);
        lock (list)
        {
            Assert.That(list, Has.Count.EqualTo(2));
            ChatMessage userDisplay = list[^2];
            ChatMessage replyDisplay = list[^1];
            Assert.That(userDisplay.IsUser, Is.True);
            Assert.That(replyDisplay.IsUser, Is.False);
            Assert.That(userDisplay.SourceContents, Is.Not.Null);
            Assert.That(userDisplay.SourceContents!, Has.Length.EqualTo(1));

            ChatMessageContent sent = userDisplay.SourceContents![0];
            Assert.That(sent.Role, Is.EqualTo(AuthorRole.User));
            Assert.That(sent.Items, Has.Some.InstanceOf<TextContent>());
            ImageContent? image = sent.Items.OfType<ImageContent>().SingleOrDefault();
            Assert.That(image, Is.Not.Null);
            Assert.That(image!.Data!.Value.ToArray(), Is.EqualTo(imageData));

            string userHtml = MessageContentRendering.RenderForMessage(userDisplay, userDisplay.SourceContents, null)!;
            Assert.That(userHtml, Does.Contain("<img"));
            Assert.That(userHtml, Does.Contain("data:image/png;base64," + Convert.ToBase64String(imageData)));

            Assert.That(replyDisplay.SourceContents, Is.Not.Null);
            Assert.That(replyDisplay.SourceContents!, Has.Length.EqualTo(1));
            Assert.That(replyDisplay.SourceContents![0].Role, Is.EqualTo(AuthorRole.Assistant));
            Assert.That(MessageContentRendering.ReadPlainText(replyDisplay.SourceContents[0]), Is.EqualTo("收到"));
        }
    }

    [Test]
    public async Task SameTextWithDifferentImagesMapsByIdentityNotText()
    {
        (character, activity) = await ActivateAsync(Simple("ok"));
        ChatMessageContent first = new(AuthorRole.User, "same text");
        first.Items.Add(new ImageContent(new byte[] { 1 }, "image/png"));
        ChatMessageContent second = new(AuthorRole.User, "same text");
        second.Items.Add(new ImageContent(new byte[] { 2 }, "image/png"));

        await activity.ChatBot.ChatAsync(first);
        await activity.ChatBot.ChatAsync(second);

        List<ChatMessage> messages = statistics.GetMessages(character.Name);
        lock (messages)
        {
            Assert.That(messages, Has.Count.EqualTo(4));
            Assert.That(messages[0].Content, Is.EqualTo("same text"));
            Assert.That(messages[2].Content, Is.EqualTo("same text"));
            Assert.That(messages[0].SourceContents, Is.Not.Null);
            Assert.That(messages[2].SourceContents, Is.Not.Null);
            Assert.That(messages[0].SourceContents![0], Is.SameAs(first));
            Assert.That(messages[2].SourceContents![0], Is.SameAs(second));
            Assert.That(messages[0], Is.Not.SameAs(messages[2]));

            string firstHtml = MessageContentRendering.RenderForMessage(messages[0], messages[0].SourceContents, null)!;
            string secondHtml = MessageContentRendering.RenderForMessage(messages[2], messages[2].SourceContents, null)!;
            Assert.That(firstHtml, Does.Contain("data:image/png;base64,AQ=="));
            Assert.That(secondHtml, Does.Contain("data:image/png;base64,Ag=="));
            Assert.That(firstHtml, Does.Not.Contain("data:image/png;base64,Ag=="));
        }
    }

    [Test]
    public async Task ToolChainKeepsEveryRealContentAndRoleInOrder()
    {
        FunctionCallContent call = new("doThing", "toolPlugin", "call-42",
            new KernelArguments { ["value"] = "abc" });
        FunctionResultContent result = new(call, "tool-result");
        ChatMessageContent callContent = new(AuthorRole.Assistant, [call]);
        ChatMessageContent resultContent = new(AuthorRole.Tool, [result]);
        ChatMessageContent finalContent = new(AuthorRole.Assistant, "final answer");
        (character, activity) = await ActivateAsync((thread, text) => {
            thread.ChatHistory.Add(callContent);
            thread.ChatHistory.Add(resultContent);
            thread.ChatHistory.Add(finalContent);
            text?.Invoke("final answer");
            return "final answer";
        });
        ChatMessageContent user = new(AuthorRole.User, "use tool");

        ChatResult chatResult = await activity.ChatBot.ChatAsync(user);

        Assert.That(chatResult.Exception, Is.Null);
        List<ChatMessage> messages = statistics.GetMessages(character.Name);
        lock (messages)
        {
            Assert.That(messages, Has.Count.EqualTo(2));
            Assert.That(messages[0].SourceContents, Is.Not.Null);
            Assert.That(messages[0].SourceContents![0], Is.SameAs(user));
            Assert.That(messages[1].SourceContents, Is.Not.Null);
            ChatMessageContent[] reply = messages[1].SourceContents!;
            Assert.That(reply, Has.Length.EqualTo(3));
            Assert.That(reply[0], Is.SameAs(callContent));
            Assert.That(reply[1], Is.SameAs(resultContent));
            Assert.That(reply[2], Is.SameAs(finalContent));
            Assert.That(reply[1].Role, Is.EqualTo(AuthorRole.Tool));

            string html = MessageContentRendering.RenderForMessage(messages[1], reply, null)!;
            Assert.That(html, Does.Contain("函数调用"));
            Assert.That(html, Does.Contain("toolPlugin.doThing"));
            Assert.That(html, Does.Contain("value: abc"));
            Assert.That(html, Does.Contain("函数结果"));
            Assert.That(html, Does.Contain("tool-result"));
            Assert.That(html, Does.Contain("final answer"));
            string toolLabel = MessageContentRendering.ReadRoleLabel(resultContent);
            Assert.That(html, Does.Contain("data-role=\"" + WebUtility.HtmlEncode(toolLabel) + "\""));
            int callIndex = html.IndexOf("函数调用", StringComparison.Ordinal);
            int resultIndex = html.IndexOf("函数结果", StringComparison.Ordinal);
            int finalIndex = html.IndexOf("final answer", StringComparison.Ordinal);
            Assert.That(callIndex, Is.LessThan(resultIndex));
            Assert.That(resultIndex, Is.LessThan(finalIndex));
        }

        IReadOnlyList<ChatMessageContent> history = activity.ChatBot.ChatHistory;
        ChatMessageContent[] tail = [.. history.TakeLast(4)];
        Assert.That(tail[0], Is.SameAs(user));
        Assert.That(tail[1], Is.SameAs(callContent));
        Assert.That(tail[2], Is.SameAs(resultContent));
        Assert.That(tail[3], Is.SameAs(finalContent));
    }

    [Test]
    public async Task OutgoingDisplayMessageKeepsModelContentAndNotificationOrder()
    {
        (character, activity) = await ActivateAsync(Simple("assistant reply"));
        List<bool> userContentReady = [];
        List<bool> replyContentReady = [];
        List<ChatMessage> list = statistics.GetMessages(character.Name);
        statistics.MessageChanged += name => {
            if (name != character.Name)
                return;
            lock (list)
            {
                if (list.Count < 2)
                    return;
                userContentReady.Add(list[^2].SourceContents is { Length: > 0 });
                replyContentReady.Add(list[^1].SourceContents is { Length: > 0 });
            }
        };
        ChatMessage display = new() { IsUser = true, Content = "display text" };

        bool sent = statistics.SendMessage(character.Name, "model context text", display);
        Assert.That(sent, Is.True);
        await WaitUntilAsync(() => {
            lock (list)
                return list.Count >= 2 && list[^1].IsInputting == false;
        });

        lock (list)
        {
            Assert.That(list[^2], Is.SameAs(display));
            Assert.That(display.Content, Is.EqualTo("display text"));
            Assert.That(display.SourceContents, Is.Not.Null);
            Assert.That(display.SourceContents![0].Role, Is.EqualTo(AuthorRole.User));
            Assert.That(display.SourceContents[0].Content, Is.EqualTo("model context text"));
            Assert.That(list[^1].SourceContents, Is.Not.Null);
            Assert.That(MessageContentRendering.ReadPlainText(list[^1].SourceContents![0]), Is.EqualTo("assistant reply"));
        }
        Assert.That(userContentReady, Is.Not.Empty);
        Assert.That(userContentReady[0], Is.True);
        Assert.That(replyContentReady[0], Is.False);
        Assert.That(replyContentReady[^1], Is.True);
    }

    [Test]
    public async Task ActivityReactivationKeepsExistingSourcesAndMapsNewMessages()
    {
        (character, activity) = await ActivateAsync(Simple("ok"));
        ChatMessageContent first = new(AuthorRole.User, "before");
        await activity.ChatBot.ChatAsync(first);
        List<ChatMessage> list = statistics.GetMessages(character.Name);
        ChatMessage firstDisplay;
        lock (list)
            firstDisplay = list[0];
        Assert.That(firstDisplay.SourceContents![0], Is.SameAs(first));

        await activities.Deactivate(character);
        activity = null;
        lock (list)
            Assert.That(list[0].SourceContents![0], Is.SameAs(first));

        activity = (await activities.Activate(character))!;
        activity.ChatBot.LanguageModel = new ScriptedLanguageModel(Simple("ok"));
        ChatMessageContent second = new(AuthorRole.User, "after");
        await activity.ChatBot.ChatAsync(second);

        lock (list)
        {
            Assert.That(list, Has.Count.EqualTo(4));
            Assert.That(list[0].SourceContents![0], Is.SameAs(first));
            Assert.That(list[2].SourceContents![0], Is.SameAs(second));
        }
    }

    [Test]
    public async Task DisplaySnapshotsStayRenderableWhileHistoryItemsChangeConcurrently()
    {
        (character, activity) = await ActivateAsync(Simple("ok"));
        ImageContent temporary = new(new byte[] { 1, 2, 3 }, "image/png");
        ChatMessageContent user = new(AuthorRole.User, "temp content");
        user.Items.Add(temporary);

        await activity.ChatBot.ChatAsync(user);

        List<ChatMessage> messages = statistics.GetMessages(character.Name);
        ChatMessage display;
        lock (messages)
            display = messages[0];
        Assert.That(display.SourceContents![0], Is.SameAs(user));
        Assert.That(display.DisplayContents![0], Is.Not.SameAs(user));
        Assert.That(display.DisplayContents[0].Items, Has.Count.EqualTo(2));
        Assert.That(MessageContentRendering.RenderForMessage(display, display.DisplayContents, null),
            Does.Contain("message-content-image"));

        bool stop = false;
        Exception? renderException = null;
        Task renderTask = Task.Run(() => {
            try
            {
                while (Volatile.Read(ref stop) == false)
                {
                    ChatMessageContent[]?[] snapshots;
                    lock (messages)
                        snapshots = messages.Select(message => message.DisplayContents).ToArray();
                    foreach (ChatMessageContent[]? snapshot in snapshots)
                        foreach (ChatMessageContent content in snapshot ?? [])
                            MessageContentRendering.Render(content, null);
                }
            }
            catch (Exception exception)
            {
                renderException = exception;
            }
        });

        try
        {
            for (int index = 0; index < 80; index++)
            {
                bool includeImage = index % 2 == 0;
                await activity.ChatBot.EditChatHistoryAsync(_ => {
                    if (includeImage)
                    {
                        if (user.Items.Contains(temporary) == false)
                            user.Items.Add(temporary);
                    }
                    else
                        user.Items.Remove(temporary);
                    return Task.CompletedTask;
                }, "测试临时图片生命周期");

                ChatMessageContent[] displayContents;
                lock (messages)
                    displayContents = display.DisplayContents!;
                string html = MessageContentRendering.RenderForMessage(display, displayContents, null)!;
                Assert.That(html.Contains("message-content-image", StringComparison.Ordinal), Is.EqualTo(includeImage));
                Assert.That(user.Items.Contains(temporary), Is.EqualTo(includeImage));
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            await renderTask;
        }

        Assert.That(renderException, Is.Null);
    }

    [Test]
    public async Task SnapshotBoundaryBlocksNextEditWhileSnapshotIsBeingCaptured()
    {
        ChatHistorySnapshotBoundary boundary = new();
        using ManualResetEventSlim capturing = new();
        using ManualResetEventSlim release = new();
        using ManualResetEventSlim editingEntered = new();

        Task capture = Task.Run(() => boundary.CaptureIfIdle(() => false, () => {
            capturing.Set();
            release.Wait();
        }));
        Assert.That(capturing.Wait(TimeSpan.FromSeconds(2)), Is.True);

        Task edit = Task.Run(() => {
            boundary.OnEditing();
            editingEntered.Set();
        });
        Assert.That(editingEntered.Wait(TimeSpan.FromMilliseconds(100)), Is.False);

        release.Set();
        await Task.WhenAll(capture, edit);
        Assert.That(editingEntered.IsSet, Is.True);
    }

    async Task<(Character Character, ChatActivity Activity)> ActivateAsync(
        Func<ChatHistoryAgentThread, Action<string>?, string> script)
    {
        string name = "ChatTest_" + Guid.NewGuid().ToString("N")[..8];
        character = characters.CreateCharacter(name);
        ChatActivity? activated = await activities.Activate(character);
        Assert.That(activated, Is.Not.Null);
        ChatActivity chatActivity = activated!;
        activity = chatActivity;
        chatActivity.ChatBot.LanguageModel = new ScriptedLanguageModel(script);
        return (character, chatActivity);
    }

    static Func<ChatHistoryAgentThread, Action<string>?, string> Simple(string reply) => (thread, text) => {
        text?.Invoke(reply);
        thread.ChatHistory.AddAssistantMessage(reply);
        return reply;
    };

    static async Task WaitUntilAsync(Func<bool> condition)
    {
        long deadline = Environment.TickCount64 + 4000;
        while (condition() == false && Environment.TickCount64 < deadline)
            await Task.Delay(20);
        Assert.That(condition(), Is.True, "等待事件完成超时");
    }

    sealed class ScriptedLanguageModel(Func<ChatHistoryAgentThread, Action<string>?, string> script) : ILanguageModel
    {
        public Task<ChatResult> ChatStreamingAsync(
            ChatHistoryAgentThread chatHistoryAgentThread,
            Action<string>? textReceived = null,
            Action<string>? thinkReceived = null,
            CancellationToken cancellationToken = default)
        {
            string text = script(chatHistoryAgentThread, textReceived);
            return Task.FromResult(new ChatResult { AIMessage = text, AIThinking = "" });
        }
    }

    sealed class TestFoundation(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.1-test";
        public string StorageFolderPath { get; } = Path.Combine(root, "Storage");
        public string RuntimeFolderPath { get; } = Path.Combine(root, "Runtime");
        public string TempFolderPath { get; } = Path.Combine(root, "Temp");
    }

    string root = null!;
    TestFoundation foundation = null!;
    ServiceProvider provider = null!;
    StorageSystem storage = null!;
    ConfigurationSystem configuration = null!;
    CharacterSystem characters = null!;
    ModuleSystem modules = null!;
    ChatActivitySystem activities = null!;
    ChatMessageStatistics statistics = null!;
    Character? character;
    ChatActivity? activity;
}
