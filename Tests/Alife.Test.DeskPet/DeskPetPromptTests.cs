using System.Numerics;
using Alife.Framework;
using Alife.Function.DeskPet;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alife.Test.DeskPet;

public sealed class DeskPetPromptTests
{
    [TestCase(true, "微笑, 闭眼")]
    [TestCase(false, "当前不支持<Expression>功能")]
    public async Task InitialPromptListsOptionsFromTheOriginalContract(bool expressions, string expected)
    {
        await using ChatBot bot = new();
        using Interactor<XmlFunctionCaller> output = new(bot);
        using Interactor<DeskPetService> events = new(bot);
        using Interactor<MessageFilterService> rules = new(bot);
        await using MessageFilterService filter = new(rules, null!);
        await using XmlFunctionCaller functions = new(NullLogger<XmlFunctionCaller>.Instance, output, filter, null!);
        await using DeskPetService control = new(functions, events, filter, new Pet(expressions));
        await control.AwakeAsync(new AwakeContext { ChatBot = bot });

        string prompt = bot.ChatHistory.Single(message =>
            message.Content!.StartsWith(Interactor<XmlFunctionCaller>.GetPromptTag())).Content!;
        Assert.That(prompt, Does.Contain($"支持的 Expression 选项：{expected}"));
        Assert.That(prompt, Does.Contain("支持的 Motion 选项：点头, 挥手"));
        Assert.That(prompt, Does.Not.Contain("ReadPetDevelopmentGuide"));
    }

    [Test]
    public async Task CancellingMotionStopsPlaybackWithoutWaitingForTheVideo()
    {
        Pet pet = new(false);
        await using DeskPetService control = new(null!, null!, null!, pet);
        using CancellationTokenSource stop = new();
        Task playing = control.Motion("挥手", stop.Token);
        Assert.That(playing.IsCompleted, Is.False);
        await stop.CancelAsync();
        await playing.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(pet.Playback.Clip, Is.Null);
    }

    sealed class Pet(bool expressions) : IDeskPet
    {
        public event Action<string>? OnInput { add { } remove { } }
        public event Action<string>? OnInteracted { add { } remove { } }
        public string[] SupportedExpressions => expressions ? ["微笑", "闭眼"] : [];
        public string[] SupportedMotions => ["点头", "挥手"];
        public Task SetVisibleAsync(bool visible) => throw new NotSupportedException();
        public Task ShowUsing(bool isUsing) => throw new NotSupportedException();
        public Task ShowSubtitle(string? subtitle) => throw new NotSupportedException();
        public Task ShowExpression(string? expression) => throw new NotSupportedException();
        public ClipPlayback Playback { get; } = new();

        public Task ShowMotion(string? motion)
        {
            if (motion is not null) return Playback.PlayMotion(motion);
            Playback.Interrupt();
            return Task.CompletedTask;
        }
        public Task<Vector2> GetPosition() => throw new NotSupportedException();
        public Task Move(Vector2 offset, float seconds) => throw new NotSupportedException();
    }
}
