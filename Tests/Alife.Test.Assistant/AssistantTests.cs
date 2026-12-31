using System.Reflection;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.Assistant;
using Alife.Function.Developer;
using Alife.Function.Execution;
using Alife.Function.FunctionCaller;
using Alife.Function.Memory;
using Alife.Function.MessageFilter;
using Alife.Function.TokenStatistics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;

namespace Alife.Test.Assistant;

[TestFixture]
[NonParallelizable]
public class AssistantTests
{
    [Module("助手测试模型", "可控纯文本回复")]
    public sealed class TestLanguageModel : ILanguageModel, ITokenUser
    {
        public event Action<TokenUsageContext>? TokenUsed;
        public (AuthorRole Role, string? Content)[] Request { get; private set; } = [];

        public Task<ChatResult> ChatStreamingAsync(ChatHistoryAgentThread thread,
            Action<string>? textReceived = null, Action<string>? thinkReceived = null,
            CancellationToken cancellationToken = default)
        {
            Request = thread.ChatHistory.Select(message => (message.Role, message.Content)).ToArray();
            TokenUsed?.Invoke(default);
            const string reply = "测试回复";
            textReceived?.Invoke(reply);
            thread.ChatHistory.AddAssistantMessage(reply);
            return Task.FromResult(new ChatResult { AIMessage = reply, AIThinking = "" });
        }
    }

    [Module("自选工具", "验证助手可以加载角色设置中额外勾选的模块")]
    public sealed class CustomTool : ChatBehaviour;

    [TestCase("[系统推送消息]\n工具结果", true)]
    [TestCase("[时间(2026-12-31 12:00:00)]\r\n[系统推送消息]\n工具结果", true)]
    [TestCase("我看到[系统推送消息]是什么意思？", false)]
    [TestCase("[时间(2026-12-31 12:00:00)]\n我的问题", false)]
    public void RecognizesOnlySystemPushes(string text, bool expected)
    {
        Assert.That(AssistantReply.IsToolResult(new ChatMessage { IsUser = true, Content = text }), Is.EqualTo(expected));
        Assert.That(AssistantReply.IsToolResult(new ChatMessage { Content = text }), Is.False);
    }

    [Test]
    public void ToolPushesAndFormatCorrectionBelongToOneAnswer()
    {
        ChatMessage[] messages = [
            new() { Content = "<DeveloperTools/>" },
            new() { IsUser = true, Content = "[时间(2026-12-31 12:00:00)]\n[系统推送消息]\n工具文档" },
            new() { Content = "<list_modules_in_system/>" },
            new() { IsUser = true, Content = "[系统推送消息]\n查询结果" },
            new() { Content = "这是给用户的回答。" },
            new() { IsUser = true, Content = "[系统推送消息]\n[源(MFS)][回复格式纠正]请补上空注释。" },
            new() { Content = "<!---->" },
            new() { IsUser = true, Content = "那接下来呢？" },
            new() { Content = "接下来的步骤。" }
        ];
        Assert.That(AssistantReply.FindAnswer(messages, 0), Is.EqualTo((4, 6)));
        Assert.That(AssistantReply.FindAnswer(messages, 8), Is.EqualTo((8, 8)));
        messages[6] = new ChatMessage { Content = "更正后的回答。<!---->" };
        Assert.That(AssistantReply.FindAnswer(messages, 0), Is.EqualTo((6, 6)));
    }

    [Test]
    public void FormatsAnswerWithoutExecutingModelMarkup()
    {
        AssistantReply reply = new("""
            先打开**设置**。

            1. 选择 `角色`。
            2. 输入名称。

            <script>alert(1)</script>
            ![图片](https://example.org/image)
            [链接](javascript:alert(1))<!--内部注释-->
            """, false);
        string html = reply.Html.Value;
        Assert.That(html, Does.Contain("<strong>设置</strong>").And.Contain("<ol>").And.Contain("<code>角色</code>"));
        Assert.That(html, Does.Not.Contain("内部注释").And.Not.Contain("<script").And.Not.Contain("<img").And.Not.Contain("<a "));
    }

