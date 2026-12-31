using System.Drawing;
using System.Threading.Channels;
using Alife.Client;
using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;
using System.Numerics;
using Alife.Function.DeskPet;
using System.Text.RegularExpressions;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.MessageFilter;
using Alife.Function.VirtualWorld;
using Alife.Function.LifeSimulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Agents;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

[TestFixture, NonParallelizable]
public partial class WorldTests
{
    [Module("世界测试模型", "只返回测试指定的内容")]
    public sealed class TestModel : ILanguageModel
    {
        public string Reply { get; set; } = "";
        public string Last { get; private set; } = "";
        public string SystemPrompt { get; private set; } = "";

        public Task<ChatResult> ChatStreamingAsync(ChatHistoryAgentThread thread, Action<string>? textReceived = null,
            Action<string>? thinkReceived = null, CancellationToken cancellationToken = default)
        {
            Last = thread.ChatHistory.Last().Content!;
            SystemPrompt = string.Join("\n", thread.ChatHistory
                .Where(m => m.Role == Microsoft.SemanticKernel.ChatCompletion.AuthorRole.System).Select(m => m.Content));
            textReceived?.Invoke(Reply);
            thread.ChatHistory.AddAssistantMessage(Reply);
            return Task.FromResult(new ChatResult { AIMessage = Reply, AIThinking = "" });
        }
    }

    public class TestApplication : DispatchProxy
    {
        public IAlifeWindow Window { get; set; } = null!;

        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            method!.Name switch {
                nameof(IAlifeApplication.GetScreenSize) => new System.Drawing.Size(1200, 800),
                nameof(IAlifeApplication.GetDpiScale) => 2.5f,
                nameof(IAlifeApplication.CreateWindowAsync) => Task.FromResult(Window),
                _ => throw new NotSupportedException(method.Name)
            };
    }

    sealed class DesktopWindow : IAlifeWindow
    {
        public event Action<Rectangle>? BoundsChanged;
        public event Action<string>? MessageReceived;
        public Channel<string> Frames { get; } = Channel.CreateUnbounded<string>();
        public int Priority { get; private set; }
        public Task SetTopMostAsync(bool topMost, int priority = 0) { Priority = priority; return Task.CompletedTask; }
        public Task Sending { get; set; } = Task.CompletedTask;
        public bool Disposed { get; private set; }

        public Task Launch() => Task.CompletedTask;
        public Task ShowAsync() => Task.CompletedTask;
        public Task HideAsync() => Task.CompletedTask;
        public Task SetInputRegionsAsync(Rectangle[]? regions) => Task.CompletedTask;
        public Task SetBoundsAsync(Rectangle bounds)
        {
            BoundsChanged?.Invoke(bounds);
            return Task.CompletedTask;
        }

        public void Expand() => Send(new { type = "expand", open = true });
        public void Send(object message) => MessageReceived?.Invoke(System.Text.Json.JsonSerializer.Serialize(message));

        public Task PostMessageAsync(string json)
        {
            Frames.Writer.TryWrite(json);
            return Sending;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    [Module("测试桌宠", "测试位置、动作与显隐")]
    public sealed class TestPet : ChatBehaviour, IDeskPet
    {
        public event Action<string>? OnInput { add { } remove { } }
        public event Action<string>? OnInteracted { add { } remove { } }
        public string[] SupportedExpressions => [];
        public string[] SupportedMotions => ["Sit", "睡觉"];
        public bool Visible { get; private set; } = true;
        public string? Motion { get; private set; }
        public Task ShowUsing(bool isUsing) => Task.CompletedTask;
        public Task ShowSubtitle(string? subtitle) => Task.CompletedTask;
        public Task ShowExpression(string? expression) => Task.CompletedTask;
        public Task<Vector2> GetPosition() => Task.FromResult(position);

        public Task Move(Vector2 offset, float seconds)
        {
            position = Vector2.Min(position + offset, new(960, 720));
            return Task.CompletedTask;
        }

        public Task ShowMotion(string? motion)
        {
            Motion = motion;
            return Task.CompletedTask;
        }

        Task IDeskPet.SetVisibleAsync(bool visible)
        {
            Visible = visible;
            return Task.CompletedTask;
        }

        Vector2 position = new(240, 240);
    }

    [SetUp]
    public async Task Start()
    {
        string root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "World-" + Guid.NewGuid().ToString("N"));
        Paths paths = new(root);
        Directory.CreateDirectory(paths.TempFolderPath);
        provider = new ServiceCollection().AddSingleton<IAlifeFoundation>(paths).BuildServiceProvider();
        provider.InitAlifeFoundation();
        _ = typeof(XmlFunctionCaller).Assembly.GetTypes();
        _ = typeof(MessageFilterService).Assembly.GetTypes();
        _ = typeof(WorldPlatform).Assembly.GetTypes();
        characters = new(storage);
        activities = new(storage, new(storage), characters, new(storage), provider);
        first = characters.CreateCharacter("橙");
        second = characters.CreateCharacter("妙妙商店");
        foreach (Character person in new[] { first, second })
        {
            person.Modules.Add(ModuleSystem.GetModuleId(typeof(TestModel)));

            await characters.SaveCharacter(person);
        }
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
    }

    [TearDown]
    public async Task Stop()
    {
        await WorldPlatform.Uninitialize();
        await activities.Deactivate(first);
        await activities.Deactivate(second);
        await provider.DisposeAsync();
    }

    [Test]
    public async Task DesktopUnloadDuringPendingRefreshDoesNotRestart()
    {
        DesktopWindow window = await LoadDesktopAsync();
        window.Expand();
        world.RegisterWorld("forest", "森林").Dispose();
        await WorldPlatform.Uninitialize();
        Assert.That(window.Disposed, Is.True);
        world.SwitchScene("home:" + first.Name);
        window.Expand();
        await Task.Delay(120);
        Assert.That(window.Frames.Reader.Count, Is.Zero);
    }

    [Test]
    public async Task DesktopPriorityFollowsExpansion()
    {
        DesktopWindow window = await LoadDesktopAsync();
        window.Send(new { type = "ready" });
        Assert.That(window.Priority, Is.EqualTo(1));
        window.Expand();
        Assert.That(window.Priority, Is.EqualTo(3));
        window.Send(new { type = "expand", open = false });
        Assert.That(window.Priority, Is.EqualTo(1));
    }

