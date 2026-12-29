using Alife.Function.Memory;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using Newtonsoft.Json;

namespace Alife.Test.Memory;

[TestFixture]
public class MemoryManagerTests
{
    [Test]
    public async Task PrepareCompression_TemporaryAttachmentCleanup_DoesNotInvalidateModelInput()
    {
        ChatHistory history = new();
        history.AddUserMessage("提问");
        history.AddAssistantMessage("回答");
        ImageContent temporary = new(new Uri("https://example.invalid/temporary.png"));
        history[0].Items.Add(temporary);
        FakeCompressor compressor = new(input => {
            Assert.That(input, Has.Count.EqualTo(2));
            using IEnumerator<KernelContent> items = input[0].Items.AsEnumerable().GetEnumerator();
            Assert.That(items.MoveNext(), Is.True);
            Assert.That(history[0].Items.Remove(temporary), Is.True);
            Assert.That(items.MoveNext(), Is.True);
            Assert.That(items.Current, Is.SameAs(temporary));
        });
        MemoryManager manager = new(compressor, TestContext.CurrentContext.WorkDirectory, 2, 2, 1);

        Func<Task<MemoryCompressionPlan?>> compress = manager.PrepareCompression(history)!;
        history.AddUserMessage("后续消息");
        MemoryCompressionPlan? plan = await compress();

        Assert.That(plan!.HeadAnchor, Is.SameAs(history[0]));
        Assert.That(plan.TailAnchor, Is.SameAs(history[1]));
        Assert.That(history[0].Items, Has.Count.EqualTo(1));
    }

    [TestCase(0)]
    [TestCase(5)]
    public async Task Apply_OriginalMessageReplacedDuringCompression_SkipsStalePlan(int index)
    {
        await RunCore(history => {
            for (int i = 0; i < 8; i++) history.AddRaw($"消息{i}");
        }, async (manager, history) => {
            Func<Task<MemoryCompressionPlan?>> compress = manager.PrepareCompression(history)!;
            history[index] = new ChatMessageContent(AuthorRole.User, "替换后的消息");
            MemoryCompressionPlan plan = (await compress())!;

            await manager.Apply(history, plan);

            Assert.That(history, Has.Count.EqualTo(8));
            Assert.That(history[index].Content, Is.EqualTo("替换后的消息"));
            MemoryIndex archive = new MemoryMeta(plan.NewLevel, plan.StartTime, plan.EndTime).ToMemoryIndex();
            Assert.That(await manager.ReadMemory(archive), Is.Null);
        });
    }

