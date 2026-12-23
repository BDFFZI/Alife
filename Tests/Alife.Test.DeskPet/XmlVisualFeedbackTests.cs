using System.Collections.Immutable;
using Alife.Function.FunctionCaller;

namespace Alife.Test.DeskPet;

public sealed class XmlVisualFeedbackTests
{
    sealed class FakeActions
    {
        public int Executed { get; private set; }
        [XmlFunction(FunctionMode.OneShot)]
        public Task MouseMove()
        {
            Executed++;
            return Task.CompletedTask;
        }

        [XmlFunction(FunctionMode.Content, "打招呼")]
        public Task Greet() => Task.CompletedTask;

        [XmlFunction(FunctionMode.OneShot)]
        public Task PressKey() => Task.FromException(new InvalidOperationException("fixture error"));
    }

    [Test]
    public async Task ContentFunctionNotifiesOnceOnClosingUsingItsPublicName()
    {
        XmlHandlerTable table = new();
        table.Register(new XmlHandler(new FakeActions()));
        List<string> completed = [];
        table.FunctionCompleted += completed.Add;
        foreach (CallMode mode in new[] { CallMode.Opening, CallMode.Content, CallMode.Content, CallMode.Closing })
        {
            await table.Handle("打招呼", new XmlContext {
                CallMode = mode, Parameters = ImmutableDictionary<string, string>.Empty,
                CallChain = ImmutableList<string>.Empty
            });
            Assert.That(completed.Count, Is.EqualTo(mode == CallMode.Closing ? 1 : 0));
        }
        Assert.That(completed.Single(), Is.EqualTo("打招呼"));
    }

    [Test]
    public async Task SuccessfulCallNotifiesWithoutReplacingOrDocumentingNewFunctions()
    {
        var actions = new FakeActions();
        var handler = new XmlHandler(actions);
        var table = new XmlHandlerTable();
        table.Register(handler);
        List<string> calls = [];
        table.FunctionCompleted += _ => throw new InvalidOperationException("broken visual");
        table.FunctionCompleted += calls.Add;
        var context = new XmlContext {
            CallMode = CallMode.OneShot, Parameters = ImmutableDictionary<string, string>.Empty,
            CallChain = ImmutableList<string>.Empty
        };
        await table.Handle("MouseMove", context);
        Assert.That(actions.Executed, Is.EqualTo(1));
        Assert.That(calls, Is.EqualTo(new[] { "MouseMove" }));
        Assert.That(table.GetAllHandlers(), Has.Count.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(() => table.Handle("PressKey", context));
        table.DisableFunction(handler.Functions.Single(f => f.Name == "MouseMove"));
        await table.Handle("MouseMove", context);
        Assert.That(calls, Has.Count.EqualTo(1));
    }
}