    [TestCase("我查一下。<DeveloperTools/><!---->", true, "我查一下。")]
    [TestCase("核对设置。<!--注释--><Run command='list'>脚本</Run>", true, "核对设置。")]
    [TestCase("<Run command='list'>脚本</Run>", true, null)]
    [TestCase("示例：`<DeveloperTools/>`", false, null)]
    [TestCase("已查到结果。<!---->", false, null)]
    public void DistinguishesToolCallsFromAnswers(string text, bool isToolCall, string? note)
    {
        AssistantReply reply = new(text, false);
        Assert.That(reply.IsToolCall, Is.EqualTo(isToolCall));
        Assert.That(reply.ToolNote, Is.EqualTo(note));
    }

    [Test]
    public void ProgressShowsOnlyTheLatestModelExcerptUntilTheAnswerArrives()
    {
        ChatMessage message = new() { IsInputting = true };
        AssistantReply empty = new(message.Content, false);
        Assert.That(empty.GetStage(message, false), Is.EqualTo("等待模型回复"));
        Assert.That(empty.GetExcerpt(message, null), Is.Null);
        Assert.That(empty.GetStage(message, true), Is.EqualTo("已收到工具结果，等待模型回复"));
        message.AppendReasoning("正在核对语音设置");
        message.IsReasoning = true;
        Assert.That(empty.GetStage(message, false), Is.EqualTo("正在思考"));
        Assert.That(empty.GetExcerpt(message, null), Is.EqualTo("正在核对语音设置"));
        message.AppendReasoning(new string('字', 160) + "🎤" + new string('文', 155) + "最新片段");
        string? excerpt = empty.GetExcerpt(message, null);
        Assert.That(excerpt, Does.StartWith("…文").And.EndWith("最新片段").And.Not.Contain("语音设置"));
        message.IsReasoning = false;
        message.AppendContent("回答");
        AssistantReply answer = new(message.Content, false);
        Assert.That(answer.GetStage(message, false), Is.EqualTo("正在回答"));
        Assert.That(answer.GetExcerpt(message, null), Is.Null);
        message.AppendContent("<DeveloperTools/>");
        AssistantReply tool = new(message.Content, false);
        Assert.That(tool.GetStage(message, false), Is.EqualTo("正在调用工具"));
        message.IsInputting = false;
        Assert.That(tool.GetStage(message, false), Is.EqualTo("等待工具返回"));
        Assert.That(tool.GetExcerpt(message, null), Is.EqualTo("回答"));
        Assert.That(empty.GetExcerpt(new ChatMessage { IsInputting = true }, tool), Is.EqualTo("回答"));
    }

    [Test]
    public void ReviewJsonStaysSeparateFromMarkdown()
    {
        const string json = """[{"Number":1,"Body":"更新内容"}]""";
        string text = $"**有一处重复。**\n{MemoryReview.Marker}\n{json}<!---->";
        AssistantReply reply = new(text, true);
        Assert.That(reply.Html.Value, Does.Contain("<strong>").And.Not.Contain("更新内容"));
        Assert.That(reply.Suggestions, Is.EqualTo(json));
        Assert.That(new AssistantReply(text, false).Text, Does.Contain(MemoryReview.Marker));
    }

    static ServiceProvider CreateProvider()
    {
        string root = Path.Combine(Path.GetTempPath(), "alife-assistant-test-" + Guid.NewGuid().ToString("N"));
        TestPaths paths = new(root);
        Directory.CreateDirectory(paths.StorageFolderPath);
        Directory.CreateDirectory(paths.RuntimeFolderPath);
        Directory.CreateDirectory(paths.TempFolderPath);
        ServiceCollection services = new();
        services.AddSingleton<IAlifeFoundation>(paths);
        services.AddAlifeFramework();
        ServiceProvider provider = services.BuildServiceProvider();
        provider.InitAlifeFoundation();
        return provider;
    }

