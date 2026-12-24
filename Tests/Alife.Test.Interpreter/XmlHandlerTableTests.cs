using System.Collections.Immutable;
using System.Text;
using Alife.Function.FunctionCaller;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;

[TestFixture]
public class XmlHandlerTableTests
{
    [Test]
    public async Task TestXmlHandlerTableHandle()
    {
        XmlHandleLog.Clear();

        XmlHandlerTable handlerTable = new XmlHandlerTable();
        handlerTable.Register(new XmlHandler(new MockPetHandler()));
        handlerTable.Register(new XmlHandler(new MockSpeechHandler()));
        handlerTable.Register(new XmlHandler(new MockSystemHandler()));

        XmlContext speak = new()
        {
            Parameters = ImmutableDictionary<string, string>.Empty
                .Add("text", "异常参数"),
            CallChain = ["speak"],
            Content = "测试文本",
            CallMode = CallMode.Content
        };
        await handlerTable.Handle("speak", speak);

        XmlContext petmove = new()
        {
            Parameters = ImmutableDictionary<string, string>.Empty
                .Add("text", "多余参数")
                .Add("x", "12.34")
                .Add("y", "异常参数"),
            CallChain = ["petmove"],
            Content = "测试文本",
            CallMode = CallMode.OneShot
        };
        await handlerTable.Handle("petmove", petmove);

        string actual = XmlHandleLog.ToString();
        const string Expected = @"========
MockSpeechHandler.Speak
测试文本
{
  ""CallMode"": 1,
  ""Content"": ""测试文本"",
  ""Parameters"": {
    ""text"": ""异常参数""
  },
  ""CallChain"": [
    ""speak""
  ]
}
========
MockPetHandler.Speak
测试文本[已语音]
{
  ""CallMode"": 1,
  ""Content"": ""测试文本[已语音]"",
  ""Parameters"": {
    ""text"": ""异常参数""
  },
  ""CallChain"": [
    ""speak""
  ]
}
========
MockPetHandler.PetMove
x=12.34, y=1, duration=1000
{
  ""CallMode"": 3,
  ""Content"": ""测试文本"",
  ""Parameters"": {
    ""text"": ""多余参数"",
    ""x"": ""12.34"",
    ""y"": ""异常参数""
  },
  ""CallChain"": [
    ""petmove""
  ]
}
";

        Assert.That(actual, Is.EqualTo(Expected));
    }

    [Test]
    public async Task RegisteringSameOrderedFunctionKeepsBothHandlers()
    {
        RecordingSpeakHandler first = new();
        RecordingSpeakHandler second = new();
        XmlHandlerTable handlerTable = new();
        handlerTable.Register(new XmlHandler(first));
        handlerTable.Register(new XmlHandler(second));

        await handlerTable.Handle("Speak", CreateSpeakContext());

        Assert.That(first.CallCount, Is.EqualTo(1));
        Assert.That(second.CallCount, Is.EqualTo(1));
    }

    [Test]
    public async Task UnregisteringOldHandlerKeepsReplacement()
    {
        RecordingSpeakHandler oldHandler = new();
        RecordingSpeakHandler replacement = new();
        XmlHandlerTable handlerTable = new();
        XmlHandler oldXmlHandler = new(oldHandler);
        XmlHandler replacementXmlHandler = new(replacement);
        handlerTable.Register(oldXmlHandler);
        handlerTable.Register(replacementXmlHandler);

        handlerTable.Unregister(oldXmlHandler);

        await handlerTable.Handle("Speak", CreateSpeakContext());

        Assert.That(oldHandler.CallCount, Is.EqualTo(0));
        Assert.That(replacement.CallCount, Is.EqualTo(1));
        Assert.That(handlerTable.GetHandlersOfFunction("Speak"), Has.Count.EqualTo(1));
        Assert.That(handlerTable.IsParallelFunction("Speak"), Is.True);
    }

