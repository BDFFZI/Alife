using System.Collections.Concurrent;
using System.Drawing;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alife.Client;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.MessageFilter;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel.Agents;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

[TestFixture, NonParallelizable]
public partial class IntegrationTests
{
    [Module("经营测试模型", "仅使用离线测试指令。")]
    public sealed class TestModel : ILanguageModel
    {
        public string Reply { get; set; } = "";
        public string LastInput { get; private set; } = "";

        public Task<ChatResult> ChatStreamingAsync(ChatHistoryAgentThread thread, Action<string>? textReceived = null,
            Action<string>? thinkReceived = null, CancellationToken cancellationToken = default)
        {
            LastInput = thread.ChatHistory.Last().Content ?? "";
            string reply = Reply;
            Reply = "";
            textReceived?.Invoke(reply);
            thread.ChatHistory.AddAssistantMessage(reply);
            return Task.FromResult(new ChatResult { AIMessage = reply, AIThinking = "" });
        }
    }

    public class TestApplication : DispatchProxy
    {
        public Size Screen { get; set; } = new(1200, 800);
        public float Dpi { get; set; } = 1f;
        public TestWindow Hud { get; } = new();
        public TestWindow Window { get; private set; } = null!;
        public int OpenCount { get; private set; }
        public AlifeWindowOptions? Options { get; private set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IAlifeApplication.GetScreenSize)) return Screen;
            if (method.Name == nameof(IAlifeApplication.GetDpiScale)) return Dpi;
            if (method.Name == nameof(IAlifeApplication.CreateWindowAsync))
            {
                AlifeWindowOptions options = (AlifeWindowOptions)args![0]!;
                if (options.Url.Contains("/DesktopWorld/")) return Task.FromResult<IAlifeWindow>(Hud);
                Window = new();
                OpenCount++;
                Options = options;
                return Task.FromResult<IAlifeWindow>(Window);
            }
            throw new NotSupportedException(method.Name);
        }
    }

    public sealed class TestWindow : IAlifeWindow
    {
        public event Action<Rectangle>? BoundsChanged;
        public event Action<string>? MessageReceived;
        public ConcurrentQueue<string> Messages { get; } = new();
        public ConcurrentQueue<int> Priorities { get; } = new();
        public Task SetTopMostAsync(bool topMost, int priority = 0) { Priorities.Enqueue(priority); return Task.CompletedTask; }
        public Rectangle[]? Regions { get; private set; }
        public bool Disposed { get; private set; }
        public Task Launch() => Task.CompletedTask;
        public Task ShowAsync() => Task.CompletedTask;
        public Task HideAsync() => Task.CompletedTask;
        public Task SetInputRegionsAsync(Rectangle[]? regions) { Regions = regions; return Task.CompletedTask; }
        public Task PostMessageAsync(string json) { Messages.Enqueue(json); return Task.CompletedTask; }
        public Task SetBoundsAsync(Rectangle bounds) { BoundsChanged?.Invoke(bounds); return Task.CompletedTask; }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        public void Send(object body) => MessageReceived?.Invoke(JsonSerializer.Serialize(body));
    }

    sealed class Paths(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.4";
        public string StorageFolderPath => Path.Combine(root, "Storage");
        public string RuntimeFolderPath => Path.Combine(root, "Runtime");
        public string TempFolderPath => Path.Combine(root, "Temp");
    }

    StorageSystem storage = null!;
    ServiceProvider provider = null!;
    CharacterSystem characters = null!;
    ChatActivitySystem activities = null!;
    WorldPlatform world = null!;
    PluginSystem plugins = null!;
    Character first = null!;
    Character second = null!;
    IAlifeApplication app = null!;

    [SetUp]
    public async Task Start()
    {
        string root = Path.Combine(Path.GetTempPath(), "Simulation-" + Guid.NewGuid().ToString("N"));
        Paths paths = new(root);
        Directory.CreateDirectory(paths.TempFolderPath);
        provider = new ServiceCollection().AddSingleton<IAlifeFoundation>(paths).BuildServiceProvider();
        provider.InitAlifeFoundation();
        _ = typeof(XmlFunctionCaller).Assembly.GetTypes();
        _ = typeof(MessageFilterService).Assembly.GetTypes();
        _ = typeof(LifeSimulationService).Assembly.GetTypes();
        storage = new();
        characters = new(storage);
        activities = new(storage, new(storage), characters, new(storage), provider);
        first = characters.CreateCharacter("橙");
        second = characters.CreateCharacter("银");
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestModel)));
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(first);
        await characters.SaveCharacter(second);
        app = DispatchProxy.Create<IAlifeApplication, TestApplication>();
        string cache = Path.Combine(root, "Market");
        Directory.CreateDirectory(cache);
        PluginContext context = new(Path.Combine(TestContext.CurrentContext.TestDirectory, "TestPlugin"),
            Path.Combine(root, "Compiled"), new(), null!);
        plugins = new(new PluginMarket(context, null!, null!, cache), context);
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
    }

    [TearDown]
    public async Task Stop()
    {
        await SimulationWorld.Uninitialize();
        await activities.Deactivate(first);
        TestWindow hud = ((TestApplication)(object)app).Hud;
        hud.Send(new { type = "expand", open = true });
        await WaitFor(() => hud.Messages.Any(message => message.Contains("\"worlds\"") && message.Contains("management:forest") == false));
        await WorldPlatform.Uninitialize();
        await provider.DisposeAsync();
    }

    [Test]
    [Platform("Win")]
    public async Task FaultedWorldLoopReleasesTheEntityWindowAndReportsTheSaveError()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        world.Produce(first.Name, "tool", [], [new("斧头", 1)]);
        await InvokeAction(table, "ChopTree", tree);
        TestApplication host = (TestApplication)(object)app;
        TestWindow original = host.Window;
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        Exception failure;
        using (FileStream held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // 下一次作业定位会写入新坐标。保持读锁，让临时文件无法替换测试存档。
            pet.Position = new(604, 400);
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(12));
            while (File.Exists(path + ".tmp") == false) await Task.Delay(40, timeout.Token);
            failure = Assert.CatchAsync(WorldPlugin.Uninitialize)!;
        }
        await activities.Deactivate(first);
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
        Assert.That(failure, Is.InstanceOf<UnauthorizedAccessException>().Or.InstanceOf<IOException>());
        Assert.That(failure.StackTrace, Does.Contain("WorldPlatform.Save").And.Contain("SimulationWorld.RunAsync"));
        Assert.That(original.Disposed, Is.True);
        Assert.That(host.Window, Is.Not.SameAs(original));
        Assert.That(host.Window.Disposed, Is.False);
    }

    [Test]
    public async Task ActiveRoleRegistersBeforeTheWorldLoadsAndReceivesCompletionOnce()
    {
        await SimulationWorld.Uninitialize();
        ChatActivity activity = (await activities.Activate(first))!;
        await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        XmlFunctionCaller caller = activity.Container.Instances.OfType<XmlFunctionCaller>().Single();
        Assert.That(caller.HandlerTable.GetHandlersOfFunction("ChopTree"), Has.Count.EqualTo(1));
        world.Produce(first.Name, "tool", [], [new("水桶", 1)]);
        WorldDrop well = world.Spawn(WorldPlatform.Desktop, new("水井", 1), .3, .5);
        await world.InteractAsync(first.Name, well.Id, "水桶");
        Advance(Current(well), 120);
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        await activity.ChatBot.ChatAsync("检查水井");
        Assert.That(model.LastInput.Split("已完成饮用水"), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task ReloadPreservesPartialWorkBathAndOfflineProduction()
    {
        XmlHandlerTable table = await ActionTable();
        world.Produce(first.Name, "tools", [], [new("斧头", 1), new("水桶", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("橡树", 1), .5, .5);
        WorldDrop well = world.Spawn("desktop", new("水井", 1), .5, .5);
        await InvokeAction(table, "Craft", well, "水桶");
        await InvokeAction(table, "ChopTree", tree);
        await SimulationWorld.Instance.AssistAsync(tree, Progress(tree)!.Ticket);
        await ReloadAsync();
        Assert.That(SimulationWorld.IsReady(Current(well)), Is.True);
        await WaitFor(() => Progress(tree) != null);
        Assert.That(Progress(tree)!.Remaining, Is.InRange(237, 240));
        WorldDrop tub = world.Spawn("desktop", new("浴缸", 1), .5, .5);
        await InvokeAction(table, "Bathe", tub);
        await SimulationWorld.Instance.AdvanceRestAsync(240);
        await ReloadAsync();
        await WaitFor(() => Progress(tub) != null);
        Assert.That(Progress(tub)!.Remaining, Is.InRange(655, 660));

        async Task ReloadAsync()
        {
            await SimulationWorld.Uninitialize();
            storage.SetObject("LifeSimulation/LastGrowth", DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3600);
            await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        }
    }

    [Test]
    public async Task FishingSurvivesReloadAndMovingThePondWithoutUsingAnotherBait()
    {
        XmlHandlerTable table = await ActionTable();
        world.Produce(first.Name, "line", [], [new("鱼竿", 1), new("鱼饵", 1)]);
        WorldDrop pond = world.Spawn("desktop", new("鱼塘", 1), .5, .5);
        await InvokeAction(table, "StartFishing", pond);
        await SimulationWorld.Instance.AdvanceRestAsync(300);
        await SimulationWorld.Uninitialize();
        storage.SetObject("LifeSimulation/LastGrowth", DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 86400);
        await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        Assert.That(SimulationWorld.IsReady(Current(pond)), Is.False);
        await WaitFor(() => Progress(pond) != null);
        Assert.That(Progress(pond)!.Remaining, Is.EqualTo(1500));
        await SimulationWorld.Instance.AdvanceRestAsync(300);
        world.PickUp(first.Name, pond.Id);
        SimulationWorld.Instance.CheckRest();
        WorldDrop moved = world.Place(first.Name, new("鱼塘", 1), .5, .5, pond.Id);
        await InvokeAction(table, "StartFishing", moved);
        Assert.That(Progress(moved)!.Remaining, Is.EqualTo(1200));
        Assert.That(world.GetCharacter(first.Name).StackCount("鱼饵"), Is.Zero);
        await SimulationWorld.Instance.AdvanceRestAsync(1200);
        Assert.That(SimulationWorld.IsReady(Current(moved)), Is.True);
    }

    [Test]
    public async Task MergedModuleKeepsExistingPressureSettingsWithoutReenablingDisabledRoles()
    {
        const string old = "Alife.Function.LifeSimulation.SurvivalPressureService";
        await WorldPlugin.Uninitialize();
        first.Modules.Remove(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        first.Modules.UnionWith([old, "Alife.Function.VirtualWorld.WorldShopService", "Alife.Function.VirtualWorld.CharacterStatusService",
            "Alife.Function.VirtualWorld.WorldExplorationService"]);
        storage.SetObject(Path.Combine(first.StorageKey, "Configuration", old), new SurvivalPressureConfig { SatietyLoss = 7 });
        await characters.SaveCharacter(first);
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
        string module = ModuleSystem.GetModuleId(typeof(LifeSimulationService));
        Assert.That(first.Modules, Is.EquivalentTo(new[] { ModuleSystem.GetModuleId(typeof(TestModel)), module }));
        Assert.That(second.Modules, Does.Not.Contain(module));
        LifeSimulationService service = (await activities.Activate(first))!.Container.Instances.OfType<LifeSimulationService>().Single();
        Assert.That(service.Configuration.SatietyLoss, Is.EqualTo(7));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task StartupOpensTheOwnersDesktopWithoutMovingCharactersOrItems(bool home)
    {
        string previous = home ? "home:" + first.Name : "management:forest";
        await world.NavigateAsync(first.Name, previous, .5, .5);
        WorldDrop chair = world.Spawn(WorldPlatform.Desktop, new("椅子", 1), .3, .5);
        WorldDrop bed = world.Spawn(previous, new("床", 1), .6, .5);
        await WorldPlugin.Uninitialize();
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        JsonObject save = JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        save["Scene"] = previous;
        await File.WriteAllTextAsync(path, save.ToJsonString());

        app = DispatchProxy.Create<IAlifeApplication, TestApplication>();
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
        Assert.That(world.Scene, Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(previous));
        Assert.That(world.Drops, Does.Contain(chair).And.Contain(bed));

        TestApplication host = (TestApplication)(object)app;
        host.Hud.Send(new { type = "ready" });
        JsonElement badge = await ReadSceneMessage(WorldPlatform.Desktop, "badge");
        Assert.That(badge.GetProperty("sceneName").GetString(), Is.EqualTo(world.Worlds[WorldPlatform.Desktop]));
        host.Hud.Send(new { type = "expand", open = true });
        JsonElement hud = await ReadSceneMessage(WorldPlatform.Desktop);
        Assert.That(hud.GetProperty("drops").EnumerateArray().Single().GetProperty("id").GetString(), Is.EqualTo(chair.Id));
        host.Window.Send(new { type = "ready" });
        await WaitFor(() => host.Window.Messages.IsEmpty == false);
        JsonElement frame = JsonSerializer.Deserialize<JsonElement>(host.Window.Messages.First());
        Assert.That(frame.GetProperty("scene").GetString(), Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(frame.GetProperty("objects").EnumerateArray().Single().GetProperty("id").GetString(), Is.EqualTo(chair.Id));

        host.Hud.Send(new { type = "view", id = previous });
        JsonElement away = await ReadSceneMessage(previous);
        Assert.That(away.GetProperty("drops").EnumerateArray().Select(item => item.GetProperty("id").GetString()), Does.Contain(bed.Id));
    }

    [Test]
    public async Task WorldPluginReloadKeepsTheOriginalRefillDeadline()
    {
        const string forest = "management:forest";
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        WorldDrop wood = world.Drops.First(item => item.WorldId == forest && item.Name == "木材");
        await world.NavigateAsync(first.Name, forest, wood.X, wood.Y);
        world.PickUp(first.Name, wood.Id);
        SimulationWorld.Instance.AdvanceTo(start + 3600);
        long due = storage.GetObject<Dictionary<string, long>>("LifeSimulation/Refill")![forest];
        Assert.That(due, Is.EqualTo(start + 12 * 3600));

        await WorldPlugin.Uninitialize();
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(1));
        Assert.That(world.Drops.Any(item => item.Id == wood.Id), Is.False);
        world.SwitchScene("management:mine");
        SimulationWorld.Instance.AdvanceTo(due - 30);
        Assert.That(storage.GetObject<Dictionary<string, long>>("LifeSimulation/Refill")![forest], Is.EqualTo(due));
        SimulationWorld.Instance.AdvanceTo(due);
        Assert.That(storage.GetObject<Dictionary<string, long>>("LifeSimulation/Refill")![forest], Is.AnyOf(0L, due + 12 * 3600));
    }

    sealed class ClosedWindowContext : SynchronizationContext
    {
        // 首帧之后窗口线程已经退出，不再分发后续消息。
        public override void Post(SendOrPostCallback callback, object? state) { }
    }

    [Test]
    public async Task SceneRefreshSurvivesTheNotifyingWindowClosing()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        await WaitFor(() => window.Messages.IsEmpty == false);
        SynchronizationContext? caller = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new ClosedWindowContext());
            Alife.Function.Rendering.SpriteLayer.NotifyWindowsAdded();
        }
        finally { SynchronizationContext.SetSynchronizationContext(caller); }

        foreach (string scene in new[] { "management:forest", "management:mine" })
        {
            world.SwitchScene(scene);
            string id = world.Drops.First(drop => drop.WorldId == scene).Id;
            await WaitFor(() => window.Messages.Any(frame => frame.Contains(scene) && frame.Contains(id)));
        }
    }

    [Test]
    public void OversizedEntityStaysAlignedWithTheWebView()
    {
        WorldDrop drop = world.Drops.First(d => d.WorldId == "management:forest");
        SimulationItem item = SimulationWorld.Instance.GetItem(drop.Name);
        Assert.That(SimulationWorld.DesktopBounds(drop, item, new Size(1, 1)),
            Is.EqualTo(new RectangleF(0, 0, item.Width, item.Height)));
    }

    [Test]
    public async Task ScenesAndTheirItemsSurvivePluginReload()
    {
        Assert.That(world.Worlds["management:forest"], Is.EqualTo("森林"));
        Assert.That(world.GetEnvironment("management:forest"), Is.EqualTo(new WorldEnvironment(75, 65)));
        Assert.That(world.GetEnvironment("management:mine"), Is.EqualTo(new WorldEnvironment(0, 80)));
        Assert.That(world.GetEnvironment("management:beach"), Is.EqualTo(new WorldEnvironment(100, 90)));
        WorldDrop ore = world.Drops.Single(drop => drop.Name == "铁矿脉");
        Assert.That(world.Describe(ore), Does.Contain("用矿镐开采铁矿石").And.Not.Contain("0/"));
        Assert.That(world.GetIcon("青草"), Does.StartWith("data:image/png;base64,"));
        await SimulationWorld.Uninitialize();
        Assert.That(world.Worlds.Keys, Does.Not.Contain("management:forest").And.Not.Contain("management:mine").And.Not.Contain("management:beach"));
        Assert.That(world.Describe(ore), Does.Not.Contain("用矿镐开采铁矿石"));
        await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        Assert.That(world.Drops, Does.Contain(ore));
        Assert.That(world.Describe(ore), Does.Contain("用矿镐开采铁矿石").And.Not.Contain("0/"));
        Assert.That(world.Worlds["management:beach"], Is.EqualTo("海岸"));
    }

    [TestCase("management:forest", "黏土堆", "铲子", 2, "碎石", "黏土")]
    [TestCase("management:mine", "金矿脉", "矿镐", 4, "碎石", "金矿石")]
    [TestCase("management:mine", "铜矿脉", "矿镐", 2, "碎石", "铜矿石")]
    [TestCase("management:beach", "沙滩贝壳堆", "铲子", 1, "海螺", "蛤蜊")]
    public async Task GatherSceneResources(string scene, string node, string tool, int work, string remains, string product)
    {
        string actor = first.Name;
        await world.NavigateAsync(actor, scene, .5, .5);
        world.Produce(actor, "kit", [], [new(tool, 1), new("采集篮", 1)]);
        WorldDrop drop = world.Spawn(scene, new(node, 1), .5, .5);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, drop.Id, "采集篮"));
        for (int i = 0; i < work; i++) await world.InteractAsync(actor, drop.Id, tool);
        Assert.That(world.Drops.Single(item => item.Id == drop.Id).Name, Is.EqualTo(remains));
        WorldDrop loot = world.Drops.Single(item => item.Name == product);
        Assert.That(SimulationWorld.Instance.IsCollectible(product), Is.True);
        world.PickUp(actor, loot.Id);
        Assert.That(world.GetCharacter(actor).StackCount(product), Is.EqualTo(loot.Quantity));
    }

    [Test]
    public async Task NaturalScenesHavePixelArtWithoutStarterSupplies()
    {
        WorldDrop[] initial = world.Drops.ToArray();
        Assert.That(initial.Select(d => d.Name), Does.Contain("橡树").And.Contain("椰子树").And.Contain("螃蟹")
            .And.Contain("铜矿脉").And.Contain("铁矿脉").And.Contain("挂灯矿架"));
        foreach (WorldDrop drop in initial)
        {
            Assert.That(drop.Name, Is.Not.AnyOf("矿镐", "铲子", "斧头", "采集篮", "陷阱"));
            Assert.That(world.GetIcon(drop.Name), Does.StartWith("data:image/png;base64,"));
            Assert.That(SimulationWorld.Instance.RenderIcon(drop), Does.StartWith("../Icons/"));
        }
        Assert.That(world.GetIcon("铜矿脉"), Is.Not.EqualTo(world.GetIcon("铁矿脉")));
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.Empty);
        await world.NavigateAsync(first.Name, "management:mine", .5, .5);
        WorldDrop support = initial.Single(d => d.Name == "挂灯矿架");
        world.PickUp(first.Name, support.Id);
        await SimulationWorld.Uninitialize();
        await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        Assert.That(world.Drops, Is.EquivalentTo(initial.Except([support])));
    }

    [TestCase("苹果树", "苹果种子", "苹果树苗")]
    [TestCase("橡树", "橡子", "橡树苗")]
    [TestCase("椰子树", "椰子种子", "椰树苗")]
    public async Task FellDigAndReplantAtHome(string tree, string seed, string sapling)
    {
        WorldDrop trunk = world.Drops.Single(d => d.Name == tree);
        string actor = first.Name;
        await world.NavigateAsync(actor, trunk.WorldId, trunk.X, trunk.Y);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, trunk.Id, "斧头"));
        world.Produce(actor, "tools", [], [new("斧头", 1), new("采集篮", 1), new("铲子", 1)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, trunk.Id, "铲子"));
        for (int i = 0; i < 3; i++) await world.InteractAsync(actor, trunk.Id, "斧头");
        Assert.That(Current(trunk).Name, Is.EqualTo("树桩"));
        int timber = world.Drops.Single(d => d.WorldId == trunk.WorldId && d.Name == "木材" && d.Quantity > 1).Quantity;
        Assert.That(timber, tree == "橡树" ? Is.InRange(15, 20) : Is.InRange(8, 12));
        Assert.That(world.Drops.Any(d => d.Name == "树枝" && d.WorldId == trunk.WorldId), Is.True);
        await world.InteractAsync(actor, trunk.Id, "铲子");
        Assert.That(Current(trunk).Name, Is.EqualTo("木材"));
        WorldDrop fallen = world.Drops.Single(d => d.Name == seed);
        Advance(fallen, 60);
        Assert.That(Current(fallen), Is.EqualTo(fallen));
        world.PickUp(actor, fallen.Id);
        await world.NavigateAsync(actor, "home:" + actor, .5, .5);
        WorldDrop planted = world.Place(actor, new(seed, 1), .5, .5);
        Advance(planted, InteractionRules.DaySeconds);
        Assert.That(Current(planted).Name, Is.EqualTo(sapling));
        Advance(Current(planted), 3600);
        world.PickUp(actor, planted.Id);
        WorldDrop moved = world.Place(actor, new(sapling, 1), .4, .5, planted.Id);
        Advance(moved, InteractionRules.DaySeconds - 3600);
        Assert.That(Current(moved).Name, Is.EqualTo(tree));
        Assert.That(world.GetCharacter(actor).StackCount("斧头"), Is.EqualTo(1));
    }

    [Test]
    public async Task PalmRegrowsFruitWithoutLosingCutProgress()
    {
        WorldDrop palm = world.Drops.Single(d => d.Name == "椰子树");
        string actor = first.Name;
        await world.NavigateAsync(actor, palm.WorldId, palm.X, palm.Y);
        world.Produce(actor, "tools", [], [new("斧头", 1), new("采集篮", 1)]);
        await world.InteractAsync(actor, palm.Id, "斧头");
        await world.InteractAsync(actor, palm.Id, "采集篮");
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, palm.Id, "采集篮"));
        Advance(Current(palm), InteractionRules.DaySeconds);
        await world.InteractAsync(actor, palm.Id, "采集篮");
        Assert.That(world.Drops.Count(d => d.Name == "椰子"), Is.EqualTo(2));
        Assert.That(world.Describe(Current(palm)), Does.Contain("33%"));
    }

    [Test]
    public async Task LanternTransfersBetweenSupportAndBagAndLightsOnlyNearbyPlants()
    {
        WorldDrop support = world.Drops.Single(d => d.Name == "挂灯矿架");
        string actor = first.Name;
        await world.NavigateAsync(actor, support.WorldId, support.X, support.Y);
        WorldDrop pot = world.Spawn(support.WorldId, new("种有小麦的花盆", 1), support.X, support.Y + .14);
        Assert.That(world.Describe(pot), Does.Contain("光照 60"));
        await world.InteractAsync(actor, support.Id);
        Assert.That(Current(support).Name, Is.EqualTo("矿架"));
        Assert.That(world.GetCharacter(actor).StackCount("矿灯"), Is.EqualTo(1));
        Advance(pot, 30);
        Assert.That(Current(pot), Is.EqualTo(pot));
        WorldDrop lamp = world.Place(actor, new("矿灯", 1), .1, .1);
        Assert.That(world.Describe(pot), Does.Contain("光照 0"));
        world.MoveDrop(lamp, pot.X + .1, pot.Y);
        Assert.That(world.Describe(pot), Does.Contain("光照 60"));
        world.PickUp(actor, lamp.Id);
        await world.InteractAsync(actor, support.Id, "矿灯");
        Assert.That(world.GetCharacter(actor).StackCount("矿灯"), Is.Zero);
        Assert.That(Current(support).Name, Is.EqualTo("挂灯矿架"));
        Advance(pot, 30);
        Assert.That(Current(pot).Revision, Is.GreaterThan(pot.Revision));
    }

    [TestCase("橡树", "斧头", "树桩", 3)]
    [TestCase("挂灯矿架", null, "矿架", 1)]
    public async Task DesktopActionsUseCurrentCharacterAndRealInventory(string name, string? item, string result, int steps)
    {
        WorldDrop drop = world.Drops.Single(d => d.Name == name);
        string actor = first.Name;
        TestWindow window = ((TestApplication)(object)app).Window;
        world.SwitchScene(drop.WorldId);
        await world.NavigateAsync(actor, drop.WorldId, drop.X, drop.Y);
        if (item != null) world.Produce(actor, "kit", [], [new(item, 1)]);
        window.Send(new { type = "ready" });
        await WaitFor(() => window.Messages.Any(m => m.Contains(drop.Id)));
        for (int i = 0; i < steps; i++)
        {
            long revision = Current(drop).Revision;
            await world.InteractAsync(actor, drop.Id, item);
            Assert.That(Current(drop).Revision, Is.GreaterThan(revision));
        }
        Assert.That(Current(drop).Name, Is.EqualTo(result));
    }

    [Test]
    public async Task TurfYieldsPlantableSeedsAndGrass()
    {
        WorldDrop grass = world.Drops.Single(d => d.Name == "草丛");
        await world.NavigateAsync(first.Name, grass.WorldId, grass.X, grass.Y);
        world.Produce(first.Name, "shovel", [], [new("铲子", 1)]);
        await world.InteractAsync(first.Name, grass.Id, "铲子");
        Assert.That(Current(grass).Name, Is.EqualTo("青草"));
        Assert.That(world.Drops.Count(d => InteractionRules.Crops.ContainsKey(d.Name)), Is.EqualTo(1));
    }

    WorldDrop Current(WorldDrop original) => world.Drops.Single(d => d.Id == original.Id);

    void Advance(WorldDrop drop, int seconds) =>
        SimulationWorld.Instance.GetItem(drop.Name).Advance!(drop, world.Drops, seconds);

    [Test]
    public void ConsumeStockAndRestoreNeedsInOneTransaction()
    {
        string name = first.Name;
        world.ChangeNeeds(name, new(-70, -70, -70, 0));
        WorldNeeds before = world.GetCharacter(name).Needs;
        world.Produce(name, "consumption-kit", [], [new("胡萝卜", 1), new("饮用水", 1), new("肥皂", 1)]);
        SimulationWorld.Instance.Consume(name, "胡萝卜");
        SimulationWorld.Instance.Consume(name, "饮用水");
        SimulationWorld.Instance.Consume(name, "肥皂");
        WorldCharacter after = world.GetCharacter(name);
        Assert.That(after.Needs, Is.EqualTo(new WorldNeeds(before.Satiety + 12, before.Hydration + 34, before.Cleanliness + 30, before.Energy)));
        Assert.That(after.StackCount("胡萝卜") + after.StackCount("饮用水") + after.StackCount("肥皂"), Is.Zero);
        Assert.Throws<InvalidOperationException>(() => SimulationWorld.Instance.Consume(name, "胡萝卜"));
        Assert.That(world.GetCharacter(name).Needs, Is.EqualTo(after.Needs));
    }

    [Test]
    public async Task PlantsCarryStateAcrossAnyWorldAndHarvestLandsOutsideBag()
    {
        string name = first.Name, home = "home:" + second.Name;
        world.Produce(name, "kit", [], [new("花盆", 1), new("小麦种子", 1), new("水壶", 1), new("采集篮", 1)]);
        await world.NavigateAsync(name, home, .5, .5);
        WorldDrop drop = world.Place(name, new("花盆", 1), .5, .5);
        await world.InteractAsync(name, drop.Id, "小麦种子");
        WorldDrop planted = world.Drops.Single(d => d.Id == drop.Id);
        Assert.That(planted.Name, Is.EqualTo("种有小麦的花盆"));
        Assert.That(world.GetCharacter(name).Inventory.ContainsKey("小麦种子"), Is.False);
        await world.InteractAsync(name, drop.Id, "水壶");
        WorldDrop watered = world.Drops.Single(d => d.Id == drop.Id);
        Assert.That(JsonSerializer.Deserialize<PotState>(watered.Data)!.Water, Is.EqualTo(70));
        world.PickUp(name, drop.Id);
        Assert.That(world.GetCharacter(name).Instances[drop.Id].Data, Is.EqualTo(watered.Data));
        world.SwitchScene("management:beach");
        Assert.That(world.GetCharacter(name).WorldId, Is.EqualTo(home));
        await world.NavigateAsync(name, "management:beach", .5, .5);
        WorldDrop placedAgain = world.Place(name, new(planted.Name, 1), .5, .5, drop.Id);
        Assert.That(placedAgain.Id, Is.EqualTo(drop.Id));
        Assert.That(placedAgain.Data, Is.EqualTo(watered.Data));

        // 推进测试时钟对应的阶段，不等待正式分钟数。
        PotState mature = JsonSerializer.Deserialize<PotState>(placedAgain.Data)! with { Stage = 3, Score = 12 };
        world.UpdateDrop(placedAgain, JsonSerializer.Serialize(mature), []);
        await world.InteractAsync(name, drop.Id, "采集篮");
        WorldDrop harvested = world.Drops.Single(d => d.Name == "小麦");
        Assert.That(harvested.Quantity, Is.EqualTo(4));
        Assert.That(world.GetCharacter(name).StackCount("小麦"), Is.Zero);
        world.PickUp(name, harvested.Id);
        Assert.That(world.GetCharacter(name).StackCount("小麦"), Is.EqualTo(4));
        Assert.That(world.Drops.Single(d => d.Id == drop.Id).Name, Is.EqualTo("花盆"));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(name, drop.Id, "采集篮"));
    }

    [Test]
    public async Task AnimalsConsumeFoodAndEmitActualSpriteSequenceOnlyOnVisibleWorld()
    {
        string name = first.Name;
        world.Produce(name, "kit", [], [new("鸡", 1), new("小麦", 2)]);
        WorldDrop chicken = world.Place(name, new("鸡", 1), .5, .5);
        chicken = world.UpdateDrop(chicken, JsonSerializer.Serialize(new AnimalState(720, Fullness: 30, Age: 2)), []);
        List<SimulationEffect> effects = [];
        SimulationWorld.Instance.EffectPlayed += effects.Add;
        try
        {
            await world.InteractAsync(name, chicken.Id);
            Assert.That(effects.Single().Action, Is.EqualTo("comfort"));
            await world.InteractAsync(name, chicken.Id, "小麦");
            Assert.That(world.GetCharacter(name).StackCount("小麦"), Is.EqualTo(1));
            Assert.That(effects.Last().Action, Is.EqualTo("feed"));
            Assert.That(effects.Last().Frames, Has.Length.EqualTo(4));
            int count = effects.Count;
            world.SwitchScene("management:forest");
            await world.InteractAsync(name, chicken.Id, "小麦");
            Assert.That(effects.Count, Is.EqualTo(count));
            Assert.That(world.GetCharacter(name).StackCount("小麦"), Is.Zero);
            world.PickUp(name, chicken.Id);
            Assert.That(world.GetCharacter(name).Instances[chicken.Id].Data, Does.Contain("Mood"));
        }
        finally { SimulationWorld.Instance.EffectPlayed -= effects.Add; }
    }

    [Test]
    public async Task MiningUsesRealToolAndLooseOreCanBePickedUpByHand()
    {
        string name = first.Name;
        WorldDrop ore = world.Spawn(WorldPlatform.Desktop, new("铁矿脉", 1), .5, .5);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(name, ore.Id, "矿镐"));
        world.Produce(name, "pick", [], [new("矿镐", 1)]);
        for (int i = 0; i < 3; i++) await world.InteractAsync(name, ore.Id, "矿镐");
        Assert.That(world.Drops.Single(d => d.Id == ore.Id).Name, Is.EqualTo("碎石"));
        WorldDrop product = world.Drops.Single(d => d.Name == "铁矿石");
        Assert.That(world.GetCharacter(name).StackCount("矿镐"), Is.EqualTo(1));
        world.PickUp(name, product.Id);
        Assert.That(world.GetCharacter(name).StackCount("铁矿石"), Is.EqualTo(product.Quantity));
    }

    [TestCase("粪便")]
    [TestCase("堆肥")]
    [TestCase("草木灰")]
    public async Task AllFertilizersRestoreTheSameFertility(string item)
    {
        world.Produce(first.Name, "planting", [], [new("花盆", 1), new(item, 1)]);
        WorldDrop pot = world.Place(first.Name, new("花盆", 1), .5, .5);
        Assert.That(SimulationWorld.Instance.CanUse(item), Is.True);
        await world.InteractAsync(first.Name, pot.Id, item);
        PotState state = JsonSerializer.Deserialize<PotState>(world.Drops.Single(drop => drop.Id == pot.Id).Data)!;
        Assert.That(state.Fertility, Is.EqualTo(100));
        Assert.That(world.GetCharacter(first.Name).StackCount(item), Is.Zero);
    }

    [Test]
    public async Task SurvivalAndSimulationShareNeedsAndInventory()
    {
        world.Produce(first.Name, "milk", [], [new("优质牛奶", 1)]);
        ChatActivity activity = (await activities.Activate(first))!;
        LifeSimulationService pressure = activity.Container.Instances.OfType<LifeSimulationService>().Single();
        Assert.That(pressure.IsStarted, Is.True);
        pressure.Configuration = new() { IntervalSeconds = 60, SatietyLoss = 20, HydrationLoss = 25, EnergyLoss = 2 };
        world.AdvanceNeeds(first.Name, world.GetCharacter(first.Name).NeedsCheckedAt!.Value + 60, pressure.Configuration);
        Assert.That(world.GetCharacter(first.Name).Needs, Is.EqualTo(new WorldNeeds(80, 75, 98, 98)));
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        model.Reply = "<Drink itemName='优质牛奶'/>";
        ChatResult result = await activity.ChatBot.ChatAsync("喝牛奶");
        Assert.That(result.Exception, Is.Null);
        WorldCharacter after = world.GetCharacter(first.Name);
        Assert.That(after.Needs, Is.EqualTo(new WorldNeeds(92, 97, 98, 98)));
        Assert.That(after.StackCount("优质牛奶"), Is.Zero);
    }

    [Test]
    public async Task ActualXmlRegistrationMovesAndPlacesOnlySupportedItems()
    {
        world.Produce(first.Name, "chair", [], [new("椅子", 1), new("未知物", 1)]);
        ChatActivity activity = (await activities.Activate(first))!;
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        Assert.That(activity.Container.Instances.OfType<LifeSimulationService>().Count(), Is.EqualTo(1));
        XmlFunctionCaller caller = activity.Container.Instances.OfType<XmlFunctionCaller>().Single();
        Assert.That(caller.HandlerTable.GetAllHandlers().SelectMany(handler => handler.Functions).Select(function => function.Name),
            Does.Contain("PlaceSimulationItem").And.Contain("MoveSimulationItem").And.Not.Contain("Produce"));
        model.Reply = "<PlaceSimulationItem itemName='椅子' x='0.5' y='0.5'/>";
        ChatResult result = await activity.ChatBot.ChatAsync("测试");
        Assert.That(result.Exception, Is.Null);
        WorldDrop chair = world.Drops.Single(drop => drop.Name == "椅子");
        Assert.That(world.GetCharacter(first.Name).StackCount("椅子"), Is.Zero);
        model.Reply = $"<MoveSimulationItem entityId='{chair.Id}' x='0.6' y='0.5'/>";
        result = await activity.ChatBot.ChatAsync("测试");
        Assert.That(result.Exception, Is.Null);
        Assert.That(world.Drops.Single(drop => drop.Id == chair.Id).X, Is.EqualTo(.6));
    }

    [Test]
    public async Task EntityWindowFollowsPluginEvenWithoutAnyOrdinaryCharacters()
    {
        TestApplication host = (TestApplication)(object)app;
        WorldDrop wood = world.Drops.First(item => item.WorldId == "management:forest" && item.Name == "木材");
        WorldDrop chair = world.Spawn("home:" + first.Name, new("椅子", 1), .3, .5);
        first.Modules.Remove(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(first);
        host.Window.Send(new { type = "ready" });
        host.Hud.Send(new { type = "expand", open = true });
        await InspectAsync(wood);

        characters.DeleteCharacter(second);
        characters.DeleteCharacter(first);
        await InspectAsync(chair);
        Assert.That(host.OpenCount, Is.EqualTo(1));
        await WorldPlugin.Uninitialize();
        Assert.That(host.Window.Disposed, Is.True);

        app = DispatchProxy.Create<IAlifeApplication, TestApplication>();
        host = (TestApplication)(object)app;
        await WorldPlugin.Initialize(storage, characters, activities, app, plugins, new(storage, characters),
            NullLogger<WorldPlatform>.Instance, NullLogger<LifeSimulationWindow>.Instance, new(storage));
        world = WorldPlatform.Current;
        host.Window.Send(new { type = "ready" });
        host.Hud.Send(new { type = "expand", open = true });
        await InspectAsync(wood);
        await InspectAsync(chair);
        host.Window.Send(new { type = "move", scene = chair.WorldId, id = chair.Id, x = .6, y = .7, pointerX = .6, pointerY = .7 });
        await ReadProfile(host.Window, chair.Id, chair.WorldId, chair.Revision + 1);
        Assert.That((Current(chair).X, Current(chair).Y), Is.EqualTo((.6, .7)));

        async Task InspectAsync(WorldDrop drop)
        {
            host.Hud.Send(new { type = "view", id = drop.WorldId });
            host.Window.Send(new { type = "inspect", scene = drop.WorldId, id = drop.Id });
            await ReadProfile(host.Window, drop.Id, drop.WorldId, drop.Revision);
        }
    }

    [Test]
    public async Task DesktopBridgeUsesSameWorldInventoryAndExplicitHitRegions()
    {
        string name = first.Name;
        world.Produce(name, "kit", [], [new("桌子", 1), new("花盆", 1), new("小麦种子", 1)]);
        TestApplication host = (TestApplication)(object)app;
        Assert.That(File.Exists(new Uri(host.Options!.Url!).LocalPath), Is.True);
        Assert.That(host.Options.Transparent, Is.True);
        Assert.That(host.Options.TopMost, Is.True);
        Assert.That(host.Window.Regions, Is.Empty);
        WorldDrop table = world.Place(name, new("桌子", 1), .5, .5);
        host.Window.Send(new { type = "ready" });
        await WaitFor(() => host.Window.Messages.Any(m => m.Contains(table.Id)));
        host.Window.Send(new { type = "regions", areas = new[] { new[] { 10, 20, 56, 34 } } });
        await WaitFor(() => host.Window.Regions?.Length == 1);
        Assert.That(host.Window.Regions![0], Is.EqualTo(new Rectangle(10, 20, 56, 34)));
        world.PickUp(name, table.Id);
        await WaitFor(() => world.GetCharacter(name).StackCount("桌子") == 1);
        Assert.That(world.Drops.Any(drop => drop.Id == table.Id), Is.False);

        WorldDrop pot = world.Place(name, new("花盆", 1), .3, .3);
        await world.InteractAsync(name, pot.Id, "小麦种子");
        await WaitFor(() => host.Window.Messages.Any(m => m.Contains(pot.Id) && m.Contains(JsonSerializer.Serialize("种有小麦的花盆"))));
        Assert.That(world.GetCharacter(name).StackCount("小麦种子"), Is.Zero);
    }

    [Test]
    public async Task BackpackAndOverlayUseSameGroundFootprintAndPointerWinsOverSnap()
    {
        TestApplication host = (TestApplication)(object)app;
        world.Produce(first.Name, "pasture", [], [new("草地", 2), new("采集篮", 1)]);
        WorldDrop origin = world.Place(first.Name, new("草地", 1), .31875, .42375);
        host.Hud.Send(new { type = "expand", open = true });
        host.Hud.Send(new { type = "actor", name = first.Name });
        bool HasGrass(string message) => message.Contains(origin.Id) && message.Contains("\"items\":[");
        await WaitFor(() => host.Hud.Messages.Any(HasGrass));
        using JsonDocument message = JsonDocument.Parse(host.Hud.Messages.Last(HasGrass));
        JsonElement grass = message.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "草地");
        JsonElement size = grass.GetProperty("size");
        Assert.That(size.GetProperty("width").GetInt32(), Is.EqualTo(48));
        Assert.That(size.GetProperty("height").GetInt32(), Is.EqualTo(48));
        double x = origin.X + 48d / 1200;
        host.Hud.Send(new { type = "place", actor = first.Name, scene = "desktop", item = "草地", id = (string?)null, x, y = origin.Y });
        await WaitFor(() => world.GetCharacter(first.Name).StackCount("草地") == 0);
        WorldDrop adjacent = world.Drops.Single(d => d.WorldId == "desktop" && d.Id != origin.Id);
        Assert.That((adjacent.X, adjacent.Y), Is.EqualTo((x, origin.Y)));
        host.Hud.Send(new { type = "regions", scene = "desktop", rect = new[] { 420, 220, 140, 120 },
            targets = new[] { new { actor = first.Name, left = .36, top = .41, right = .45, bottom = .6 } } });
        host.Window.Send(new { type = "move", scene = "desktop", id = adjacent.Id, x, y = origin.Y, pointerX = .363, pointerY = .42 });
        await WaitFor(() => world.GetCharacter(first.Name).StackCount("草地") == 1);
        Assert.That(world.Drops.Any(d => d.Id == adjacent.Id), Is.False);
        Assert.That(world.Drops, Does.Contain(origin));
    }

    [Test]
    public async Task DesktopMovesSelectionOnceAndRejectsStaleOrForeignMembers()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        WorldDrop[] row = [
            world.Spawn("desktop", new("黏土堆", 1), 180d / 1200, 258d / 800, """{"Progress":0}"""),
            world.Spawn("desktop", new("树桩", 1), 252d / 1200, 264d / 800),
            world.Spawn("desktop", new("草丛", 1), 324d / 1200, 258d / 800, """{"Progress":0}"""),
            world.Spawn("desktop", new("草丛", 1), 400d / 1200, 258d / 800, """{"Progress":0}""")
        ];
        WorldDrop other = world.Spawn("home:" + first.Name, new("草地", 1), .4, .2);
        WorldDrop foreign = world.Spawn("desktop", new("外部实体", 1), .4, .2);
        window.Send(new { type = "ready" });
        await WaitFor(() => window.Messages.Any(m => row.All(d => m.Contains(d.Id))));
        Assert.That(world.TryEditWorld([new(row[0], """{"Progress":1}""")]), Is.True);
        WorldDrop[] expected = row.Select(Current).ToArray();
        List<IReadOnlyList<WorldEntityChange>> batches = [];
        world.EntitiesChanged += batches.Add;
        void Move(params WorldDrop[] members)
        {
            window.Send(new {
                type = "move", id = members[^1].Id, scene = "desktop",
                members = members.Select(d => new {
                    id = d.Id, fromX = d.X, fromY = d.Y, x = d.X + .1, y = d.Y + .3
                })
            });
        }
        Move(row);
        await WaitFor(() => batches.Count == 1);
        Assert.That(batches.Single(), Has.Count.EqualTo(row.Length));
        foreach (WorldDrop drop in expected)
            Assert.That(Current(drop), Is.EqualTo(drop with { X = drop.X + .1, Y = drop.Y + .3, Revision = drop.Revision + 1 }));
        WorldDrop moved = Current(row[0]);
        WorldDrop[] snapshot = world.Drops.ToArray();
        Move(moved, row[1]);
        Move(moved, other);
        Move(moved, foreign);
        Move(moved, moved);
        await WaitFor(() => window.Messages.Count(m => m.Contains("\"notice\"")) == 4);
        Assert.That(batches, Has.Count.EqualTo(1));
        Assert.That(world.Drops, Is.EquivalentTo(snapshot));
    }

    [Test]
    public async Task UserDropPersistsPreviewAndLeavesOtherMovementFree()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        WorldDrop patch = world.Spawn("desktop", new("草地", 1), .31875, .42375);
        WorldDrop moving = world.Spawn("desktop", new("草地", 1), .7, .7);
        window.Send(new { type = "ready" });
        await WaitFor(() => window.Messages.Any(m => m.Contains(patch.Id)));
        using JsonDocument state = JsonDocument.Parse(window.Messages.Last());
        JsonElement ground = state.RootElement.GetProperty("objects")[0];
        Assert.That(ground.GetProperty("width").GetInt32(), Is.EqualTo(48));
        Assert.That(ground.GetProperty("height").GetInt32(), Is.EqualTo(48));
        window.Send(new { type = "move", scene = "desktop", id = moving.Id, pointerX = .36, pointerY = .43,
            x = patch.X + 48d / 1200, y = patch.Y });
        await WaitFor(() => world.Drops.Any(drop => drop.Id == moving.Id && drop.Y == patch.Y));
        WorldDrop placed = world.Drops.Single(drop => drop.Id == moving.Id);
        Assert.That((placed.X - patch.X) * 1200, Is.EqualTo(48).Within(.00001));
        WorldDrop chicken = world.Spawn("desktop", new("鸡", 1), .6, .6);
        window.Send(new { type = "move", scene = "desktop", id = chicken.Id, pointerX = .28, pointerY = .42,
            x = patch.X - 48d / 1200, y = patch.Y });
        await WaitFor(() => world.Drops.Any(drop => drop.Id == chicken.Id && drop.Y == patch.Y));
        WorldDrop current = world.Drops.Single(drop => drop.Id == chicken.Id);
        WorldDrop walked = world.MoveDrop(current, .281, .424);
        Assert.That((walked.X, walked.Y), Is.EqualTo((.281, .424)));
        await SimulationWorld.Instance.MoveAsync(first.Name, walked, .282, .425);
        Assert.That(world.Drops.Single(drop => drop.Id == chicken.Id).X, Is.EqualTo(.282));
    }

    static async Task WaitFor(Func<bool> ready)
    {
        for (int i = 0; i < 100 && ready() == false; i++) await Task.Delay(20);
        Assert.That(ready(), Is.True);
    }
}
