using System.Collections.Concurrent;
using System.Drawing;
using Alife.Client;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

[TestFixture]
[NonParallelizable]
public class SurvivalPressureTests
{
    [Module("生存压力测试语言模型", "记录真实 ChatBot 和 Poke 传入的内容；不请求外部模型。")]
    public class TestLanguageModel : ILanguageModel
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public Task<ChatResult> ChatStreamingAsync(ChatHistoryAgentThread thread, Action<string>? textReceived = null,
            Action<string>? thinkReceived = null, CancellationToken cancellationToken = default)
        {
            Messages.Enqueue(thread.ChatHistory[^1].Content ?? "");
            const string reply = "收到。<!---->";
            textReceived?.Invoke(reply);
            thread.ChatHistory.AddAssistantMessage(reply);
            return Task.FromResult(new ChatResult { AIMessage = reply, AIThinking = "" });
        }
    }

    [OneTimeSetUp]
    public void Initialize()
    {
        string root = Path.Combine(Path.GetTempPath(), "alife-survival-test-" + Guid.NewGuid().ToString("N"));
        TestPaths paths = new(root);
        Directory.CreateDirectory(paths.StorageFolderPath);
        Directory.CreateDirectory(paths.RuntimeFolderPath);
        Directory.CreateDirectory(paths.TempFolderPath);
        provider = new ServiceCollection().AddSingleton<IAlifeFoundation>(paths).BuildServiceProvider();
        provider.InitAlifeFoundation();
    }

    [OneTimeTearDown]
    public void Dispose() => provider.Dispose();

    [SetUp]
    public async Task SetUp()
    {
        _ = typeof(LifeSimulationService).Assembly.GetTypes();
        _ = typeof(XmlFunctionCaller).Assembly.GetTypes();
        _ = typeof(MessageFilterService).Assembly.GetTypes();
        storage = new StorageSystem();
        configuration = new ConfigurationSystem(storage);
        characters = new CharacterSystem(storage);
        modules = new ModuleSystem(storage);
        activities = new ChatActivitySystem(storage, configuration, characters, modules, provider);
        await WorldPlatform.Initialize(storage, characters, activities, new HeadlessApplication());
        platform = WorldPlatform.Current;
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (ChatActivity activity in activities.GetAllChatActivities().ToArray())
            await activities.Deactivate(activity.Character);
        await WorldPlatform.Uninitialize();
    }

    [Test]
    public async Task RealActiveTimerDeductsOnlyWorldNeedsAndActivationDoesNotResetThem()
    {
        Character character = await Create(new() { IntervalSeconds = 1 });
        platform.Produce(character.Name, Guid.NewGuid().ToString("N"), [], [new("面包", 2), new(WorldPlatform.Currency, 13)]);
        ConcurrentQueue<(WorldNeeds Before, WorldNeeds After)> events = new();
        platform.NeedsChanged += Record;
        try
        {
            ChatActivity activity = await Activate(character);
            Assert.That(activity.Container.Instances.OfType<LifeSimulationService>().Single().IsStarted, Is.True);
            Assert.That(modules.GetModule(ModuleSystem.GetModuleId(typeof(LifeSimulationService))), Is.EqualTo(typeof(LifeSimulationService)));
            await Eventually(() => events.Count > 0);
            Assert.That(events.First().Before, Is.EqualTo(Full));
            Assert.That(events.First().After, Is.EqualTo(new WorldNeeds(96, 96, 98, 96)));
            await activities.Deactivate(character);
            WorldCharacter stopped = platform.GetCharacter(character.Name);
            string worldPath = storage.GetObjectAbsolutePath("VirtualWorld/World");
            string persisted = File.ReadAllText(worldPath);
            Assert.That(stopped.Inventory["面包"], Is.EqualTo(2));
            Assert.That(stopped.Inventory[WorldPlatform.Currency], Is.EqualTo(13));
            await Task.Delay(1450);
            Assert.That(platform.GetCharacter(character.Name), Is.EqualTo(stopped));
            Assert.That(File.ReadAllText(worldPath), Is.EqualTo(persisted));
            configuration.SetConfiguration(typeof(LifeSimulationService), new SurvivalPressureConfig(), character.StorageKey);
            await Activate(character);
            Assert.That(platform.GetCharacter(character.Name), Is.EqualTo(stopped));
            Assert.That(File.ReadAllText(worldPath), Is.EqualTo(persisted));
        }
        finally { platform.NeedsChanged -= Record; }

        void Record(string name, WorldNeeds before, WorldNeeds after)
        {
            if (name == character.Name) events.Enqueue((before, after));
        }
    }

    [Test]
    public async Task ActualPokeBatchesLowerStagesOnlyAndRepeatsAfterRecovery()
    {
        Character character = await Create(new());
        ChatActivity activity = await Activate(character);
        TestLanguageModel model = activity.Container.Instances.OfType<TestLanguageModel>().Single();
        platform.ChangeNeeds(character.Name, new(-40, -40, -40, -40));
        await Flush(activity);
        string first = Notices(model).Single();
        Assert.That(first, Does.Contain(Interactor<LifeSimulationService>.GetMessageTag()).And.Contain("饱食度 60/100（开始不足）")
            .And.Contain("水分 60/100").And.Contain("清洁度 60/100").And.Contain("精力 60/100"));
        platform.ChangeNeeds(character.Name, new(-1, -1, -1, -1));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(1));
        platform.ChangeNeeds(character.Name, new(-29, -29, -29, -29));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(2));
        Assert.That(Notices(model)[1], Does.Contain("30/100（明显偏低）"));
        platform.ChangeNeeds(character.Name, new(-100, -100, -100, -100));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(3));
        Assert.That(Notices(model)[2], Does.Contain("0/100（十分紧急）"));
        platform.ChangeNeeds(character.Name, new(-20, -20, -20, -20));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(3));
        platform.ChangeNeeds(character.Name, new(100, 100, 100, 100));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(3));
        platform.ChangeNeeds(character.Name, new(-40, 0, 0, 0));
        await Flush(activity);
        Assert.That(Notices(model), Has.Length.EqualTo(4));
        Assert.That(Notices(model)[3], Does.Contain("饱食度 60/100").And.Not.Contain("水分"));
    }

    [Test]
    public async Task ExistingLowStateAndAnotherRolesChangesDoNotPoke()
    {
        Character character = await Create(new());
        Character other = await Create(null);
        platform.ChangeNeeds(character.Name, new(-70, 0, 0, 0));
        ChatActivity activity = await Activate(character);
        TestLanguageModel model = activity.Container.Instances.OfType<TestLanguageModel>().Single();
        platform.ChangeNeeds(other.Name, new(-95, -95, -95, -95));
        await Flush(activity);
        Assert.That(Notices(model), Is.Empty);
        platform.ChangeNeeds(character.Name, new(-1, 0, 0, 0));
        await Flush(activity);
        Assert.That(Notices(model), Is.Empty);
        await activities.Deactivate(character);
        platform.ChangeNeeds(character.Name, new(-25, 0, 0, 0));
        ChatActivity restarted = await Activate(character);
        TestLanguageModel restartedModel = restarted.Container.Instances.OfType<TestLanguageModel>().Single();
        await Flush(restarted);
        Assert.That(Notices(restartedModel), Is.Empty);
        platform.ChangeNeeds(character.Name, new(100, 0, 0, 0));
        platform.ChangeNeeds(character.Name, new(-40, 0, 0, 0));
        await Flush(restarted);
        Assert.That(Notices(restartedModel), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task WallClockRetainsRemainderAndCatchesUpEveryMissedHourOnce()
    {
        SurvivalPressureConfig config = new();
        Character character = await Create(config);
        const long start = 1800000000;
        Advance(start);
        Advance(start + 3599);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(Full));
        Advance(start + 12 * 3600 + 3500);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(new WorldNeeds(52, 52, 76, 52)));
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, new HeadlessApplication());
        platform = WorldPlatform.Current;
        Advance(start + 13 * 3600);
        Advance(start + 13 * 3600);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(new WorldNeeds(48, 48, 74, 48)));
        Advance(start + 4 * 86400);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(new WorldNeeds(0, 0, 0, 0)));
        platform.ChangeNeeds(character.Name, new(25, 30, 35, 40));
        Advance(start + 4 * 86400 + 1);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(new WorldNeeds(25, 30, 35, 40)));

        void Advance(long now) => platform.AdvanceInactiveNeeds(now, configuration);
    }

    [Test]
    public async Task RestDeductionsPrecedeEachRecoveryAndNotifyOnlyOnce()
    {
        SurvivalPressureConfig config = new() {
            IntervalSeconds = 300, SatietyLoss = 1, HydrationLoss = 1, CleanlinessLoss = 1, EnergyLoss = 1
        };
        string actor = (await Create(config)).Name;
        const long start = 1800000000;
        platform.AdvanceNeeds(actor, start, config);
        WorldNeeds before = platform.ChangeNeeds(actor, new(-84, -80, -84, -100));
        WorldDrop bed = platform.Spawn("desktop", new("床", 1), .5, .5);
        platform.SaveActivity(actor, new(bed, 0, start));
        List<WorldNeeds> updates = [];
        platform.NeedsChanged += (_, _, after) => updates.Add(after);
        platform.AdvanceNeeds(actor, start + 1900, config);
        Assert.That(platform.GetCharacter(actor).Needs, Is.EqualTo(before));
        platform.SettleRest(actor, bed, InteractionRules.Sleep, 1900, start + 1900, config);
        // 首轮从 0 恢复到 4；第二轮先扣 3，此时饱食和清洁都降到 10，只回 1。
        Assert.That(updates.Single(), Is.EqualTo(new WorldNeeds(10, 14, 10, 2)));
        WorldCharacter person = platform.GetCharacter(actor);
        Assert.That(person.NeedsCheckedAt, Is.EqualTo(start + 1800));
        Assert.That(person.Activity!.Elapsed, Is.EqualTo(100));
    }

    [Test]
    public async Task NoPressureStillLetsSleepRecoverWithoutSavingPartialTicks()
    {
        SurvivalPressureConfig config = new() {
            IntervalSeconds = 1, SatietyLoss = 0, HydrationLoss = 0, CleanlinessLoss = 0, EnergyLoss = 0
        };
        string actor = (await Create(config)).Name;
        const long start = 1800000000;
        WorldDrop bed = platform.Spawn("desktop", new("床", 1), .5, .5);
        platform.ChangeNeeds(actor, new(0, 0, 0, -50));
        platform.SaveActivity(actor, new(bed, 0, start));
        WorldCharacter before = platform.GetCharacter(actor);
        SavedActivity? partial = platform.SettleRest(actor, bed, InteractionRules.Sleep, 899, start + 899, config);
        Assert.That(partial!.Elapsed, Is.EqualTo(899));
        Assert.That(platform.GetCharacter(actor), Is.SameAs(before));
        platform.SettleRest(actor, bed, InteractionRules.Sleep, 1800, start + 1800, config);
        Assert.That(platform.GetCharacter(actor).Needs, Is.EqualTo(new WorldNeeds(100, 100, 100, 58)));
        Assert.That(platform.GetCharacter(actor).NeedsCheckedAt, Is.Null);
    }

    [Test]
    public async Task WorkProgressAndEnergyAreCommittedTogether()
    {
        string actor = (await Create(new())).Name;
        WorldDrop tree = platform.Spawn("desktop", new("橡树", 1), .5, .5);
        platform.ChangeNeeds(actor, new(0, 0, 0, -97));
        List<WorldCharacter> updates = [];
        platform.NeedsChanged += (_, _, _) => updates.Add(platform.GetCharacter(actor));
        platform.SaveActivity(actor, new(tree, 50));
        platform.SaveActivity(actor, new(tree, 120), energy: 2);
        WorldCharacter saved = updates.Single();
        Assert.That(saved.Activity!.Elapsed, Is.EqualTo(120));
        Assert.That(saved.Needs.Energy, Is.EqualTo(1));
        Assert.Throws<InvalidOperationException>(() => platform.SaveActivity(actor, new(tree, 240), energy: 2));
        Assert.That(platform.GetCharacter(actor), Is.SameAs(saved));
    }

    [Test]
    public async Task AllZeroLossDoesNotWriteWorldAndInvalidSettingsAreRejected()
    {
        Character character = await Create(new() { IntervalSeconds = 1, SatietyLoss = 0, HydrationLoss = 0, CleanlinessLoss = 0, EnergyLoss = 0 });
        platform.Produce(character.Name, Guid.NewGuid().ToString("N"), [], [new("香皂", 1)]);
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        string persisted = File.ReadAllText(path);
        ChatActivity activity = await Activate(character);
        LifeSimulationService module = activity.Container.Instances.OfType<LifeSimulationService>().Single();
        Assert.Throws<ArgumentOutOfRangeException>(() => module.Configuration = new() { IntervalSeconds = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => module.Configuration = new() { CleanlinessLoss = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => module.Configuration = new() { EnergyLoss = 101 });
        await Task.Delay(1700);
        Assert.That(platform.GetCharacter(character.Name).Needs, Is.EqualTo(Full));
        Assert.That(File.ReadAllText(path), Is.EqualTo(persisted));
        Assert.That(Notices(activity.Container.Instances.OfType<TestLanguageModel>().Single()), Is.Empty);
    }

    static readonly WorldNeeds Full = new(100, 100, 100, 100);
    ServiceProvider provider = null!;
    StorageSystem storage = null!;
    ConfigurationSystem configuration = null!;
    CharacterSystem characters = null!;
    ModuleSystem modules = null!;
    ChatActivitySystem activities = null!;
    WorldPlatform platform = null!;

    async Task<Character> Create(SurvivalPressureConfig? config)
    {
        Character character = characters.CreateCharacter("Pressure-" + Guid.NewGuid().ToString("N"));
        character.Modules.Add(ModuleSystem.GetModuleId(typeof(TestLanguageModel)));
        if (config != null)
        {
            character.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
            configuration.SetConfiguration(typeof(LifeSimulationService), config, character.StorageKey);
        }
        await characters.SaveCharacter(character);
        return character;
    }

    async Task<ChatActivity> Activate(Character character) => (await activities.Activate(character))!;

    static async Task Flush(ChatActivity activity)
    {
        ChatResult result = await activity.ChatBot.ChatAsync("检查当前生活状态");
        Assert.That(result.Exception, Is.Null);
    }

    static string[] Notices(TestLanguageModel model) => model.Messages.Where(message => message.Contains("你的生活状态发生变化")).ToArray();

    static async Task Eventually(Func<bool> condition)
    {
        for (int i = 0; i < 80 && condition() == false; i++) await Task.Delay(50);
        Assert.That(condition(), Is.True, "未收到真实计时器属性变化。");
    }

    sealed class TestPaths(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.4";
        public string StorageFolderPath => Path.Combine(root, "Storage");
        public string RuntimeFolderPath => Path.Combine(root, "Runtime");
        public string TempFolderPath => Path.Combine(root, "Temp");
    }

    sealed class HeadlessApplication : IAlifeApplication
    {
        public Uri? AlifeMcpServer => null;
        public Task StartAlifeMcpAsync(IServiceProvider provider) => throw new NotSupportedException();
        public Task RevealFolderAsync(string path) => throw new NotSupportedException();
        public Task RevealFileAsync(string path) => throw new NotSupportedException();
        public Task<string?> SelectFolderAsync() => throw new NotSupportedException();
        public Task<string?> SelectFileAsync() => throw new NotSupportedException();
        public Size GetScreenSize() => new(1920, 1080);
        public Point GetCursorPosition() => Point.Empty;
        public float GetDpiScale() => 1;
        public Task<IAlifeWindow> CreateWindowAsync(AlifeWindowOptions options) => throw new NotSupportedException();
        public IAlifeProcess StartPython(string pythonExe, string? arguments = null) => throw new NotSupportedException();
    }
}