    [Test]
    public async Task UnregisteringStaleHandlerDoesNotRemoveReplacement()
    {
        RecordingSpeakHandler oldHandler = new();
        RecordingSpeakHandler replacement = new();
        XmlHandlerTable handlerTable = new();
        XmlHandler oldXmlHandler = new(oldHandler);
        handlerTable.Register(oldXmlHandler);
        handlerTable.Unregister(oldXmlHandler);
        handlerTable.Register(new XmlHandler(replacement));

        handlerTable.Unregister(oldXmlHandler);

        await handlerTable.Handle("Speak", CreateSpeakContext());

        Assert.That(replacement.CallCount, Is.EqualTo(1));
    }

    [Test]
    public async Task HandleAllowsHandlerUnregisteredDuringInvocation()
    {
        BlockingSpeakHandler blockingHandler = new();
        XmlHandlerTable handlerTable = new();
        XmlHandler xmlHandler = new(blockingHandler);
        handlerTable.Register(xmlHandler);

        Task handling = handlerTable.Handle("Speak", CreateSpeakContext());
        try
        {
            await blockingHandler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            handlerTable.Unregister(xmlHandler);
        }
        finally
        {
            blockingHandler.Release.TrySetResult();
        }

        await handling.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(handlerTable.GetHandlersOfFunction("Speak"), Is.Null);
    }

    static XmlContext CreateSpeakContext()
    {
        return new XmlContext
        {
            CallMode = CallMode.Content,
            Parameters = ImmutableDictionary<string, string>.Empty,
            CallChain = ["Speak"],
        };
    }

    class RecordingSpeakHandler
    {
        public int CallCount { get; private set; }

        [XmlFunction(FunctionMode.Content, parallel: true)]
        public void Speak(XmlContext context)
        {
            CallCount++;
        }
    }

    class BlockingSpeakHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        [XmlFunction(FunctionMode.Content)]
        public async Task Speak(XmlContext context)
        {
            Started.TrySetResult();
            await Release.Task;
        }
    }

    [Description("Mock 宠物处理器：用于验证桌宠相关标签的解析。")]
    class MockPetHandler
    {
        [XmlFunction(FunctionMode.OneShot)]
        [Description("模拟位移。")]
        public void PetMove(XmlContext context, float x = 1, float y = 1, [Description("毫秒")] int duration = 1000)
        {
            LogXmlHandle(context, "MockPetHandler.PetMove", $"x={x}, y={y}, duration={duration}");
        }

        [XmlFunction(FunctionMode.Content)]
        public void Speak(XmlContext context, [XmlContent] string text)
        {
            LogXmlHandle(context, "MockPetHandler.Speak", text);
        }
    }

    [Description("Mock 语音处理器：用于验证语音输出标签。")]
    class MockSpeechHandler
    {
        [XmlFunction(FunctionMode.Content, order: -10)]
        public void Speak(XmlContext context, [Description("需要转语音的文本")] [XmlContent] string text, string tone = "")
        {
            LogXmlHandle(context, "MockSpeechHandler.Speak", context.Content);
            context.Content += "[已语音]";
        }
    }

    class MockSystemHandler
    {
        [XmlFunction(FunctionMode.OneShot)]
        public void Continue()
        {
            LogXmlHandle(null, "MockSystemHandler.Continue", "continue");
        }
    }

    static readonly StringBuilder XmlHandleLog = new();

    static void LogXmlHandle(XmlContext? context, string source, string text)
    {
        XmlHandleLog.AppendLine("========");
        XmlHandleLog.AppendLine(source);
        XmlHandleLog.AppendLine(text);
        if (context != null)
        {
            //参数是不可变哈希字典，遍历顺序不稳定，这里按 key 排序后序列化以便断言
            JObject json = JObject.FromObject(context);
            if (json["Parameters"] is JObject parameters)
                json["Parameters"] = new JObject(parameters.Properties().OrderBy(property => property.Name, StringComparer.Ordinal));
            XmlHandleLog.AppendLine(json.ToString(Formatting.Indented));
        }
    }
}