    [Test]
    public async Task GettingStartedFollowsTheCurrentCharacter()
    {
        using ServiceProvider provider = CreateProvider();
        StorageSystem storage = provider.GetRequiredService<StorageSystem>();
        CharacterSystem characters = provider.GetRequiredService<CharacterSystem>();
        ChatActivitySystem activities = provider.GetRequiredService<ChatActivitySystem>();
        await AssistantService.Initialize(characters, storage);
        await using AssistantService assistant = new(provider.GetRequiredService<ModuleSystem>(),
            DispatchProxy.Create<IAlifeApplication, TestApplication>(), characters, activities, new ChatMessageStatistics(activities, storage));
        Assert.That(assistant.NextStep(null), Does.Contain("驾驶员").And.Contain("机甲").And.Contain("搭配"));
        Character role = characters.CreateCharacter("新伙伴");
        Assert.That(assistant.DescribeContext(null, "", true), Does.Not.Contain("入门提示").And.Not.Contain("创建角色"));
        Assert.That(assistant.NextStep(role), Does.Contain("语言模型"));
        role.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        Assert.That(assistant.NextStep(role), Does.Contain("激活角色"));
        await activities.Activate(role);
        try
        {
            Assert.That(assistant.NextStep(role), Does.Contain("功能检视"));
            Assert.That(assistant.DescribeContext(role, "", true), Does.Contain("在线").And.Contain("助手测试模型").And.Contain("已加载的功能"));
            Assert.That(assistant.DescribeContext(role, "", false), Does.Not.Contain("已加载的功能"));
        }
        finally
        {
            await activities.Deactivate(role);
        }
    }

    [Test]
    public async Task OfflineReviewChangesOnlyConfirmedSummariesAndBacksUpOriginalHistory()
    {
        using ServiceProvider provider = CreateProvider();
        StorageSystem storage = provider.GetRequiredService<StorageSystem>();
        CharacterSystem characters = provider.GetRequiredService<CharacterSystem>();
        ChatActivitySystem activities = provider.GetRequiredService<ChatActivitySystem>();
        Character role = characters.CreateCharacter("离线角色");
        role.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        string path = storage.GetObjectAbsolutePath($"{role.StorageKey}/Memory/History");
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        Assert.ThrowsAsync<InvalidOperationException>(() => MemoryReview.OpenAsync(role, activities, storage));
        Assert.That(File.Exists(path), Is.False);

        const string title = "[记忆存档(1-测试)]\r\n";
        MemoryStorage archives = new(directory);
        MemoryIndex key = new(1, "测试");
        await archives.SaveAsync(key, "原始存档");
        MemoryManager manager = new(null!, directory, 10, 5, 2);
        ChatHistory history = new();
        history.AddUserMessage(title + "用户原话");
        history.AddAssistantMessage("普通回复");
        manager.SaveHistory(history);
        Assert.ThrowsAsync<InvalidOperationException>(() => MemoryReview.OpenAsync(role, activities, storage));
        history.AddAssistantMessage(title + "重复内容");
        history.AddAssistantMessage("[记忆存档(2-保留)]\n未选中");
        manager.SaveHistory(history);
        byte[] original = await File.ReadAllBytesAsync(path);
        MemoryReview review = await MemoryReview.OpenAsync(role, activities, storage);
        Assert.That(review.IsOffline, Is.True);
        Assert.That(review.DescribeArchives(), Does.Contain("重复内容").And.Not.Contain("用户原话").And.Not.Contain("普通回复"));
        const string changes = """[{"Number":1,"Body":"合并后"}]""";
        review.Preview(changes);
        Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(original));
        Assert.That(review.BackupPath, Is.Null);