    [Test]
    public async Task DesktopCoalescesChangesAndDrainsActiveSendBeforeClosing()
    {
        DesktopWindow window = await LoadDesktopAsync();
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Sending = sending.Task;
        window.Expand();
        string frame = await NextFrame();
        Assert.That(frame, Does.Contain("\"scene\":\"desktop\""));
        world.SwitchScene("home:" + first.Name);
        world.SwitchScene("home:" + second.Name);
        sending.SetResult();
        frame = await NextFrame();
        using System.Text.Json.JsonDocument state = System.Text.Json.JsonDocument.Parse(frame);
        Assert.That(state.RootElement.GetProperty("scene").GetString(), Is.EqualTo("home:" + second.Name));

        TaskCompletionSource last = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Sending = last.Task;
        world.SwitchScene(WorldPlatform.Desktop);
        await NextFrame();
        world.SwitchScene("home:" + first.Name);
        Task unloading = WorldPlatform.Uninitialize();
        bool closedDuringSend = window.Disposed;
        last.SetResult();
        await unloading.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.That(closedDuringSend, Is.False);
        Assert.That(window.Disposed, Is.True);
        Assert.That(window.Frames.Reader.Count, Is.Zero);

        Task<string> NextFrame() => window.Frames.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Test]
    public async Task ShopReloadRestoresItsDefinitionAndKeepsAddedModules()
    {
        string[] required = world.Shop.Modules.ToArray();
        Assert.That(required, Does.Contain("Alife.Function.Memory.MemoryService"));
        string current = world.Shop.Prompt;
        string description = world.Shop.Description;
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        world.Shop.Prompt = "手改的交易规则";
        world.Shop.Description = "手改的简介";
        await characters.SaveCharacter(world.Shop);
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.Shop.Prompt, Is.EqualTo(current));
        Assert.That(world.Shop.Description, Is.EqualTo(description));
        Assert.That(world.Shop.Modules, Is.EquivalentTo(required.Append(ModuleSystem.GetModuleId(typeof(TestModel)))));
        await world.TalkAsync(first.Name, "你好");
        TestModel model = (TestModel)activities.GetChatActivity(world.Shop)!.ChatBot.LanguageModel!;
        Assert.That(model.SystemPrompt, Does.Contain("Costs").And.Contain("Products").And.Not.Contain("手改的交易规则"));
        Assert.That(new CharacterSystem(storage).GetAllCharacters().Single(c => c.Owner == WorldPlatform.Owner).Prompt, Is.EqualTo(current));
    }

    [Test]
    public void FootprintsDoNotSnapProgrammaticPositions()
    {
        using IDisposable registration = world.RegisterPlacement("地块", (_, _) => "", 86, 62);
        Assert.That(world.PlacementSize("地块"), Is.EqualTo(new System.Drawing.Size(86, 62)));
        world.Grant(first.Name, new("地块", 2));
        world.Place(first.Name, new("地块", 1), .25, .25);
        WorldDrop next = world.Place(first.Name, new("地块", 1), .323, .253);
        Assert.That((next.X, next.Y), Is.EqualTo((.323, .253)));
        WorldDrop moved = world.MoveDrop(next, .322, .249);
        Assert.That((moved.X, moved.Y), Is.EqualTo((.322, .249)));
    }

