using System.Collections.Immutable;
using System.Numerics;
using Alife.Framework;
using Alife.Function.DeskPet;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel.Agents;

namespace Alife.Test.DeskPet;

[TestFixture]
public class DeskPetSubtitleTests
{
    [Test]
    public async Task NewConversationClearsOldBubbleWithoutInheritingReadingDelay()
    {
        await using Fixture fixture = await Fixture.CreateAsync();
        fixture.Service.Configuration = new DeskPetServiceConfig { BubbleDurationPerCharMs = 150 };
        await fixture.Bot.ChatAsync("第一轮");
        string oldText = new('长', 80);
        await fixture.SpeakAsync(oldText);
        long started = Environment.TickCount64;

        await fixture.Bot.ChatAsync("第二轮");
        await WaitUntilAsync(() => fixture.Pet.LastSubtitle == null, TimeSpan.FromSeconds(2));
        string newText = "新短句";
        await fixture.SpeakAsync(newText);

        Assert.That(Environment.TickCount64 - started, Is.LessThan(3000));
        Assert.That(fixture.Pet.Subtitles.TakeLast(2), Is.EqualTo(new string?[] { null, newText }));
    }

    [Test]
    public async Task CancelledPendingContentResetsTimerAndNeverShowsOldText()
    {
        await using Fixture fixture = await Fixture.CreateAsync();
        fixture.Service.Configuration = new DeskPetServiceConfig { BubbleDurationPerCharMs = 150 };
        await fixture.Bot.ChatAsync("第一轮");
        await fixture.SpeakAsync(new string('长', 80));
        using CancellationTokenSource handler = new();

        Task pending = fixture.SpeakAsync("旧待显示", handler.Token);
        await Task.Delay(100);
        Assert.That(pending.IsCompleted, Is.False);
        await handler.CancelAsync();
        await pending.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.That(fixture.Pet.Subtitles, Does.Not.Contain("旧待显示"));
        Assert.That(fixture.Pet.LastSubtitle, Is.Null);
        await fixture.SpeakAsync("取消后的新句");
        Assert.That(fixture.Pet.LastSubtitle, Is.EqualTo("取消后的新句"));
    }

    [Test]
    public async Task CancelledClosingDoesNotWaitOrShowStaleText()
    {
        await using Fixture fixture = await Fixture.CreateAsync();
        fixture.Service.Configuration = new DeskPetServiceConfig { BubbleDurationPerCharMs = 150 };
        await fixture.Bot.ChatAsync("第一轮");
        await fixture.SpeakAsync(new string('长', 80));

        Task closing = fixture.SpeakAsync("旧结束", CancellationToken.None, CallMode.Closing);
        await Task.Delay(100);
        Assert.That(closing.IsCompleted, Is.False);
        await fixture.Bot.ChatAsync("第二轮");
        await closing.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.That(fixture.Pet.Subtitles, Does.Not.Contain("旧结束"));
        Assert.That(fixture.Pet.LastSubtitle, Is.Null);
        using CancellationTokenSource handler = new();
        await handler.CancelAsync();
        await fixture.SpeakAsync("已取消收尾", handler.Token, CallMode.Closing);
        Assert.That(fixture.Pet.Subtitles, Does.Not.Contain("已取消收尾"));
    }

    [Test]
    public async Task RapidInterruptionsNeverLetOldTasksOverwriteNewestSubtitle()
    {
        await using Fixture fixture = await Fixture.CreateAsync();
        fixture.Service.Configuration = new DeskPetServiceConfig { BubbleDurationPerCharMs = 150 };
        await fixture.Bot.ChatAsync("第一轮");
        await fixture.SpeakAsync(new string('甲', 80));
        Task oldPending = fixture.SpeakAsync("旧待显示");
        await Task.Delay(100);
        Assert.That(oldPending.IsCompleted, Is.False);

        await fixture.Bot.ChatAsync("第二轮");
        string middleText = new('乙', 80);
        await fixture.SpeakAsync(middleText);
        await oldPending.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(fixture.Pet.LastSubtitle, Is.EqualTo(middleText));

        Task middlePending = fixture.SpeakAsync("中待显示");
        await Task.Delay(100);
        Assert.That(middlePending.IsCompleted, Is.False);
        await fixture.Bot.ChatAsync("第三轮");
        long started = Environment.TickCount64;
        await fixture.SpeakAsync("最终句");
        await middlePending.WaitAsync(TimeSpan.FromSeconds(1));
        await Task.Delay(150);

        Assert.That(Environment.TickCount64 - started, Is.LessThan(2000));
        Assert.That(fixture.Pet.LastSubtitle, Is.EqualTo("最终句"));
        Assert.That(fixture.Pet.Subtitles, Does.Not.Contain("旧待显示"));
        Assert.That(fixture.Pet.Subtitles, Does.Not.Contain("中待显示"));
    }