        await File.AppendAllTextAsync(path, "\n");
        Assert.ThrowsAsync<InvalidOperationException>(() => review.ApplyAsync(characters, activities, storage));
        Assert.That(review.BackupPath, Is.Null);
        Assert.That((await File.ReadAllBytesAsync(path)).Length, Is.EqualTo(original.Length + 1));
        MemoryReview stale = await MemoryReview.OpenAsync(role, activities, storage);
        stale.Preview(changes);
        await activities.Activate(role);
        Assert.ThrowsAsync<InvalidOperationException>(() => stale.ApplyAsync(characters, activities, storage));
        await activities.Deactivate(role);

        review = await MemoryReview.OpenAsync(role, activities, storage);
        review.Preview(changes);
        original = await File.ReadAllBytesAsync(path);
        await review.ApplyAsync(characters, activities, storage);
        Assert.That(activities.IsActivated(role), Is.False);
        Assert.That(await File.ReadAllBytesAsync(review.BackupPath!), Is.EqualTo(original));
        Assert.That(await archives.LoadAsync(key), Is.EqualTo("原始存档"));
        ChatHistory restored = new();
        manager.LoadHistory(restored);
        Assert.That(restored.Select(item => item.Content), Is.EqualTo(new[] {
            title + "用户原话", "普通回复", title + "合并后", "[记忆存档(2-保留)]\n未选中"
        }));
        Assert.That(manager.GetMemoryMetaData(restored[2]), Is.EqualTo(manager.GetMemoryMetaData(history[2])));
        Assert.ThrowsAsync<InvalidOperationException>(() => review.ApplyAsync(characters, activities, storage));
    }

    [Test]
    public async Task ReorganizesRelatedArchivesAcrossLevelsAndPreservesEverySource()
    {
        using ServiceProvider provider = CreateProvider();
        StorageSystem storage = provider.GetRequiredService<StorageSystem>();
        CharacterSystem characters = provider.GetRequiredService<CharacterSystem>();
        ChatActivitySystem activities = provider.GetRequiredService<ChatActivitySystem>();
        Character role = characters.CreateCharacter("重整测试");
        string path = storage.GetObjectAbsolutePath($"{role.StorageKey}/Memory/History");
        string directory = Path.GetDirectoryName(path)!;
        MemoryManager manager = new(null!, directory, 10, 5, 2);
        MemoryStorage archives = new(directory);
        MemoryIndex child = new(1, "约定-旧");
        string original = "【user】：\n我和小雨约好周六打球。\n\n";
        await archives.SaveAsync(child, original);
        await archives.SaveAsync(new(1, "无关"), "已经移除的私人记录");
        const string parent = "【assistant】：\r\n[记忆存档(1-约定-旧)]\r\n聊过运动。\r\n\r\n【user】：\n[记忆存档(1-无关)]\n引用。";
        ChatHistory history = new();
        await manager.WriteMemory(history, new(2, "往事"), "聊过运动。", parent);
        await manager.WriteMemory(history, new(1, "近况"), "认识小雨。", "【user】：\n小雨改成周日打球，还喜欢草莓。");
        history.AddUserMessage("未归档的私人对话");
        manager.SaveHistory(history);
        byte[] originalHistory = await File.ReadAllBytesAsync(path);
        MemoryReview review = await MemoryReview.OpenAsync(role, activities, storage, reorganize: true);
        Assert.That(review.DescribeArchives(), Does.Contain(directory).And.Contain("认识小雨")
            .And.Not.Contain("周六打球").And.Not.Contain("喜欢草莓")
            .And.Not.Contain("已经移除的私人记录").And.Not.Contain("未归档的私人对话"));

        review.Preview("""[{"Title":"小雨","Body":"周日打球。","Sources":[2]}]""");
        Assert.That(review.Changes.Single().Number, Is.EqualTo(2));
        foreach (string invalid in new[] { "", "1,3", "1,1,2", "0,2" })
        {
            review.Preview($$"""[{"Title":"小雨","Body":"周日打球。","Sources":[{{invalid}}]}]""");
            Assert.That(review.Error, Is.Not.Null);
            Assert.That(review.Changes, Is.Empty);
        }
        review.Preview("""
            [{"Title":"小雨和我的约定","Body":"打球从周六改到周日。","Sources":[2,1]},
             {"Title":"小雨的喜好","Body":"小雨喜欢草莓。","Sources":[2]}]
            """);
        Assert.That(review.Changes, Has.Count.EqualTo(2));
        Assert.That(review.Error, Is.Null);
        Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(originalHistory));
        Assert.That(review.BackupPath, Is.Null);
        await review.ApplyAsync(characters, activities, storage);
        Assert.That(await File.ReadAllBytesAsync(review.BackupPath!), Is.EqualTo(originalHistory));
        ChatHistory restored = new();
        manager.LoadHistory(restored);
        Assert.That(restored[0].Content, Does.StartWith("[记忆存档(2-往事)]").And.Contain("详见存档 1-近况"));
        Assert.That(restored[1].Content, Does.StartWith("[记忆存档(1-近况)]").And.Contain("周六改到周日")
            .And.Contain("2-往事").And.Contain("小雨喜欢草莓"));
        Assert.That(restored[2].Content, Is.EqualTo("未归档的私人对话"));
        Assert.That(await archives.LoadAsync(new(2, "往事")), Is.EqualTo(parent));
        Assert.That(await archives.LoadAsync(child), Is.EqualTo(original));
        Assert.That(activities.IsActivated(role), Is.False);
    }

    [Test]
    public async Task AssistantCanExploreUnindexedMemoryWithoutAnAutomaticModelCall()
    {
        using ServiceProvider provider = CreateProvider();
        StorageSystem storage = provider.GetRequiredService<StorageSystem>();
        CharacterSystem characters = provider.GetRequiredService<CharacterSystem>();
        ChatActivitySystem activities = provider.GetRequiredService<ChatActivitySystem>();
        await AssistantService.Initialize(characters, storage);
        await using AssistantService assistant = new(provider.GetRequiredService<ModuleSystem>(),
            DispatchProxy.Create<IAlifeApplication, TestApplication>(), characters, activities, new ChatMessageStatistics(activities, storage));
        assistant.Character.Modules.Clear();
        assistant.Character.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        Character role = characters.CreateCharacter("没有索引的角色");
        string path = storage.GetObjectAbsolutePath($"{role.StorageKey}/Memory/History");
        string directory = Path.GetDirectoryName(path)!;
        await new MemoryStorage(directory).SaveAsync(new(1, "日记"), "旧日记原文");
        MemoryReview review = await MemoryReview.OpenAsync(role, activities, storage, reorganize: true);
        await assistant.StartAsync(AssistantTask.Memory, review);
        ChatBot bot = assistant.Activity!.ChatBot;
        Assert.That(((TestLanguageModel)bot.LanguageModel!).Request, Is.Empty);
        Assert.That(bot.ChatHistory[1].Content, Does.Contain("自由查阅").And.Contain("已加载的全部设备工具")
            .And.Not.Contain("禁止操作设备").And.Not.Contain("不另查文件"));
        Assert.That(bot.ChatHistory[^1].Content, Does.Contain(directory).And.Not.Contain("旧日记原文"));
        Assert.That(File.Exists(path), Is.False);
        Assert.That(activities.IsActivated(role), Is.False);
    }

    [Test]
    public async Task PersistentIdentitySharedActivityDefaultToolsAndReview()
    {
        using ServiceProvider provider = CreateProvider();
        _ = typeof(ExecutionService).Assembly.GetTypes();
        _ = typeof(DeveloperService).Assembly.GetTypes();
        _ = typeof(MemoryService).Assembly.GetTypes();
        _ = typeof(XmlFunctionCaller).Assembly.GetTypes();
        _ = typeof(MessageFilterService).Assembly.GetTypes();

        StorageSystem storage = new();
        CharacterSystem characters = new(storage);
        ConfigurationSystem configurations = new(storage);
        ModuleSystem modules = new(storage);
        ChatActivitySystem activities = new(storage, configurations, characters, modules, provider);
        ChatMessageStatistics statistics = new(activities, storage);
        IAlifeApplication app = DispatchProxy.Create<IAlifeApplication, TestApplication>();
        activities.InjectedObjects.Add(app);

        Character ordinary = characters.CreateCharacter("Alife 小助手");
        ordinary.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        await characters.SaveCharacter(ordinary);
        await AssistantService.Initialize(characters, storage);
        await AssistantService.Initialize(characters, storage);
        await using AssistantService assistant = new(modules, app, characters, activities, statistics);

        Character role = assistant.Character;
        Assert.That(characters.GetAllCharacters(), Is.EqualTo(new[] { ordinary, role }));
        Assert.That(ordinary.Owner, Is.Null);
        Assert.That(role.Name, Is.Not.EqualTo(ordinary.Name));
        Assert.That(role.Owner, Is.EqualTo("Alife.Function.Assistant"));
        Assert.That(role.StorageKey, Is.EqualTo($"Character/{role.Name}"));

        Assert.That(((MessageFilterServiceConfig)configurations.GetConfiguration(typeof(MessageFilterService), role.StorageKey)).MessageAppend, Is.Empty);
        Assert.That(((XmlFunctionCallerConfig)configurations.GetConfiguration(typeof(XmlFunctionCaller), role.StorageKey)).DialogueExample,
            Does.Contain("普通咨询直接回答"));

        string currentPrompt = role.Prompt;
        string description = role.Description;
        string[] required = role.Modules.ToArray();
        role.Prompt = "用户自定义助手人设";
        role.Description = "临时简介";
        role.Modules.Clear();
        role.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        role.Modules.Add(ModuleSystem.GetModuleId(typeof(CustomTool)));
        configurations.SetConfigurationJson(typeof(MessageFilterService), """{"MessageAppend":"自定义配置"}""", role.StorageKey);
        await characters.SaveCharacter(role);
        await AssistantService.Initialize(characters, storage);
        CharacterSystem reloaded = new(storage);
        Character restored = reloaded.GetAllCharacters().Single(item => item.Owner == AssistantService.Owner);
        Assert.That(restored.Name, Is.EqualTo(role.Name));
        Assert.That(restored.StorageKey, Is.EqualTo(role.StorageKey));
        Assert.That(restored.Prompt, Is.EqualTo(currentPrompt));
        Assert.That(restored.Description, Is.EqualTo(description));
        Assert.That(restored.Modules, Is.EquivalentTo(required.Append(ModuleSystem.GetModuleId(typeof(TestLanguageModel)))
            .Append(ModuleSystem.GetModuleId(typeof(CustomTool)))));
        Assert.That(((MessageFilterServiceConfig)configurations.GetConfiguration(typeof(MessageFilterService), role.StorageKey)).MessageAppend,
            Is.EqualTo("自定义配置"));
        Assert.That(assistant.HasModel, Is.True);

        ChatActivity direct = (await activities.Activate(role))!;
        Assert.That(direct.Container.Instances.OfType<ExecutionService>().Single().IsAwaked, Is.True);
        Assert.That(direct.Container.Instances.OfType<CustomTool>().Single().IsAwaked, Is.True);
        Assert.That(direct.ChatBot.ChatHistory.Any(item => item.Content?.Contains("已加载的全部设备工具") == true), Is.False);
        await activities.Deactivate(role);
        ChatActivity target = (await activities.Activate(ordinary))!;
        string saved = File.ReadAllText(storage.GetObjectAbsolutePath($"{role.StorageKey}/index"));

        try
        {
            await assistant.StartAsync(AssistantTask.GettingStarted, null);
            ChatActivity first = assistant.Activity!;
            Assert.That(activities.GetChatActivity(role), Is.SameAs(first));
            Assert.That(activities.GetAllChatActivities(), Has.Member(target));
            Assert.That(first.Container.Instances.OfType<ExecutionService>().Single().IsAwaked, Is.True);
            Assert.That(first.Container.Instances.OfType<CustomTool>().Single().IsAwaked, Is.True);
            Assert.That(first.Container.Instances.OfType<DeveloperService>().Single().IsAwaked, Is.False, "未开启 MCP 时不应接通开发者工具");

            // 保存时框架会重写首条人设，单独的会话提示仍应保留。
            await characters.SaveCharacter(role);
            assistant.Send("可见消息", "[模型上下文]\n");
            await WaitFor(() => assistant.GetMessages().Length == 2 && assistant.GetMessages()[^1].IsInputting == false);
            Assert.That(assistant.GetMessages()[0].Content, Is.EqualTo("可见消息"));
            Assert.That(assistant.GetMessages()[1].Content, Is.EqualTo("测试回复"));
            (AuthorRole Role, string? Content)[] request = ((TestLanguageModel)first.ChatBot.LanguageModel!).Request;
            Assert.That(request[0].Role, Is.EqualTo(AuthorRole.System));
            Assert.That(request[0].Content, Does.Contain(currentPrompt).And.Not.Contain(AssistantTask.All[0].Guide));
            string[] readme = File.ReadAllLines(Path.Combine(TestContext.CurrentContext.TestDirectory, "README.md"));
            Assert.That(request[0].Content, Does.Contain(readme.Single(line => line.StartsWith("# Alife - ")))
                .And.Contain(readme.Single(line => line.StartsWith("- 深度自由扩展："))));
            Assert.That(request[0].Content, Does.Contain("赛博生命").And.Contain("AI 是驾驶员").And.Contain("机甲")
                .And.Contain("官方").And.Contain("同一个 AI"));
            Assert.That(request[1].Role, Is.EqualTo(AuthorRole.System));
            Assert.That(request[1].Content, Does.Contain("已加载的全部设备工具").And.Contain(AssistantTask.GettingStarted.Guide)
                .And.Not.Contain("允许操作设备").And.Not.Contain("未授权操作设备"));
            Assert.That(request[1].Content, Does.Contain("用户明确交代的任务直接执行").And.Contain("破坏性或对外操作前")
                .And.Contain("等用户明确确认").And.Not.Contain("等用户逐项确认"));
            Assert.That(request[1].Content, Does.Contain("Markdown"));
            Assert.That(AssistantTask.GettingStarted.Question, Is.EqualTo("第一次用，这个咋玩？"));
            Assert.That(request[1].Content, Does.Contain("搭配").And.Not.Contain("让他挑").And.Not.Contain("玩法引导员"));
            Assert.That(request.Count(item => item.Content?.Contains(AssistantTask.All[0].Guide) == true), Is.EqualTo(1));
            Assert.That(request.Skip(2).Any(item => item.Role == AuthorRole.User &&
                item.Content?.Contains("[模型上下文]\n可见消息") == true), Is.True);
            Assert.That(statistics.GetMessages(ordinary.Name), Is.Empty);
            // 模拟插件卸载时，侧栏组件也在释放同一活动。
            Task? closing = null;
            int stops = 0;
            void OnDeactivating(ChatActivity activity)
            {
                if (activity == first && ++stops == 1)
                    closing = assistant.DisposeAsync().AsTask();
            }
            activities.Deactivating += OnDeactivating;
            await AssistantService.Uninitialize(characters, activities, statistics);
            activities.Deactivating -= OnDeactivating;
            await closing!;
            await AssistantService.Initialize(characters, storage);
            Assert.That(stops, Is.EqualTo(1));
            Assert.That(statistics.GetMessages(role.Name), Is.Empty);
            Assert.That(activities.GetChatActivity(role), Is.Null);
            Assert.That(activities.GetChatActivity(ordinary), Is.SameAs(target));
            Assert.That(assistant.GetMessages(), Is.Empty);

            await assistant.StartAsync(null, null);
            ChatActivity second = assistant.Activity!;
            Assert.That(second.Container.Instances.OfType<ExecutionService>().Single().IsAwaked, Is.True);
            Assert.That(second.Container.Instances.OfType<XmlFunctionCaller>().Single().HandlerTable.GetAllHandlers()
                .Select(handler => handler.Name), Does.Contain(nameof(ExecutionService)));
            Assert.That(second.ChatBot.ChatHistory[1].Content, Does.Contain("已加载的全部设备工具"));
            Assert.That(second.ChatBot.ChatHistory[0].Content, Does.Contain("AI 是驾驶员").And.Contain("全插件框架"));
            Assert.That(second.ChatBot.ChatHistory.Any(item => item.Content?.Contains(AssistantTask.All[0].Guide) == true), Is.False);
            Assert.That(File.ReadAllText(storage.GetObjectAbsolutePath($"{role.StorageKey}/index")), Is.EqualTo(saved));
            await assistant.DisposeAsync();

            // 记忆审校仍按角色配置加载模块，任务提示明确限制为只读。
            role.Modules.Add(ModuleSystem.GetModuleId(typeof(MemoryService)));
            await characters.SaveCharacter(role);
            saved = File.ReadAllText(storage.GetObjectAbsolutePath($"{role.StorageKey}/index"));
            await target.ChatBot.EditChatHistoryAsync(thread => {
                thread.ChatHistory.AddAssistantMessage("[记忆存档(1-测试)]\n重复内容。");
                return Task.CompletedTask;
            }, "测试原始记忆");
            MemoryReview review = await MemoryReview.OpenAsync(ordinary, activities, storage);
            Assert.That(review.IsOffline, Is.False);
            await assistant.StartAsync(AssistantTask.Memory, review);
            ChatActivity reviewActivity = assistant.Activity!;
            Assert.That(reviewActivity.Container.Instances.OfType<ExecutionService>().Single().IsAwaked, Is.True);
            Assert.That(reviewActivity.Container.Instances.OfType<MemoryService>().Single().IsAwaked, Is.True);
            Assert.That(reviewActivity.ChatBot.ChatHistory[1].Content, Does.Contain("不另查文件").And.Contain(AssistantTask.Memory.Guide)
                .And.Not.Contain("已加载的全部设备工具"));
            Assert.That(reviewActivity.ChatBot.ChatHistory[^1].Role, Is.EqualTo(AuthorRole.User));
            Assert.That(reviewActivity.ChatBot.ChatHistory[^1].Content, Does.Contain("重复内容"));
            Assert.That(target.ChatBot.ChatHistory[^1].Content, Does.Contain("重复内容"));

            review.Preview("""[{"Number":1,"Body":"精简内容。"}]""");
            Assert.That(review.Changes, Has.Count.EqualTo(1));
            Assert.That(target.ChatBot.ChatHistory[^1].Content, Does.Contain("重复内容"));
            await review.ApplyAsync(characters, activities, storage);
            Assert.That(target.ChatBot.ChatHistory[^1].Content, Is.EqualTo("[记忆存档(1-测试)]\n精简内容。"));
            Assert.That(File.Exists(review.BackupPath), Is.True);
            Assert.That(File.ReadAllText(storage.GetObjectAbsolutePath($"{role.StorageKey}/index")), Is.EqualTo(saved));
            await assistant.DisposeAsync();
            Assert.That(activities.GetChatActivity(role), Is.Null);
            Assert.That(activities.GetChatActivity(ordinary), Is.SameAs(target));
        }
        finally
        {
            await assistant.DisposeAsync();
            await activities.Deactivate(ordinary);
        }
    }

    static async Task WaitFor(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (condition() == false && DateTime.UtcNow < deadline)
            await Task.Delay(25);
        Assert.That(condition(), Is.True);
    }

    public class TestApplication : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch {
            "get_AlifeMcpServer" => null,
            _ => throw new NotSupportedException(method.Name)
        };
    }

    sealed class TestPaths(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.2";
        public string StorageFolderPath => Path.Combine(root, "Storage");
        public string RuntimeFolderPath => Path.Combine(root, "Runtime");
        public string TempFolderPath => Path.Combine(root, "Temp");
    }
}