    [Test]
    public void DesktopTransfersUseTheViewedSceneAndPreserveInventoryInstances()
    {
        using IDisposable placement = world.RegisterPlacement("盆", (_, item) => item?.Data ?? "幼苗");
        using IDisposable pickup = world.RegisterPickup("盆", drop => drop.Data);
        string scene = "home:" + second.Name;
        world.SwitchScene(scene);
        world.Produce(first.Name, "pot", [], [new("盆", 1)]);
        Assert.Throws<InvalidOperationException>(() => world.Place(first.Name, new("盆", 1), .9, .1, null, WorldPlatform.Desktop));
        WorldDrop pot = world.Place(first.Name, new("盆", 1), .9, .1, null, scene);
        Assert.That((pot.WorldId, pot.X, pot.Y), Is.EqualTo((scene, .9, .1)));
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(WorldPlatform.Desktop));
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, pot.Id));
        Assert.Throws<InvalidOperationException>(() => world.Place(first.Name, new("盆", 1), .9, .1, null, scene));
        WorldDrop grown = world.UpdateDrop(pot, "开花", []);
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, pot.Id, pot.Revision));
        world.PickUp(second.Name, pot.Id, grown.Revision);
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, pot.Id, grown.Revision));
        Assert.That(world.GetCharacter(second.Name).Instances[pot.Id].Data, Is.EqualTo("开花"));
        Assert.Throws<InvalidOperationException>(() => world.Place(second.Name, new("盆", 1), .2, .7, null, scene));
        WorldDrop restored = world.Place(second.Name, new("盆", 1), .2, .7, pot.Id, scene);
        Assert.That((restored.Id, restored.Data), Is.EqualTo((pot.Id, "开花")));
        Assert.That(world.GetCharacter(second.Name).Inventory, Is.Empty);
    }

    [Test]
    public async Task PetFollowsItsOwnerAndRestoresVisibilityWhenWorldUnloads()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        second.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        string home = "home:" + second.Name;
        world.SwitchScene(home);
        ChatActivity owner = (await activities.Activate(first))!;
        TestPet video = owner.Container.Instances.OfType<TestPet>().Single();
        Assert.That(video.Visible, Is.False);
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(WorldPlatform.Desktop));
        ChatActivity other = (await activities.Activate(second))!;
        TestPet neighbor = other.Container.Instances.OfType<TestPet>().Single();
        await world.NavigateAsync(first.Name, home, .25, .5);
        Assert.That(video.Visible, Is.True);
        Assert.That(neighbor.Visible, Is.False);
        world.SwitchScene(WorldPlatform.Desktop);
        Assert.That(video.Visible, Is.False);
        Assert.That(neighbor.Visible, Is.True);
        world.SwitchScene(home);
        Assert.That(video.Visible, Is.True);
        await world.NavigateAsync(first.Name, WorldPlatform.Desktop, .5, .5);
        Assert.That(video.Visible, Is.False);
        await WorldPlatform.Uninitialize();
        Assert.That(video.Visible, Is.True);
        await WorldPlatform.Initialize(storage, characters, activities, app);
        Assert.That(WorldPlatform.Current.Scene, Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(video.Visible, Is.True);
        WorldPlatform.Current.SwitchScene(home);
        Assert.That(video.Visible, Is.False);
    }

    [Test]
    public async Task ChangingPetModuleWhileActiveUsesCurrentSceneAndInstance()
    {
        ChatActivity owner = (await activities.Activate(first))!;
        string home = "home:" + first.Name;
        world.SwitchScene(home);
        Assert.That(world.HasPosition(first.Name), Is.False);
        string module = ModuleSystem.GetModuleId(typeof(TestPet));
        first.Modules.Add(module);
        await characters.SaveCharacter(first);
        TestPet original = owner.Container.Instances.OfType<TestPet>().Single();
        Assert.That(original.Visible, Is.False);
        Assert.That(world.HasPosition(first.Name), Is.True);
        first.Modules.Remove(module);
        await characters.SaveCharacter(first);
        Assert.That(world.HasPosition(first.Name), Is.False);
        Assert.That(world.IsNear(first.Name, WorldPlatform.Desktop, 1, 1), Is.True);
        Assert.That(world.IsNear(first.Name, home, 1, 1), Is.False);
        first.Modules.Add(module);
        await characters.SaveCharacter(first);
        TestPet current = owner.Container.Instances.OfType<TestPet>().Single();
        Assert.That(current, Is.Not.SameAs(original));
        Assert.That(current.Visible, Is.False);
        world.SwitchScene(WorldPlatform.Desktop);
        Assert.That(current.Visible, Is.True);
        Assert.That(original.Visible, Is.False);
    }

    [Test]
    public async Task GroundPickupKeepsCenterNavigationForPetsWithoutBodyInformation()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        await activities.Activate(first);
        using IDisposable pickup = world.RegisterPickup("木材", _ => "");
        WorldDrop wood = world.Spawn(WorldPlatform.Desktop, new("木材", 1), .5, .5);
        await world.PickUpGroundItemAsync(first.Name, wood, new(205, 132, 70, 56));
        WorldCharacter actor = world.GetCharacter(first.Name);
        Assert.That((actor.X, actor.Y), Is.EqualTo((.5, .5)));
        Assert.That(actor.StackCount("木材"), Is.EqualTo(1));
    }

    [Test]
    public async Task NavigationReadsActualPetPosition()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        await activities.Activate(first);
        WorldCharacter location = await world.LocateAsync(first.Name);
        Assert.That((location.X, location.Y), Is.EqualTo((.2, .3)));
        WorldCharacter moved = await world.NavigateAsync(first.Name, "home:" + second.Name, 1, 1);
        Assert.That((moved.X, moved.Y), Is.EqualTo((.8, .9)));
        Assert.That(world.Scene, Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(world.IsNear(first.Name, moved.WorldId, .8, .9), Is.True);
        Assert.That(world.IsNear(first.Name, moved.WorldId, .1, .1), Is.False);
        await activities.Deactivate(first);
        Assert.That(world.IsNear(first.Name, moved.WorldId, .1, .1), Is.True);
        Assert.That(world.IsNear(first.Name, WorldPlatform.Desktop, .8, .9), Is.False);
        Assert.That((await world.LocateAsync(first.Name)).X, Is.Null);
        await activities.Activate(first);
        Assert.That(world.IsNear(first.Name, moved.WorldId, .1, .1), Is.False);
        WorldCharacter reactivated = await world.LocateAsync(first.Name);
        Assert.That((reactivated.X, reactivated.Y), Is.EqualTo((.2, .3)));
        Assert.That(world.IsNear(first.Name, moved.WorldId, .2, .3), Is.True);
        Assert.That(world.IsNear(first.Name, moved.WorldId, .8, .9), Is.False);
    }

    [Test]
    public async Task NoPositionSkipsOnlyDistanceInTheSameWorld()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        ChatActivity activity = (await activities.Activate(first))!;
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        string home = "home:" + first.Name;
        await world.NavigateAsync(first.Name, home, .5, .5);
        Assert.That(world.IsNear(first.Name, home, .01, .99), Is.True);
        Assert.That(world.IsNear(first.Name, WorldPlatform.Desktop, .5, .5), Is.False);

        using IDisposable placement = world.RegisterPlacement("花盆", (_, _) => "");
        using IDisposable pickup = world.RegisterPickup("花盆", drop => drop.Data);
        using IDisposable action = world.RegisterInteraction("花盆", (actor, drop, item) => {
            world.UpdateDrop(actor, drop, "已播种", [new(item!, 1)], []);
            return Task.FromResult("完成");
        }, drop => drop.Data);
        world.Produce(first.Name, "kit", [], [new("花盆", 1), new("种子", 1)]);
        WorldDrop pot = world.Place(first.Name, new("花盆", 1), .01, .99);
        Assert.That(world.GetCharacter(first.Name).StackCount("花盆"), Is.Zero);
        Assert.Throws<InvalidOperationException>(() => world.Place(first.Name, new("花盆", 1), .99, .01));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(first.Name, pot.Id, "其他种子"));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(second.Name, pot.Id, "种子"));
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, pot.Id));
        Assert.That(world.Drops.Single(), Is.EqualTo(pot));

        model.Reply = "<WorldStatus/>";
        await activity.ChatBot.ChatAsync("测试");
        model.Reply = "<!---->";
        await activity.ChatBot.ChatAsync("测试");
        Assert.That(model.Last, Does.Contain(WorldPlatform.ShortId(pot.Id)).And.Not.Contain(pot.Id).And.Not.Contain("需靠近"));
        Assert.That(world.GetCharacter(first.Name).StackCount("种子"), Is.EqualTo(1));
        await world.InteractAsync(first.Name, pot.Id, "种子");
        Assert.That(world.Drops.Single().Data, Is.EqualTo("已播种"));
        Assert.That(world.GetCharacter(first.Name).StackCount("种子"), Is.Zero);
        world.PickUp(first.Name, pot.Id);
        WorldCharacter person = world.GetCharacter(first.Name);
        Assert.That(person.Instances[pot.Id].Data, Is.EqualTo("已播种"));
        Assert.That(person.WorldId, Is.EqualTo(home));
        Assert.That(person.X, Is.Null);
        Assert.That(person.Y, Is.Null);
    }

    [TestCase(.504166682561239, .546296296296296)]
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    public void HarvestAndTimedProductsHaveSeparatePickupAreas(double x, double y)
    {
        string scene = WorldPlatform.Desktop;
        using IDisposable pickup = world.RegisterPickup("小麦", drop => drop.Data);
        WorldDrop source = world.Spawn(scene, new("花盆", 1), x, y, "成熟");
        world.Spawn(scene, new("已有物品", 1), .25, .4);
        WorldDrop animal = world.Spawn(scene, new("动物", 1), 1 - x, 1 - y);
        WorldDrop harvested = world.UpdateDrop(first.Name, source, "空盆", [], [],
            spawnedItems: [new("小麦", 2), new("种子", 1)]);
        world.UpdateDrop(animal, "已产出", [new("蛋", 1), new("优质蛋", 1), new("粪肥", 1)]);
        WorldDrop[] all = world.Drops.ToArray();
        Assert.That(all, Has.Length.EqualTo(8));
        foreach (WorldDrop item in all.Where(d => d.Id != source.Id && d.Id != animal.Id && d.Name != "已有物品"))
        {
            Assert.That(item.X * 480, Is.InRange(36, 444));
            Assert.That(item.Y * 320, Is.InRange(36, 284));
            foreach (WorldDrop other in all.Where(d => d.Id != item.Id))
            {
                double dx = Math.Abs(item.X * 480 - Math.Clamp(other.X * 480, 36, 444));
                double dy = Math.Abs(item.Y * 320 - Math.Clamp(other.Y * 320, 36, 284));
                Assert.That(Math.Max(dx, dy), Is.GreaterThanOrEqualTo(62), $"{item.Name} 与 {other.Name}");
            }
        }
        world.PickUp(first.Name, all.Single(d => d.Name == "小麦").Id);
        Assert.That(world.GetCharacter(first.Name).StackCount("小麦"), Is.EqualTo(2));
        Assert.That(world.Drops.Single(d => d.Id == source.Id), Is.EqualTo(harvested));
        Assert.That((harvested.X, harvested.Y), Is.EqualTo((x, y)));
    }

    [Test]
    public void NoRoomLeavesCostsAndAutomaticProductionUncommitted()
    {
        world.Produce(first.Name, "tools", [], [new("工具", 1)]);
        WorldDrop source = world.Spawn(WorldPlatform.Desktop, new("来源", 1), .5, .5);
        WorldSpawn[] products = Enumerable.Repeat(new WorldSpawn("产物", 1), 100).ToArray();
        int changes = 0;
        world.Changed += () => changes++;
        Assert.Throws<InvalidOperationException>(() =>
            world.UpdateDrop(first.Name, source, "已完成", InteractionRules.HeavyWorkCost(1),
                [new("工具", 1)], [], spawnedItems: products));
        Assert.That(world.UpdateDrop(source, "已完成", products), Is.EqualTo(source));
        Assert.That(changes, Is.Zero);
        Assert.That(world.Drops.Single(), Is.EqualTo(source));
        Assert.That(world.GetCharacter(first.Name).StackCount("工具"), Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
    }

    [Test]
    public async Task WorkCommitsEntityAndEnergyOnceAfterFailedSave()
    {
        string actor = first.Name;
        world.ChangeNeeds(actor, new(0, 0, 0, -98));
        WorldDrop source = world.Spawn(WorldPlatform.Desktop, new("橡树", 1), .5, .5);
        List<(int Before, int After, long Revision)> needs = [];
        List<int> energy = [];
        int updates = 0;
        world.NeedsChanged += (_, before, after) => needs.Add((before.Energy, after.Energy, world.Drops.Single().Revision));
        world.EntitiesChanged += _ => energy.Add(world.GetCharacter(actor).Needs.Energy);
        world.Changed += () => updates++;
        WorldDrop Finish(int energy) => world.UpdateDrop(actor, source, "", InteractionRules.HeavyWorkCost(energy), [], [], "树桩");

        Assert.Throws<InvalidOperationException>(() => Finish(3));
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        using (File.Open(path + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
            Assert.Throws<IOException>(() => Finish(2));
        Assert.That(world.GetCharacter(actor).Needs.Energy, Is.EqualTo(2));
        Assert.That(world.Drops.Single(), Is.EqualTo(source));
        WorldDrop result = Finish(2);
        Assert.Throws<InvalidOperationException>(() => Finish(2));
        Assert.That(needs, Is.EqualTo(new[] { (2, 0, source.Revision + 1) }));
        Assert.That(energy, Is.EqualTo(new[] { 0 }));
        Assert.That(updates, Is.EqualTo(1));

        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.Drops.Single(), Is.EqualTo(result));
        Assert.That(world.GetCharacter(actor).Needs.Energy, Is.Zero);
    }

    [Test]
    public async Task ToolsAndRegistrationControlAccess()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        await activities.Activate(first);
        await world.NavigateAsync(first.Name, WorldPlatform.Desktop, .5, .5);
        using IDisposable door = world.RegisterObject(WorldPlatform.Desktop, new("door", "门", "🚪", .5, .5, Task.FromResult));
        Assert.That(await world.InteractAsync(first.Name, "door"), Is.EqualTo(first.Name));
        WorldDrop source = world.Spawn(WorldPlatform.Desktop, new("石块", 1), .5, .5);
        Assert.Throws<InvalidOperationException>(() => world.PickUp(first.Name, source.Id));
        using IDisposable pickup = world.RegisterPickup("碎石", drop => drop.Data, "工具");
        Assert.Throws<InvalidOperationException>(() => world.UpdateDrop(first.Name, source, "", [], [], "碎石",
            spawnedItems: [new("矿石", 2)], requiredItem: "工具"));
        Assert.That(world.Drops.Single(), Is.EqualTo(source));
        world.Produce(first.Name, "tool", [], [new("工具", 1)]);
        Assert.Throws<InvalidOperationException>(() => world.UpdateDrop(first.Name, source, "", [new("工具", 1)], [],
            "碎石", spawnedItems: [new("矿石", 2), new("无效", -1)]));
        Assert.That(world.GetCharacter(first.Name).StackCount("工具"), Is.EqualTo(1));
        WorldDrop mined = world.UpdateDrop(first.Name, source, "", [], [], "碎石",
            spawnedItems: [new("矿石", 2)], requiredItem: "工具");
        Assert.That(world.Drops.Single(d => d.Name == "矿石").Quantity, Is.EqualTo(2));
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, mined.Id));
        world.PickUp(first.Name, mined.Id);
        Assert.That(world.GetCharacter(first.Name).StackCount("矿石"), Is.Zero);
        Assert.Throws<InvalidOperationException>(() => world.Place(first.Name, new("碎石", 1), .5, .5));
        Assert.That(world.GetCharacter(first.Name).StackCount("碎石"), Is.EqualTo(1));
        pickup.Dispose();
        Assert.Throws<InvalidOperationException>(() => world.PickUp(first.Name, world.Spawn(WorldPlatform.Desktop, new("碎石", 1), .5, .5).Id));
    }

    [Test]
    public async Task UniversalPlacementAndIndependentNavigation()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        second.Modules.Add(ModuleSystem.GetModuleId(typeof(TestPet)));
        await activities.Activate(first);
        await activities.Activate(second);
        using IDisposable forest = world.RegisterWorld("forest", "森林", new WorldEnvironment(70, 80));
        using IDisposable place = world.RegisterPlacement("花盆", (_, instance) => instance?.Data ?? "");
        using IDisposable pickup = world.RegisterPickup("花盆", d => d.Data);
        using IDisposable collect = world.RegisterPickup("落叶", d => d.Data);
        using IDisposable icon = world.RegisterIcon("花盆", "🪴");
        Assert.That(world.GetIcon("花盆"), Is.EqualTo("🪴"));
        Assert.That(world.GetIcon("一堆花盆"), Is.EqualTo("📦"));
        Assert.That(world.GetEnvironment("forest").Humidity, Is.EqualTo(80));
        string home = "home:" + second.Name;
        Assert.That(world.Worlds[home], Is.EqualTo(second.Name + "的家"));
        world.SwitchScene(home);
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(WorldPlatform.Desktop));
        await world.NavigateAsync(first.Name, home, .2, .3);
        world.SwitchScene("forest");
        world.Produce(first.Name, "start", [], [new("花盆", 1), new("种子", 1)]);
        WorldDrop pot = world.Place(first.Name, new("花盆", 1), .2, .3);
        Assert.That(pot.WorldId, Is.EqualTo(home));
        Assert.Throws<InvalidOperationException>(() => world.PickUp(second.Name, pot.Id));
        using IDisposable action = world.RegisterInteraction("花盆", (name, drop, seed) => {
            world.UpdateDrop(name, drop, "已播种", [new(seed!, 1)], []);
            return Task.FromResult("完成");
        }, drop => drop.Data);
        Assert.That(await world.InteractAsync(first.Name, pot.Id, "种子"), Is.EqualTo("完成"));
        world.PickUp(first.Name, pot.Id);
        Assert.That(world.GetCharacter(first.Name).Instances[pot.Id].Data, Is.EqualTo("已播种"));
        world.Give(first.Name, second.Name, new("花盆", 1), pot.Id);
        world.Give(second.Name, first.Name, new("花盆", 1));
        WorldDrop placed = world.Place(first.Name, new("花盆", 1), .2, .3, pot.Id);
        Assert.That(placed.Id, Is.EqualTo(pot.Id));
        Assert.That(placed.Data, Is.EqualTo("已播种"));
        Assert.Throws<InvalidOperationException>(() => world.UpdateDrop(first.Name, pot, "", [], [new("果实", 1)]));
        WorldDrop ripe = world.UpdateDrop(placed, "成熟", [new("落叶", 1)]);
        Assert.Throws<InvalidOperationException>(() => world.UpdateDrop(placed, "成熟", [new("落叶", 1)]));
        WorldDrop leaf = world.Drops.Single(d => d.Name == "落叶");
        Assert.Throws<InvalidOperationException>(() => world.PickUp(first.Name, leaf.Id));
        await world.NavigateAsync(first.Name, home, leaf.X, leaf.Y);
        world.PickUp(first.Name, leaf.Id);
        await world.NavigateAsync(first.Name, home, ripe.X, ripe.Y);
        world.UpdateDrop(first.Name, ripe, "", [], [new("果实", 1)]);
        Assert.Throws<InvalidOperationException>(() => world.UpdateDrop(first.Name, ripe, "", [], [new("果实", 1)]));
        await world.NavigateAsync(second.Name, home, .2, .3);
        int wins = 0;
        Parallel.ForEach(new[] { first.Name, second.Name }, name => {
            try
            {
                world.PickUp(name, pot.Id);
                Interlocked.Increment(ref wins);
            }
            catch (InvalidOperationException e) { Assert.That(e.Message, Does.Contain("已被拾取")); }
        });
        Assert.That(wins, Is.EqualTo(1));
        Assert.That(world.Drops, Is.Empty);
        Assert.That(world.GetCharacter(first.Name).Inventory["果实"], Is.EqualTo(1));
        using IDisposable resource = world.RegisterObject("forest", new("tree", "树", "🌳", .75, .5, Task.FromResult));
        await world.NavigateAsync(first.Name, "forest", .2, .3);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(first.Name, "tree"));
        await world.NavigateAsync(first.Name, "forest", .75, .5);
        Assert.That(await world.InteractAsync(first.Name, "tree"), Is.EqualTo(first.Name));
        resource.Dispose();
        Assert.That(world.GetObjects("forest"), Is.Empty);
        forest.Dispose();
        Assert.That(world.Scene, Is.EqualTo(WorldPlatform.Desktop));
    }

    [Test]
    [Platform("Win")]
    public async Task BrieflyLockedWorldFileCommitsNeedsAndNotifiesOnce()
    {
        string name = first.Name;
        WorldNeeds before = world.ChangeNeeds(name, new(0, 0, 0, -20));
        WorldNeeds after = before with { Energy = 85 };
        List<(string, WorldNeeds, WorldNeeds)> changes = [];
        world.NeedsChanged += (actor, previous, current) => changes.Add((actor, previous, current));
        int updates = 0;
        world.Changed += () => updates++;

        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        Task<WorldNeeds> save;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            save = Task.Run(() => world.ChangeNeeds(name, new(0, 0, 0, 5)));
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(2));
            while (File.Exists(path + ".tmp") == false) await Task.Delay(1, timeout.Token);
            await Task.Delay(10);
        }
        Assert.That(await save, Is.EqualTo(after));
        Assert.That(world.GetCharacter(name).Needs, Is.EqualTo(after));
        Assert.That(changes, Is.EqualTo(new[] { (name, before, after) }));
        Assert.That(updates, Is.EqualTo(1));
        Assert.That(File.Exists(path + ".tmp"), Is.False);

        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.GetCharacter(name).Needs, Is.EqualTo(after));
    }

    [Test]
    public async Task ConsumptionCommitsInventoryNeedsAndReceiptTogether()
    {
        string name = first.Name;
        world.Produce(name, "supply", [], [new("饮料", 2)]);
        WorldNeeds before = world.ChangeNeeds(name, new(-15, -20, 0, -5));
        WorldNeeds delta = new(5, 30, 0, 0);
        WorldNeeds after = new(90, 100, 100, 95);
        List<(string Name, WorldNeeds Before, WorldNeeds After, int Drinks, int Bottles)> changes = [];
        world.NeedsChanged += (actor, previous, current) => {
            WorldCharacter person = world.GetCharacter(actor);
            changes.Add((actor, previous, current, person.StackCount("饮料"), person.StackCount("空瓶")));
        };
        int updates = 0;
        world.Changed += () => updates++;

        void Drink(WorldNeeds effect) => world.Produce(name, "drink", [new("饮料", 1)], [new("空瓶", 1)], effect);

        Assert.Throws<InvalidOperationException>(() =>
            world.Produce(name, "drink", [new("饮料", 3)], [], delta));
        string path = storage.GetObjectAbsolutePath("VirtualWorld/World");
        using (File.Open(path + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
            Assert.Throws<IOException>(() => Drink(delta));
        Assert.That(world.GetCharacter(name).Needs, Is.EqualTo(before));
        Assert.That(world.GetCharacter(name).StackCount("饮料"), Is.EqualTo(2));
        Assert.That(world.GetCharacter(name).StackCount("空瓶"), Is.Zero);
        Assert.That(changes, Is.Empty);
        Assert.That(updates, Is.Zero);

        Drink(delta);
        Drink(delta);
        Assert.Throws<InvalidOperationException>(() => Drink(delta with { Hydration = 31 }));
        Assert.That(changes, Is.EqualTo(new[] { (name, before, after, 1, 1) }));
        Assert.That(updates, Is.EqualTo(1));

        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Drink(delta);
        Assert.That(world.GetCharacter(name).Needs, Is.EqualTo(after));
        Assert.That(world.GetCharacter(name).StackCount("饮料"), Is.EqualTo(1));
        Assert.That(world.GetCharacter(name).StackCount("空瓶"), Is.EqualTo(1));
        int clampedChanges = 0;
        world.NeedsChanged += (_, _, _) => clampedChanges++;
        world.Produce(name, "second", [new("饮料", 1)], [], new(0, 10, 0, 0));
        Assert.That(world.GetCharacter(name).StackCount("饮料"), Is.Zero);
        Assert.That(clampedChanges, Is.Zero);
    }

    [Test]
    public async Task AtomicBalancesReplayPersistenceAndEvents()
    {
        List<WorldNeeds> changes = [];
        world.NeedsChanged += (_, _, needs) => changes.Add(needs);
        world.ChangeNeeds(first.Name, new(1, 1, 1, 1));
        world.ChangeNeeds(first.Name, new(-101, -3, 2, -10));
        Assert.That(changes, Is.EqualTo(new[] { new WorldNeeds(0, 97, 100, 90) }));
        WorldItem[] grant = [new("苹果", 3), new("一堆苹果", 1), new("金币", 5)];
        world.Produce(first.Name, "seed", [], grant);
        Assert.Throws<InvalidOperationException>(() => world.Produce(first.Name, "seed", [], [new("苹果", 4)]));
        Assert.Throws<InvalidOperationException>(() => world.Produce(first.Name, "bad", [new("苹果", 2), new("苹果", 2)], [new("梨", 1)]));
        Assert.Throws<InvalidOperationException>(() => world.Give(first.Name, second.Name, new("苹果", -1)));
        Assert.Throws<InvalidOperationException>(() => world.Give(first.Name, first.Name, new("苹果", 1)));
        world.Give(first.Name, second.Name, new("苹果", 2));
        world.Produce(second.Name, "max", [], [new("金币", int.MaxValue)]);
        Assert.Throws<InvalidOperationException>(() => world.Give(first.Name, second.Name, new("金币", 1)));
        string shopName = world.Shop.Name;
        string shopPrompt = world.Shop.Prompt;
        Assert.That(shopName, Is.Not.EqualTo(second.Name));
        world.Shop.Prompt = "自定义店主";
        await characters.SaveCharacter(world.Shop);
        await WorldPlatform.Uninitialize();
        characters = new(storage);
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        world.Produce(first.Name, "seed", [], grant);
        Assert.That(world.Shop.Name, Is.EqualTo(shopName));
        Assert.That(world.Shop.Prompt, Is.EqualTo(shopPrompt));
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.EquivalentTo(new Dictionary<string, int> {
            ["苹果"] = 1, ["一堆苹果"] = 1, ["金币"] = 5
        }));
        Assert.That(world.GetCharacter(second.Name).Inventory["苹果"], Is.EqualTo(2));
    }

    static async Task Send(ChatActivity activity, string xml)
    {
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        model.Reply = xml;
        ChatResult result = await activity.ChatBot.ChatAsync("测试");
        model.Reply = "";
        Assert.That(result.Exception, Is.Null);
    }

    [Test]
    public async Task RoleSwitchesUpdateHandlersAndModelPromptWithoutChangingData()
    {
        string module = ModuleSystem.GetModuleId(typeof(LifeSimulationService));
        Assert.That(typeof(WorldPlatform).Assembly.GetTypes().Where(ModuleSystem.IsModule), Is.EquivalentTo(new[] { typeof(LifeSimulationService) }));
        world.Produce(first.Name, "setup", [], [new("茶", 3)]);
        world.ChangeNeeds(first.Name, new(-15, 0, 0, 0));
        first.Modules.Add(module);
        await characters.SaveCharacter(first);
        ChatActivity activity = (await activities.Activate(first))!;
        await Check("Give", "AskShop", "FindItems", "ConfirmTrade", "WorldStatus", "WorldTravel", "CharacterStatus", "StartFishing", "WaterPlant");
        await Send(activity, "<CharacterStatus/>");
        await Send(activity, "<!---->");
        TestModel model = (TestModel)activity.ChatBot.LanguageModel!;
        Assert.That(model.Last, Does.Contain("饱食 85").And.Contain("茶 × 3").And.Not.Contain("场景对象"));
        await Send(activity, "<WorldStatus/>");
        await Send(activity, "<!---->");
        Assert.That(model.Last, Does.Contain("主人的桌面").And.Not.Contain("背包："));
        first.Modules.Remove(module);
        await characters.SaveCharacter(first);
        await Check();
        await activities.Deactivate(first);
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        activity = (await activities.Activate(first))!;
        await Check();
        Assert.That(world.GetCharacter(first.Name).StackCount("茶"), Is.EqualTo(3));
        Assert.That(world.GetCharacter(first.Name).Needs.Satiety, Is.EqualTo(85));

        async Task Check(params string[] expected)
        {
            await Send(activity, "<!---->");
            XmlFunctionCaller? caller = activity.Container.Instances.OfType<XmlFunctionCaller>().SingleOrDefault();
            string[] tracked = ["Broadcast", "Call", "Give", "AskShop", "FindItems", "ConfirmTrade", "CharacterStatus", "WorldStatus", "WorldTravel", "WorldInteract", "StartFishing", "WaterPlant"];
            string[] tools = caller?.HandlerTable.GetAllHandlers().SelectMany(h => h.Functions).Select(f => f.Name).ToArray() ?? [];
            Assert.That(tools.Distinct().Count(), Is.EqualTo(tools.Length));
            Assert.That(tools.Where(tool => tracked.Contains(tool)), Is.EquivalentTo(expected));
            string prompt = ((TestModel)activity.ChatBot.LanguageModel!).SystemPrompt;
            string[] exposed = Regex.Matches(prompt, @"<(Broadcast|Call|Give|AskShop|FindItems|ConfirmTrade|CharacterStatus|WorldStatus|WorldTravel|WorldInteract|StartFishing|WaterPlant)\b")
                .Select(m => m.Groups[1].Value).ToArray();
            Assert.That(exposed, Is.EquivalentTo(expected), prompt);
        }
    }

    [Test]
    public async Task BackpackGivesRealItemsToOrdinaryCharactersWithoutCommunication()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        ChatActivity buyer = (await activities.Activate(first))!;
        ChatActivity recipient = (await activities.Activate(second))!;
        world.Produce(first.Name, "seed", [], [new("金币", 20), new("苹果", 2)]);
        await Send(buyer, $"<Give target='{world.Shop.Name}'>苹果</Give>");
        await Send(buyer, $"<Give target='{second.Name}' quantity='2'>苹果</Give>");
        Assert.That(world.GetCharacter(second.Name).Inventory["苹果"], Is.EqualTo(2));
        Assert.That(world.GetCharacter(first.Name).StackCount("苹果"), Is.Zero);
        await Send(recipient, "<!---->");
        Assert.That(((TestModel)recipient.ChatBot.LanguageModel!).Last, Does.Contain("已放入背包"));
        await Send(buyer, $"<Give target='{second.Name}' quantity='-1'>金币</Give>");
        Assert.That(world.GetCharacter(first.Name).Inventory["金币"], Is.EqualTo(20));
        Assert.That(world.GetCharacter(second.Name).Inventory.ContainsKey("金币"), Is.False);
    }

    [Test]
    public async Task VendingQuoteWaitsForOneOrdinaryCharacterCardAndIsSeparateFromAiOrders()
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        world.Grant(first.Name, new("金币", 9));
        Guid counter = Guid.NewGuid();
        await world.TalkAsync(null, "你好", counter);
        TestModel shop = (TestModel)activities.GetChatActivity(world.Shop)!.ChatBot.LanguageModel!;
        shop.Reply = """{"Message":"给你两颗。","Costs":{"金币":8},"Products":{"草莓":2}}<!---->""";
        WorldPlatform.Offer personal = (await world.TalkAsync(first.Name, "买草莓")).Offer!;
        WorldPlatform.Offer order = (await world.TalkAsync(null, "买草莓", counter)).Offer!;
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.EquivalentTo(new Dictionary<string, int> { ["金币"] = 9 }));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.ConfirmAsync(first.Name, order.Id));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, order.Id, Guid.NewGuid()));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(world.Shop.Name, order.Id, counter));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(second.Name, order.Id, counter));
        Assert.That(world.GetCharacter(second.Name).Inventory, Is.Empty);
        WorldCharacter paid = (await world.SettleAsync(first.Name, order.Id, counter)).After;
        Assert.That(paid.Inventory["金币"], Is.EqualTo(1));
        Assert.That(paid.Inventory["草莓"], Is.EqualTo(2));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, order.Id, counter));
        Assert.That(world.GetOffer(first.Name), Is.EqualTo(personal));

        order = (await world.TalkAsync(null, "再来两颗", counter)).Offer!;
        shop.Reply = """{"Message":"这回送给你","Costs":{},"Products":{"草莓":2}}<!---->""";
        WorldPlatform.Offer gift = (await world.TalkAsync(null, "可以送我吗", counter)).Offer!;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, order.Id, counter));
        await world.SettleAsync(second.Name, gift.Id, counter);
        Assert.That(world.GetCharacter(second.Name).Inventory["草莓"], Is.EqualTo(2));
        Assert.That(activities.GetChatActivity(second), Is.Null);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, gift.Id, counter));

        order = (await world.TalkAsync(null, "再问", counter)).Offer!;
        world.CloseCounter(counter);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, order.Id, counter));
    }

    [Test]
    public async Task ShopSeesOnlyCommittedTradesAndAddsOneToTheExistingStack()
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        ChatActivity activity = (await activities.Activate(world.Shop))!;
        TestModel shop = (TestModel)activity.ChatBot.LanguageModel!;
        Guid counter = Guid.NewGuid();
        ChatActivity recipient = (await activities.Activate(first))!;
        TestModel customer = (TestModel)recipient.ChatBot.LanguageModel!;
        world.Grant(first.Name, new("袜子", 3));
        shop.Reply = """{"Message":"一双五金币。","Costs":{"金币":5},"Products":{"袜子":1}}<!---->""";
        WorldPlatform.Offer quote = (await world.TalkAsync(null, "我要买你的袜子", counter)).Offer!;
        int messages = activity.ChatBot.ChatHistory.Count;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, quote.Id, counter));
        Assert.That(activity.ChatBot.ChatHistory, Has.Count.EqualTo(messages));
        await Send(recipient, "<!---->");
        Assert.That(customer.Last, Does.Not.Contain("袜子"));

        TaskCompletionSource delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        recipient.ChatBot.ChatOver += () => delivered.TrySetResult();
        world.Grant(first.Name, new("金币", 5));
        (_, WorldCharacter before, WorldCharacter after) = await world.SettleAsync(first.Name, quote.Id, counter);
        Assert.That(before.StackCount("袜子"), Is.EqualTo(3));
        Assert.That(after.StackCount("袜子"), Is.EqualTo(4));
        Assert.That(after.StackCount("金币"), Is.Zero);
        await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(customer.Last, Does.Contain(world.Shop.Name).And.Contain("主人").And.Contain("袜子 × 1").And.Contain("金币 × 5"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, quote.Id, counter));
        await Send(recipient, "<!---->");
        Assert.That(customer.Last, Does.Not.Contain("袜子"));
        Assert.That(activity.ChatBot.ChatHistory, Has.Count.EqualTo(messages + 1));
        Assert.That(activity.ChatBot.ChatHistory.Last().Content,
            Does.Contain("已成交").And.Contain(first.Name).And.Contain("袜子 × 1").And.Contain("金币 × 5"));
    }

    [Test]
    public async Task NegotiatedPriceAppliesOnlyToTheCurrentOrder()
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        TestModel shop = (TestModel)(await activities.Activate(world.Shop))!.ChatBot.LanguageModel!;
        world.Grant(first.Name, new("金币", 30));
        Guid counter = Guid.NewGuid();
        shop.Reply = """{"Message":"鸡尾酒一杯，现调现卖。","Costs":{"金币":12},"Products":{"鸡尾酒":1}}<!---->""";
        WorldPlatform.Offer original = (await world.TalkAsync(null, "来个鸡尾酒", counter)).Offer!;
        Assert.That(original.Costs.Single(), Is.EqualTo(new WorldItem("金币", 12)));

        shop.Reply = """{"Message":"破例给你打个折。","Costs":{"金币":9},"Products":{"鸡尾酒":1}}<!---->""";
        WorldPlatform.Offer discount = (await world.TalkAsync(null, "太贵了能打折吗", counter)).Offer!;
        Assert.That(discount.Costs.Single(), Is.EqualTo(new WorldItem("金币", 9)));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, original.Id, counter));
        Assert.That((await world.SettleAsync(first.Name, discount.Id, counter)).After.StackCount("金币"), Is.EqualTo(21));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.SettleAsync(first.Name, discount.Id, counter));
        Assert.That(shop.Last, Does.Not.Contain("相关单价"));

        shop.Reply = """{"Message":"原价十二金币。","Costs":{"金币":12},"Products":{"鸡尾酒":1}}""";
        WorldPlatform.Offer next = (await world.TalkAsync(null, "再来一杯鸡尾酒", counter)).Offer!;
        Assert.That(next.Costs.Single().Quantity, Is.EqualTo(12));
        foreach (string reply in new[] { """{"Message":"我是妙妙。","Costs":{},"Products":{}}<!---->""", """{"Message":"我是妙妙。"}""" })
        {
            shop.Reply = reply;
            (string message, WorldPlatform.Offer? offer) = await world.TalkAsync(null, "你是谁", counter);
            Assert.That(message, Is.EqualTo("我是妙妙。"));
            Assert.That(offer, Is.Null);
            Assert.That(world.GetOffer(null, counter), Is.Null);
        }
        shop.Reply = """{"Message":"少填了商品。","Costs":{"金币":12},"Products":{}}""";
        Assert.That((await world.TalkAsync(null, "买一杯", counter)).Message, Does.Contain("清单"));

        shop.Reply = """{"Message":"九金币有点低了。"}""";
        Assert.That((await world.TalkAsync(first.Name, "鸡尾酒九金币一杯行吗？")).Offer, Is.Null);
        shop.Reply = """{"Message":"两杯一起买有优惠。","Costs":{"金币":16},"Products":{"鸡尾酒":2}}""";
        WorldPlatform.Offer pair = (await world.TalkAsync(first.Name, "两杯便宜点？")).Offer!;
        Assert.That(pair.Costs.Single().Quantity, Is.EqualTo(16));
        await world.ConfirmAsync(first.Name, pair.Id);
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(5));
        Assert.That(world.GetCharacter(first.Name).StackCount("鸡尾酒"), Is.EqualTo(3));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public async Task InvalidTradeQuantitiesCannotBeSettled(int quantity)
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        TestModel shop = (TestModel)(await activities.Activate(world.Shop))!.ChatBot.LanguageModel!;
        shop.Reply = $$$"""{"Message":"两杯","Costs":{"金币":{{{quantity}}}},"Products":{"果汁":2}}""";
        Assert.ThrowsAsync<InvalidOperationException>(async () => await world.TalkAsync(first.Name, "两杯果汁"));
        Assert.That(world.GetOffer(first.Name), Is.Null);
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.Empty);
    }

    [Test]
    public async Task TradeRuleChecksBothQuotationAndSettlementAndCanBeRemoved()
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        TestModel shop = (TestModel)(await activities.Activate(world.Shop))!.ChatBot.LanguageModel!;
        shop.Reply = """{"Message":"送一杯","Costs":{},"Products":{"果汁":1}}""";
        WorldPlatform.Offer offer = (await world.TalkAsync(first.Name, "送果汁")).Offer!;
        using (world.RegisterTradeRule("暂停售卖果汁", (_, products) => {
            if (products.Any(item => item.Name == "果汁")) throw new InvalidOperationException("暂停售卖");
        }))
        {
            Assert.ThrowsAsync<InvalidOperationException>(() => world.ConfirmAsync(first.Name, WorldPlatform.ShortId(offer.Id)));
            Assert.ThrowsAsync<InvalidOperationException>(async () => await world.TalkAsync(first.Name, "再来一杯"));
            Assert.That(world.GetCharacter(first.Name).Inventory, Is.Empty);
        }
        WorldPlatform.Offer fresh = (await world.TalkAsync(first.Name, "果汁")).Offer!;
        await world.ConfirmAsync(first.Name, WorldPlatform.ShortId(fresh.Id));
        Assert.That(world.GetCharacter(first.Name).StackCount("果汁"), Is.EqualTo(1));
    }

    [Test]
    public async Task MixedBarterCommitsOnceOnlyIfBothSidesFit()
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        ChatActivity activity = (await activities.Activate(world.Shop))!;
        TestModel shop = (TestModel)activity.ChatBot.LanguageModel!;
        world.Produce(first.Name, "stock", [], [new("木材", 2), new("金币", 4), new("蘑菇", 2), new("饼干", int.MaxValue)]);
        shop.Reply = """{"Message":"一起换。","Costs":{"木材":2,"蘑菇":2,"金币":5},"Products":{"斧头":1,"饼干":3,"树枝":4}}<!---->""";
        WorldPlatform.Offer offer = (await world.TalkAsync(first.Name, "木材、蘑菇加金币换斧头、饼干和树枝")).Offer!;
        Assert.That(shop.Last, Does.Contain("木材").And.Contain("蘑菇"));
        Assert.That(offer.ToString(), Does.Contain("木材 × 2").And.Contain("金币 × 5").And.Contain("饼干 × 3"));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.ConfirmAsync(first.Name, offer.Id));
        world.Grant(first.Name, new("金币", 1));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.ConfirmAsync(first.Name, offer.Id));
        Assert.That(world.GetCharacter(first.Name).StackCount("斧头"), Is.Zero);
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(2));
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(5));
        world.Give(first.Name, second.Name, new("饼干", int.MaxValue));
        string reply = await world.ConfirmAsync(first.Name, offer.Id);
        Assert.That(reply, Does.Contain("斧头 × 1").And.Contain("饼干 × 3").And.Contain("树枝 × 4"));
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.EquivalentTo(new Dictionary<string, int> {
            ["斧头"] = 1, ["饼干"] = 3, ["树枝"] = 4
        }));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.ConfirmAsync(first.Name, offer.Id));
        Assert.That(activity.ChatBot.ChatHistory.Last().Content, Does.Contain("木材 × 2").And.Contain("树枝 × 4"));
    }

    [TestCase("""{"Message":"漏填","Products":{"斧头":1}}""")]
    [TestCase("""{"Message":"空单","Costs":{"木材":1},"Products":{}}""")]
    [TestCase("""{"Message":"溢出","Costs":{"木材":1},"Products":{"斧头":2147483648}}""")]
    [TestCase("""{"Message":"重名","Costs":{"木材":1,"木材":2},"Products":{"斧头":1}}""")]
    public async Task InvalidTradeCannotReplaceTheCurrentOfferWithAGift(string json)
    {
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        TestModel shop = (TestModel)(await activities.Activate(world.Shop))!.ChatBot.LanguageModel!;
        shop.Reply = """{"Message":"换","Costs":{"木材":2},"Products":{"鸡蛋":1}}""";
        WorldPlatform.Offer original = (await world.TalkAsync(first.Name, "换鸡蛋")).Offer!;
        shop.Reply = json;
        Assert.That((await world.TalkAsync(first.Name, "再谈谈")).Offer, Is.Null);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.ConfirmAsync(first.Name, original.Id));
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.Empty);
    }

    [Test]
    public async Task ShopOnlyTradesDirectlyWithPersistentShopkeeper()
    {
        first.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        ChatActivity buyer = (await activities.Activate(first))!;
        TestModel model = (TestModel)buyer.ChatBot.LanguageModel!;
        world.Produce(first.Name, "seed", [], [new("金币", 20), new("黏土", 3)]);
        string call = "<AskShop>想要商品</AskShop>";
        await Send(buyer, call);
        TestModel shop = (TestModel)activities.GetChatActivity(world.Shop)!.ChatBot.LanguageModel!;
        Assert.That(shop.Last, Does.Contain("<!---->"));
        shop.Reply = """{"Message":"请看报价","Costs":{"金币":8},"Products":{"水":2}}<!---->""" + "\n";
        await Send(buyer, call);
        Assert.That(world.GetOffer(first.Name)!.Costs.Single().Quantity, Is.EqualTo(8));
        await Send(buyer, "<!---->");
        string id = Regex.Match(model.Last, "id=([0-9]{6})").Groups[1].Value;
        Assert.That(id, Has.Length.EqualTo(6));
        string accept = $"<ConfirmTrade id='{id}'/>";
        await Send(buyer, accept);
        await Send(buyer, accept);
        Assert.That(model.Last, Does.Contain("成交，已收到水 × 2").And.Not.Contain("主人"));
        Assert.That(activities.GetChatActivity(world.Shop)!.ChatBot.ChatHistory.Count(
            message => message.Content?.StartsWith("[系统成交回执]") == true), Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).Inventory["金币"], Is.EqualTo(12));
        Assert.That(world.GetCharacter(first.Name).Inventory["水"], Is.EqualTo(2));
        shop.Reply = """{"Message":"收购水","Costs":{"水":1},"Products":{"金币":3}}""";
        string sell = await Quote("卖一瓶水");
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(12));
        Assert.That(world.GetCharacter(first.Name).StackCount("水"), Is.EqualTo(2));
        await Send(buyer, sell);
        await Send(buyer, sell);
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(15));
        Assert.That(world.GetCharacter(first.Name).StackCount("水"), Is.EqualTo(1));
        shop.Reply = """{"Message":"收购作物","Costs":{"小麦":2},"Products":{"金币":6}}""";
        world.Produce(first.Name, "harvest", [], [new("小麦", 2)]);
        sell = await Quote("卖两份小麦");
        world.Give(first.Name, second.Name, new("小麦", 1));
        await Send(buyer, sell);
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(15));
        Assert.That(world.GetCharacter(first.Name).StackCount("小麦"), Is.EqualTo(1));
        world.Give(second.Name, first.Name, new("小麦", 1));
        await Send(buyer, sell);
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(21));
        Assert.That(world.GetCharacter(first.Name).StackCount("小麦"), Is.Zero);
        shop.Reply = """{"Message":"可以","Costs":{"黏土":3},"Products":{"花盆":1}}""";
        await Send(buyer, await Quote("用黏土合成花盆"));
        Assert.That(world.GetCharacter(first.Name).Inventory["花盆"], Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).Inventory.ContainsKey("黏土"), Is.False);
        Assert.That(world.ItemNames, Does.Contain("黏土"));
        shop.Reply = """{"Message":"不允许","Costs":{},"Products":{"金币":1}}""";
        await Send(buyer, call);
        Assert.That(world.GetOffer(first.Name), Is.Null);
        shop.Reply = """{"Message":"这次送你两份","Costs":{},"Products":{"零食":2}}""";
        for (int i = 0; i < 2; i++)
        {
            string gift = await Quote("能送些零食吗");
            Assert.That(world.GetCharacter(first.Name).StackCount("零食"), Is.EqualTo(2 * i));
            await Send(buyer, gift);
            await Send(buyer, gift);
        }
        Assert.That(world.GetCharacter(first.Name).StackCount("零食"), Is.EqualTo(4));
        Assert.That(world.GetCharacter(first.Name).StackCount("金币"), Is.EqualTo(21));
        shop.Reply = """{"Message":"整单收。","Costs":{"水":1,"零食":3,"花盆":1},"Products":{"金币":4,"苹果":2}}""";
        await Send(buyer, await Quote("水、零食和花盆一起换金币和苹果"));
        Assert.That(world.GetCharacter(first.Name).Inventory, Is.EquivalentTo(new Dictionary<string, int> {
            ["金币"] = 25, ["苹果"] = 2, ["零食"] = 1
        }));

        async Task<string> Quote(string request)
        {
            await Send(buyer, $"<AskShop>{request}</AskShop>");
            await Send(buyer, "<!---->");
            string quoteId = Regex.Match(model.Last, "id=([0-9]{6})").Groups[1].Value;
            Assert.That(quoteId, Has.Length.EqualTo(6));
            return $"<ConfirmTrade id='{quoteId}'/>";
        }

    }

    async Task<DesktopWindow> LoadDesktopAsync()
    {
        await WorldPlatform.Uninitialize();
        DesktopWindow window = new();
        ((TestApplication)(object)app).Window = window;
        string root = AlifePath.RuntimeFolderPath;
        PluginContext context = new(Path.Combine(root, "Plugins"), Path.Combine(root, "Compiled"), new(), null!);
        PluginSystem plugins = new(new PluginMarket(context, null!, null!, Path.Combine(root, "Market")), context);
        await WorldPlatform.LoadAsync(storage, characters, activities, app, plugins, new(storage, characters), NullLogger<WorldPlatform>.Instance);
        world = WorldPlatform.Current;
        return window;
    }

    sealed class Paths(string root) : IAlifeFoundation
    {
        public string AppVersion => "5.8.4";
        public string StorageFolderPath => Path.Combine(root, "Storage");
        public string RuntimeFolderPath => Path.Combine(root, "Runtime");
        public string TempFolderPath => Path.Combine(root, "Temp");
    }

    readonly IAlifeApplication app = DispatchProxy.Create<IAlifeApplication, TestApplication>();
    readonly StorageSystem storage = new();
    ServiceProvider provider = null!;
    CharacterSystem characters = null!;
    ChatActivitySystem activities = null!;
    WorldPlatform world = null!;
    Character first = null!;
    Character second = null!;
}
