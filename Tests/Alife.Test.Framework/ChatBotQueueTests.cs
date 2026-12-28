using Alife.Framework;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;

namespace Alife.Test.Framework;

[TestFixture]
public class ChatBotQueueTests
{
    [Test]
    public async Task PokeWaitsForTimerAndSendsMergedMessageWithHeader()
    {
        RecordingLanguageModel model = new();
        await using ChatBot bot = new() { LanguageModel = model };

        bot.Poke("first");
        bot.Poke("second");

        Assert.That(model.Messages, Is.Empty);
        await WaitUntilAsync(() => model.Messages.Count == 1);

        Assert.That(model.Messages[0].Content, Does.StartWith(ChatBot.PokeMessageTag));
        Assert.That(model.Messages[0].Content, Does.Contain("first"));
        Assert.That(model.Messages[0].Content, Does.Contain("second"));
    }

    [Test]
    public async Task ChatMergesPendingPokeAndImageWithoutExtraRound()
    {
        RecordingLanguageModel model = new();
        await using ChatBot bot = new() { LanguageModel = model };
        ChatMessageContent vision = new(AuthorRole.User, "vision");
        vision.Items.Add(new ImageContent(new byte[] { 1, 2, 3 }, "image/png"));
        ChatMessageContent chat = new(AuthorRole.User, "event");

        bot.Poke(vision);
        await bot.ChatAsync(chat);

        Assert.That(model.Messages, Has.Count.EqualTo(1));
        Assert.That(model.Messages[0], Is.SameAs(chat));
        Assert.That(model.Messages[0].Content, Does.Contain("vision"));
        Assert.That(model.Messages[0].Content, Does.Contain("event"));
        Assert.That(model.Images[0], Has.Length.EqualTo(1));
        Assert.That(chat.Items.OfType<ImageContent>(), Is.Empty);

        await Task.Delay(700);
        Assert.That(model.Messages, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TimerSendsImageAndEventTogetherThenRemovesOnlyImage()
    {
        RecordingLanguageModel model = new();
        await using ChatBot bot = new() { LanguageModel = model };
        ChatMessageContent vision = new(AuthorRole.User, "vision");
        vision.Items.Add(new ImageContent(new byte[] { 1, 2, 3 }, "image/png"));

        bot.Poke(vision);
        bot.Poke("event");
        await WaitUntilAsync(() => model.Messages.Count == 1 && bot.IsChatOccupied == false);

        Assert.That(model.Messages[0].Content, Does.StartWith(ChatBot.PokeMessageTag));
        Assert.That(model.Images[0], Has.Length.EqualTo(1));
        Assert.That(bot.ChatHistory.Single().Content, Does.Contain("vision").And.Contain("event"));
        Assert.That(bot.ChatHistory.Single().Items.OfType<ImageContent>(), Is.Empty);
    }

    [Test]
    public async Task ChatKeepsUserAndPersistentImages()
    {
        RecordingLanguageModel model = new();
        await using ChatBot bot = new() { LanguageModel = model };
        using Interactor<ChatBotQueueTests> interactor = new(bot);
        ImageContent user = new(new byte[] { 1 }, "image/png");
        ImageContent temporary = new(new byte[] { 2 }, "image/png");
        ImageContent persistent = new(new byte[] { 3 }, "image/png");
        interactor.Poke(new ChatMessageContent(AuthorRole.User, [new TextContent("screen"), temporary]));
        interactor.Poke(new ChatMessageContent(AuthorRole.User, [new TextContent("file"), persistent]), temporary: false);

        await bot.ChatAsync(new ChatMessageContent(AuthorRole.User, [new TextContent("user"), user]));

        Assert.That(model.Images[0], Is.EqualTo(new[] { user, temporary, persistent }));
        Assert.That(bot.ChatHistory.Single().Items.OfType<ImageContent>(), Is.EqualTo(new[] { user, persistent }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PendingPokeUsesImageSupportAtSendTime(bool supported)
    {
        RecordingLanguageModel model = new() { SupportsImages = supported == false };
        await using ChatBot bot = new() { LanguageModel = model };
        ImageContent screen = new(new byte[] { 1 }, "image/png");
        ImageContent user = new(new byte[] { 2 }, "image/png");
        bot.Poke(new ChatMessageContent(AuthorRole.User, [new TextContent("event"), screen]), temporary: false);

        model.SupportsImages = supported;
        await bot.ChatAsync(new ChatMessageContent(AuthorRole.User, [new TextContent("user"), user]));

        ImageContent[] expected = supported ? [user, screen] : [user];
        Assert.That(model.Images.Single(), Is.EqualTo(expected));
        ChatMessageContent message = bot.ChatHistory.Single();
        Assert.That(message.Items.OfType<ImageContent>(), Is.EqualTo(expected));
        Assert.That(message.Content, Does.Contain("event"));
        Assert.That(message.Content!.Contains("不支持图片输入"), Is.EqualTo(supported == false));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedOrCancelledChatReleasesTemporaryImages(bool cancel)
    {
        Exception failure = cancel ? new OperationCanceledException() : new InvalidOperationException();
        await using ChatBot bot = new() { LanguageModel = new RecordingLanguageModel { Failure = failure } };
        ImageContent image = new(new byte[] { 1 }, "image/png");
        bot.Poke(new ChatMessageContent(AuthorRole.User, [new TextContent("screen"), image]));
        Assert.That(async () => await bot.ChatAsync("user"), Throws.TypeOf(failure.GetType()));
        Assert.That(bot.ChatHistory.Single().Items.OfType<ImageContent>(), Is.Empty);
        Assert.That(bot.IsChatOccupied, Is.False);
    }

    static async Task WaitUntilAsync(Func<bool> condition)
    {
        long deadline = Environment.TickCount64 + 3000;
        while (condition() == false && Environment.TickCount64 < deadline)
            await Task.Delay(20);

        Assert.That(condition(), Is.True, "等待合并消息超时");
    }

    sealed class RecordingLanguageModel : ILanguageModel
    {
        public List<ChatMessageContent> Messages { get; } = new();
        public List<ImageContent[]> Images { get; } = new();
        public Exception? Failure { get; init; }
        public bool SupportsImages { get; set; } = true;

        public bool SupportsMultimodal(Type contentType) => SupportsImages && contentType == typeof(ImageContent);

        public Task<ChatResult> ChatStreamingAsync(
            ChatHistoryAgentThread chatHistoryAgentThread,
            Action<string>? textReceived = null,
            Action<string>? thinkReceived = null,
            CancellationToken cancellationToken = default)
        {
            ChatMessageContent message = chatHistoryAgentThread.ChatHistory[^1];
            Images.Add(message.Items.OfType<ImageContent>().ToArray());
            Messages.Add(message);
            if (Failure != null)
                throw Failure;
            return Task.FromResult(new ChatResult { AIMessage = "", AIThinking = "" });
        }
    }
}