    [Test]
    public async Task ConsecutiveSentencesKeepReadingPaceWithoutSpeech()
    {
        await using Fixture fixture = await Fixture.CreateAsync();
        fixture.Service.Configuration = new DeskPetServiceConfig { BubbleDurationPerCharMs = 100 };
        await fixture.Bot.ChatAsync("第一轮");
        string first = "短句一";
        string second = "短句二";
        await fixture.SpeakAsync(first);
        long started = Environment.TickCount64;

        Task next = fixture.SpeakAsync(second);
        await Task.Delay(300);
        Assert.That(next.IsCompleted, Is.False);
        await next.WaitAsync(TimeSpan.FromSeconds(4));

        long elapsed = Environment.TickCount64 - started;
        Assert.That(elapsed, Is.InRange(1400, 3500));
        Assert.That(fixture.Pet.Subtitles, Is.EqualTo(new string?[] { first, second }));
    }

    static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        long deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (condition() == false && Environment.TickCount64 < deadline)
            await Task.Delay(10);
        Assert.That(condition(), Is.True, "等待条件超时");
    }

    sealed class Fixture : IAsyncDisposable
    {
        public ChatBot Bot { get; } = new();
        public RecordingPet Pet { get; } = new();
        public DeskPetService Service { get; }

        readonly Interactor<XmlFunctionCaller> output;
        readonly Interactor<DeskPetService> events;
        readonly Interactor<MessageFilterService> rules;
        readonly MessageFilterService filter;
        readonly XmlFunctionCaller functions;
        readonly ImmediateLanguageModel languageModel = new();

        Fixture()
        {
            Bot.LanguageModel = languageModel;
            output = new(Bot);
            events = new(Bot);
            rules = new(Bot);
            filter = new MessageFilterService(rules, languageModel);
            functions = new XmlFunctionCaller(NullLogger<XmlFunctionCaller>.Instance, output, filter, languageModel);
            Service = new DeskPetService(functions, events, filter, Pet);
        }

        public static async Task<Fixture> CreateAsync()
        {
            Fixture fixture = new();
            await fixture.Service.AwakeAsync(new AwakeContext { ChatBot = fixture.Bot });
            return fixture;
        }

        public Task SpeakAsync(string text, CancellationToken cancellationToken = default, CallMode callMode = CallMode.Content)
        {
            XmlExecutorContext context = new() {
                Content = text,
                CallMode = callMode,
                Parameters = ImmutableDictionary<string, string>.Empty,
                CallChain = ["Speak"]
            };
            return Service.Speak(context, text, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await Service.DisposeAsync();
            await functions.DisposeAsync();
            await filter.DisposeAsync();
            events.Dispose();
            rules.Dispose();
            output.Dispose();
            await Bot.DisposeAsync();
        }
    }

    sealed class RecordingPet : IDeskPet
    {
        public event Action<string>? OnInput { add { } remove { } }
        public event Action<string>? OnInteracted { add { } remove { } }
        public string[] SupportedExpressions => [];
        public string[] SupportedMotions => [];

        public string? LastSubtitle
        {
            get
            {
                lock (gate) return subtitles.LastOrDefault();
            }
        }
        public IReadOnlyList<string?> Subtitles
        {
            get
            {
                lock (gate) return [.. subtitles];
            }
        }

        public Task ShowSubtitle(string? subtitle)
        {
            lock (gate) subtitles.Add(subtitle);
            return Task.CompletedTask;
        }
        public Task SetVisibleAsync(bool visible) => Task.CompletedTask;
        public Task ShowUsing(bool isUsing) => Task.CompletedTask;
        public Task ShowExpression(string? expression) => Task.CompletedTask;
        public Task ShowMotion(string? motion) => Task.CompletedTask;
        public Task<Vector2> GetPosition() => throw new NotSupportedException();
        public Task Move(Vector2 offset, float seconds) => throw new NotSupportedException();

        readonly object gate = new();
        readonly List<string?> subtitles = new();
    }

    sealed class ImmediateLanguageModel : ILanguageModel
    {
        public Task<ChatResult> ChatStreamingAsync(
            ChatHistoryAgentThread chatHistoryAgentThread,
            Action<string>? textReceived = null,
            Action<string>? thinkReceived = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResult { AIMessage = "", AIThinking = "" });
        }
    }
}
