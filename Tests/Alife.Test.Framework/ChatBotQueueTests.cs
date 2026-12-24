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
        Assert.That(model.Messages[0].Items.OfType<ImageContent>().Count(), Is.EqualTo(1));

        await Task.Delay(700);
        Assert.That(model.Messages, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TimerKeepsImageWhenPushingPoke()
    {
        RecordingLanguageModel model = new();
        await using ChatBot bot = new() { LanguageModel = model };
        ChatMessageContent vision = new(AuthorRole.User, "vision");
        vision.Items.Add(new ImageContent(new byte[] { 1, 2, 3 }, "image/png"));

        bot.Poke(vision);
        await WaitUntilAsync(() => model.Messages.Count == 1);

        Assert.That(model.Messages[0].Content, Does.StartWith(ChatBot.PokeMessageTag));
        Assert.That(model.Messages[0].Items.OfType<ImageContent>().Count(), Is.EqualTo(1));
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

        public Task<ChatResult> ChatStreamingAsync(
            ChatHistoryAgentThread chatHistoryAgentThread,
            Action<string>? textReceived = null,
            Action<string>? thinkReceived = null,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(chatHistoryAgentThread.ChatHistory[^1]);
            return Task.FromResult(new ChatResult { AIMessage = "", AIThinking = "" });
        }
    }
}