    [Test]
    public async Task AnalyzeApply_InverseRegion_WithMultiplePriorLowLevels_Consolidates()
    {
        await RunCore(history => {
            for (int i = 0; i < 5; i++) history.AddRaw($"原始消息{i}");
            history.AddArchive("高级别存档(乱序)", 2, "高级别内容");
            history.AddRaw("逆序之后的普通消息A");
            history.AddRaw("逆序之后的普通消息B");
        }, async (manager, history) => {
            MemoryCompressionPlan? plan = await manager.Analyze(history);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan!.InsertIndex, Is.EqualTo(0));
            Assert.That(plan.RemoveCount, Is.EqualTo(5));
            Assert.That(plan.NewLevel, Is.EqualTo(2));
            Assert.That(plan.Summary, Is.Not.Null);
            Assert.That(plan.HeadAnchor, Is.SameAs(history[0]));
            Assert.That(plan.TailAnchor, Is.SameAs(history[4]));
            for (int i = 0; i < 5; i++)
                Assert.That(plan.FullContent, Does.Contain($"原始消息{i}"));

            await manager.Apply(history, plan);

            Assert.That(history.Count, Is.EqualTo(4));
            await AssertArchive(manager, history, 0, new MemoryMeta(2, plan.StartTime, plan.EndTime),
                plan.Summary!.Trim(), plan.FullContent);
            Assert.That(await manager.Analyze(history), Is.Null);
        });
    }

    [TestCase("  单独的低级别消息\n")]
    [TestCase("[记忆存档(1-示例)]\n普通消息里引用的标签")]
    public async Task AnalyzeApply_InverseRegion_SinglePriorRaw_PreservesOriginalContent(string original)
    {
        await RunCore(history => {
            history.AddRaw(original);
            history.AddArchive("高级别存档(乱序)", 2, "高级别具体内容");
            history.AddRaw("之后的消息");
        }, async (manager, history) => {
            MemoryMeta originalMeta = manager.GetMemoryMetaData(history[0]);
            MemoryMeta successorMeta = manager.GetMemoryMetaData(history[1]);
            MemoryCompressionPlan? plan = await manager.Analyze(history);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan!.Summary, Is.Null);
            Assert.That(plan.RemoveCount, Is.EqualTo(1));
            Assert.That(plan.NewLevel, Is.EqualTo(2));

            await manager.Apply(history, plan);

            Assert.That(history.Count, Is.EqualTo(3));
            await AssertArchive(manager, history, 0, originalMeta with { Level = 2 }, original.Trim(), original);
            Assert.That(await manager.ReadMemory(successorMeta.ToMemoryIndex()), Is.EqualTo("高级别具体内容"));
            Assert.That(await manager.Analyze(history), Is.Null);
        });
    }

    [TestCase(null)]
    [TestCase("自定义记忆")]
    public async Task AnalyzeApply_InverseRegion_SinglePriorArchive_PreservesStoredContent(string? name)
    {
        const string fullContent = "存档完整原文\n包括摘要未提及的信息";
        await RunCore(history => {
            history.AddArchive("  旧摘要  ", 1, fullContent, name);
            history.AddArchive("更高级别的存档", 3, "高级别内容");
            history.AddRaw("后续消息");
        }, async (manager, history) => {
            MemoryMeta originalMeta = manager.GetMemoryMetaData(history[0]);
            MemoryIndex oldIndex = new(1, name ?? originalMeta.ToMemoryIndex().Name);
            string oldTag = MemoryManager.GetMemoryTag(oldIndex);
            Assert.That(history[0].Content, Does.StartWith(oldTag));
            Assert.That(await manager.ReadMemory(oldIndex), Is.EqualTo(fullContent));
            MemoryCompressionPlan? plan = await manager.Analyze(history);
            Assert.That(plan, Is.Not.Null);
            Assert.That(plan!.Summary, Is.Null);
            Assert.That(plan.NewLevel, Is.EqualTo(3));

            await manager.Apply(history, plan);

            Assert.That(history.Count, Is.EqualTo(3));
            await AssertArchive(manager, history, 0, originalMeta with { Level = 3 }, "旧摘要", fullContent);
            Assert.That(await manager.ReadMemory(oldIndex), Is.EqualTo(fullContent));
            Assert.That(await manager.Analyze(history), Is.Null);
        });
    }

    [Test]
    public async Task Analyze_NormalMonotonic_DoesNotMisTrigger()
    {
        await RunCore(history => {
            history.AddArchive("一级存档", 1, "一级具体内容");
            history.AddRaw("普通消息1");
            history.AddRaw("普通消息2");
        }, async (manager, history) => {
            Assert.That(await manager.Analyze(history), Is.Null);
            Assert.That(history.Count, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task AnalyzeApply_HeavilyReversed_ConvergesAndPreservesMessages()
    {
        await RunCore(history => {
            history.AddRaw("消息0");
            history.AddArchive("存档-3级(逆序)", 3, "三级具体内容");
            history.AddRaw("消息1");
            history.AddArchive("存档-2级(逆序)", 2, "二级具体内容");
            history.AddRaw("消息2");
            history.AddRaw("消息3");
        }, async (manager, history) => {
            MemoryMeta firstMeta = manager.GetMemoryMetaData(history[0]);
            MemoryMeta secondMeta = manager.GetMemoryMetaData(history[2]);

            MemoryCompressionPlan? first = await manager.Analyze(history);
            Assert.That(first, Is.Not.Null);
            await manager.Apply(history, first!);
            await AssertArchive(manager, history, 0, firstMeta with { Level = 3 }, "消息0", "消息0");

            MemoryCompressionPlan? second = await manager.Analyze(history);
            Assert.That(second, Is.Not.Null);
            await manager.Apply(history, second!);
            await AssertArchive(manager, history, 2, secondMeta with { Level = 2 }, "消息1", "消息1");

            Assert.That(history.Count, Is.EqualTo(6));
            Assert.That(history.Select(message => manager.GetMemoryMetaData(message).Level),
                Is.EqualTo(new[] { 3, 3, 2, 2, 0, 0 }));
            Assert.That(await manager.Analyze(history), Is.Null);
        });
    }

    [Test]
    public async Task Apply_MissingArchiveContent_FailsWithoutChangingHistory()
    {
        await RunCore(history => {
            history.AddArchive("旧摘要", 1, null, "缺失的存档");
            history.AddArchive("更高级别存档", 2, "真实存档内容");
        }, async (manager, history) => {
            string? oldContent = history[0].Content;
            MemoryMeta oldMeta = manager.GetMemoryMetaData(history[0]);
            MemoryCompressionPlan? plan = await manager.Analyze(history);
            Assert.That(plan, Is.Not.Null);

            Assert.ThrowsAsync<FileNotFoundException>(async () => await manager.Apply(history, plan!));

            Assert.That(history[0].Content, Is.EqualTo(oldContent));
            Assert.That(manager.GetMemoryMetaData(history[0]), Is.EqualTo(oldMeta));
            Assert.That(await manager.ReadMemory((oldMeta with { Level = 2 }).ToMemoryIndex()), Is.Null);
        });
    }

    [TestCase("没有标签的旧摘要")]
    [TestCase("[记忆存档(2-错误等级)]\n旧摘要")]
    public async Task Apply_InvalidArchiveTag_FailsWithoutChangingHistory(string invalidSummary)
    {
        await RunCore(history => {
            history.AddArchive("旧摘要", 1, "原始存档具体内容");
            history.AddArchive("更高级别存档", 3, "高级别存档具体内容");
        }, async (manager, history) => {
            MemoryMeta oldMeta = manager.GetMemoryMetaData(history[0]);
            history[0].Content = invalidSummary;
            MemoryCompressionPlan? plan = await manager.Analyze(history);
            Assert.That(plan, Is.Not.Null);

            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.Apply(history, plan!));

            Assert.That(history[0].Content, Is.EqualTo(invalidSummary));
            Assert.That(manager.GetMemoryMetaData(history[0]), Is.EqualTo(oldMeta));
            Assert.That(await manager.ReadMemory(oldMeta.ToMemoryIndex()), Is.EqualTo("原始存档具体内容"));
            Assert.That(await manager.ReadMemory((oldMeta with { Level = 3 }).ToMemoryIndex()), Is.Null);
        });
    }

    [TestCase("普通消息", "普通消息")]
    [TestCase("  ", "")]
    [TestCase("[记忆存档(1-旧)]\n摘要引用[记忆存档(1-旧)]", "摘要引用[记忆存档(1-旧)]")]
    public void RemoveMemoryTag_OnlyRemovesLeadingTag(string text, string expected)
    {
        Assert.That(MemoryManager.RemoveMemoryTag(text), Is.EqualTo(expected));
    }

    static async Task AssertArchive(MemoryManager manager, ChatHistory history, int index, MemoryMeta meta,
        string summary, string content)
    {
        Assert.That(manager.GetMemoryMetaData(history[index]), Is.EqualTo(meta));
        MemoryIndex memoryIndex = meta.ToMemoryIndex();
        Assert.That(history[index].Content, Is.EqualTo(MemoryManager.GetMemoryTag(memoryIndex) + "\n" + summary));
        Assert.That(manager.FindMemory(history, memoryIndex), Is.SameAs(history[index]));
        Assert.That(await manager.ReadMemory(memoryIndex), Is.EqualTo(content));
    }

    static MemoryManager CreateManager(string storagePath) =>
        new(new FakeCompressor(), storagePath, compressionThreshold: 8, compressionCount: 6, maxCompressionLevel: 8);

    static async Task RunCore(Action<HistoryBuilder> setup, Func<MemoryManager, ChatHistory, Task> run)
    {
        string storagePath = Path.Combine(Path.GetTempPath(), $"alife_test_memory_{Guid.NewGuid():N}");
        Directory.CreateDirectory(storagePath);
        try
        {
            HistoryBuilder builder = new();
            setup(builder);
            await builder.Save(storagePath);

            MemoryManager manager = CreateManager(storagePath);
            ChatHistory history = new();
            manager.LoadHistory(history);
            await run(manager, history);

            // 模拟客户端重启后的真实历史/元数据读回，而非仅检查内存对象。
            manager.SaveHistory(history);
            MemoryManager reloadedManager = CreateManager(storagePath);
            ChatHistory reloadedHistory = new();
            reloadedManager.LoadHistory(reloadedHistory);
            Assert.That(reloadedHistory.Count, Is.EqualTo(history.Count));
            for (int i = 0; i < history.Count; i++)
            {
                Assert.That(reloadedHistory[i].Content, Is.EqualTo(history[i].Content));
                Assert.That(reloadedHistory[i].Role, Is.EqualTo(history[i].Role));
                MemoryMeta meta = manager.GetMemoryMetaData(history[i]);
                Assert.That(reloadedManager.GetMemoryMetaData(reloadedHistory[i]), Is.EqualTo(meta));
                string tag = MemoryManager.GetMemoryTag(history[i].Content ?? "");
                if (meta.Level > 0 && tag.Length > 0)
                {
                    MemoryIndex index = MemoryIndex.Parse(tag["[记忆存档(".Length..^2]);
                    Assert.That(await reloadedManager.ReadMemory(index), Is.EqualTo(await manager.ReadMemory(index)));
                }
            }
        }
        finally
        {
            Directory.Delete(storagePath, true);
        }
    }

    sealed class HistoryBuilder
    {
        // 避免同一秒、同等级存档索引相撞，模拟不同时刻已存在的对话或存档。
        readonly DateTime firstTime = new(2026, 8, 1, 0, 0, 0, DateTimeKind.Local);
        readonly List<Entry> entries = new();

        public void AddRaw(string content) =>
            entries.Add(new Entry("user", content, NextMeta(0), null, null));

        public void AddArchive(string summary, int level, string? fullContent, string? name = null)
        {
            MemoryMeta meta = NextMeta(level);
            MemoryIndex index = new(level, name ?? meta.ToMemoryIndex().Name);
            entries.Add(new Entry("assistant", MemoryManager.GetMemoryTag(index) + "\n" + summary, meta, index, fullContent));
        }

        public async Task Save(string path)
        {
            MemoryStorage storage = new(path);
            foreach (Entry entry in entries)
            {
                if (entry.Index is MemoryIndex index && entry.FullContent != null)
                    await storage.SaveAsync(index, entry.FullContent);
            }

            await File.WriteAllTextAsync(Path.Combine(path, "History.json"), JsonConvert.SerializeObject(entries.Select(
                entry => new { Role = new { Label = entry.Role }, entry.Content, MemoryMeta = entry.Meta })));
        }

        MemoryMeta NextMeta(int level)
        {
            DateTime time = firstTime.AddSeconds(entries.Count);
            return new MemoryMeta(level, time, time);
        }

        sealed record Entry(string Role, string Content, MemoryMeta Meta, MemoryIndex? Index, string? FullContent);
    }

    /// <summary>确定性压缩器，不调用真实语言模型。</summary>
    sealed class FakeCompressor(Action<ChatHistory>? inspect = null) : HistoryCompressor
    {
        public override Task<string?> Compress(ChatHistoryAgentThread chatHistoryAgentThread, string range)
        {
            inspect?.Invoke(chatHistoryAgentThread.ChatHistory);
            return Task.FromResult<string?>($"（压缩摘要：{range} 的合并结果）");
        }
    }
}
