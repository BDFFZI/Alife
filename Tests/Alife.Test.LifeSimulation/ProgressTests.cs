using System.Numerics;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    TaskProgress? Progress(WorldDrop target)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop drop = Current(target);
        return simulation.Status(drop, world.Drops).Progress ?? simulation.RestAt(drop)?.Progress;
    }

    [Test]
    public async Task ForestTimberCanBeGatheredWithoutAnAxe()
    {
        Forest forest = new();
        Assert.That(forest.Resources, Does.Contain("木材"));
        WorldDrop timber = world.Drops.Single(drop => drop.WorldId == forest.Id && drop.Name == "木材");
        Assert.That(timber.Quantity, Is.EqualTo(1));
        await world.NavigateAsync(first.Name, forest.Id, timber.X, timber.Y);
        await InvokeAction(await ActionTable(), "GatherResource", timber);
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(1));
    }

    [TestCase("橡树", "ChopTree", "斧头", 300, "木材", 15, 20)]
    [TestCase("梨树", "ChopTree", "斧头", 180, "木材", 8, 12)]
    [TestCase("铜矿脉", "MineOre", "矿镐", 120, "铜矿石", 6, 8)]
    [TestCase("铁矿脉", "MineOre", "矿镐", 180, "铁矿石", 9, 12)]
    [TestCase("金矿脉", "MineOre", "矿镐", 240, "金矿石", 12, 16)]
    public async Task EntityAssistCompletesOneRealJob(string name, string action, string tool, int seconds, string product, int min, int max)
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        world.Produce(first.Name, "tools", [], [new(tool, 1)]);
        WorldDrop target = world.Spawn("desktop", new(name, 1), .4, .5);
        window.Send(new { type = "ready" });
        await InvokeAction(await ActionTable(), action, target);
        TaskProgress progress = Progress(target)!;
        Assert.That(progress.Total, Is.EqualTo(seconds));
        string icon = tool == "斧头" ? "../Icons/axe.png" : "../Icons/pickaxe.png";
        await WaitFor(() => window.Messages.Any(message => message.Contains(progress.Ticket) && message.Contains($"\"icon\":\"{icon}\"")));
        object gesture = new { type = "assist", scene = "desktop", id = target.Id, ticket = progress.Ticket };
        int cost = seconds / 60;
        for (int i = 1; i <= 4; i++)
        {
            window.Send(gesture);
            await WaitFor(() => Progress(target)?.Remaining <= seconds - i * seconds / 5);
            Assert.That(Current(target), Is.EqualTo(target));
            Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - cost * i / 5));
        }
        window.Send(gesture);
        window.Send(gesture);
        await WaitFor(() => Current(target).Name != name);
        Assert.That(Progress(target), Is.Null);
        Assert.That(world.Drops.Single(d => d.WorldId == "desktop" && d.Name == product).Quantity, Is.InRange(min, max));
        Assert.That(world.GetCharacter(first.Name).StackCount(tool), Is.EqualTo(1));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - cost));
    }

    [Test]
    public async Task MiningPausesAtTheAffordablePercentageAndResumesAfterRest()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        XmlHandlerTable table = await ActionTable();
        world.Produce(first.Name, "tool", [], [new("矿镐", 1)]);
        WorldDrop ore = world.Spawn("desktop", new("铜矿脉", 1), .4, .5);
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .7, .5);
        world.ChangeNeeds(first.Name, new(0, 0, 0, -99));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        await InvokeAction(table, "MineOre", ore);
        string oldTicket = Progress(ore)!.Ticket;
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 120000);
        Assert.That(notices.Single(), Does.Contain("精力"));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.Zero);
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        Assert.That(Current(ore), Is.EqualTo(ore));
        Assert.That(world.Drops.Any(d => d.WorldId == "desktop" && d.Name == "铜矿石"), Is.False);
        Assert.That(Progress(ore), Is.Null);
        Assert.CatchAsync(() => InvokeAction(table, "MineOre", ore));

        await InvokeAction(table, "Sleep", bed);
        await simulation.AdvanceRestAsync(900);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(4));
        await InvokeAction(table, "MineOre", ore);
        Assert.That(simulation.RestAt(bed)!.Actor, Is.Null);
        await simulation.AssistAsync(Current(ore), oldTicket);
        TaskProgress resumed = Progress(ore)!;
        Assert.That(resumed.Remaining, Is.InRange(58, 60));
        for (int i = 0; i < 3; i++) await simulation.AssistAsync(Current(ore), resumed.Ticket);
        Assert.That(Current(ore).Name, Is.EqualTo("碎石"));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(3));
        Assert.That(notices, Has.Count.EqualTo(2));
        Assert.That(notices.Last(), Does.Contain("铜矿石"));
    }

    [TestCase(-100, 0, "饱食")]
    [TestCase(0, -100, "水分")]
    public async Task EmptyNeedsPauseProgressButAllowDraggingAndEating(int satiety, int hydration, string reason)
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        XmlHandlerTable table = await ActionTable();
        world.Produce(first.Name, "tool", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("梨树", 1), .4, .5);
        WorldDrop apple = world.Spawn("desktop", new("苹果", 1), .8, .5);
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        await InvokeAction(table, "ChopTree", tree);
        SimulationWorld simulation = SimulationWorld.Instance;
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 60000);
        world.ChangeNeeds(first.Name, new(satiety, hydration, 0, 0));
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        Assert.That(notices.Single(), Does.Contain(reason));
        Assert.That(Current(tree), Is.EqualTo(tree));
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(99));
        Assert.CatchAsync(() => InvokeAction(table, "ChopTree", tree));
        window.Send(new { type = "move", scene = "desktop", id = apple.Id, x = .6, y = .5, pointerX = .6, pointerY = .5 });
        await WaitFor(() => Current(apple).X == .6);
        await InvokeAction(table, "GatherResource", apple);
        await InvokeAction(table, "Eat", item: "苹果");
        await InvokeAction(table, "ChopTree", tree);
        Assert.That(Progress(tree)!.Remaining, Is.InRange(118, 120));
    }

    [Test]
    public async Task WalkingAwayCancelsWorkEvenDuringAssist()
    {
        (XmlHandlerTable table, PosePet pet) = await PetActions();
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        world.Produce(first.Name, "tools", [], [new("斧头", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("苹果树", 1), .5, .5);
        await InvokeAction(table, "ChopTree", tree);
        string ticket = Progress(tree)!.Ticket;
        WorldDrop other = world.Spawn("desktop", new("梨树", 1), .05, .05);
        Vector2 previous = pet.Position;
        Assert.CatchAsync(() => InvokeAction(table, "ChopTree", other));
        Assert.That(pet.Position, Is.EqualTo(previous));
        pet.Position = Vector2.Zero;
        await SimulationWorld.Instance.AssistAsync(tree, ticket);
        await SimulationWorld.Instance.AssistAsync(tree, ticket);
        Assert.That(notices.Single(), Does.Contain("你已离开苹果树"));
        Assert.That(Progress(tree), Is.Null);
        Assert.That(Current(tree), Is.EqualTo(tree));
    }

    [TestCase("move", "铁矿脉已被移动")]
    [TestCase("pickup", "铁矿脉已被收起")]
    [TestCase("change", "铁矿脉已变化")]
    [TestCase("tool", "缺少矿镐")]
    public async Task MiningInterruptionReportsTheCauseOnceWithoutLoot(string change, string reason)
    {
        world.Produce(first.Name, "tool", [], [new("矿镐", 1)]);
        WorldDrop ore = world.Spawn("desktop", new("铁矿脉", 1), .5, .5);
        await InvokeAction(await ActionTable(), "MineOre", ore);
        string ticket = Progress(ore)!.Ticket;
        TestModel model = (TestModel)activities.GetChatActivity(first)!.ChatBot.LanguageModel!;
        model.Reply = "<!---->";
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (actor, text) => notices.Add(actor + text);
        switch (change)
        {
            case "move": world.MoveDrop(ore, .53, .5); break;
            case "pickup": world.PickUp(first.Name, ore.Id); break;
            case "change": Assert.That(world.TryEditWorld([new(ore, Name: "碎石")])); break;
            case "tool": world.Give(first.Name, second.Name, new("矿镐", 1)); break;
        }
        SimulationWorld simulation = SimulationWorld.Instance;
        await simulation.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        await simulation.AssistAsync(ore, ticket);
        Assert.That(notices.Single(), Is.EqualTo($"{first.Name}铁矿脉作业中断，{reason}。"));
        Assert.That(world.GetCharacter(first.Name).Activity, Is.Null);
        Assert.That(world.Drops.Any(drop => drop.WorldId == "desktop" && drop.Name == "铁矿石"), Is.False);
        await WaitFor(() => model.LastInput.Contains(reason));
        Assert.That(model.LastInput.Split(reason), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task RipeningAndSwitchingTheViewDoNotInterruptChopping()
    {
        world.Produce(first.Name, "tools", [], [new("斧头", 1), new("采集篮", 1)]);
        WorldDrop tree = world.Spawn("desktop", new("梨树", 1), .5, .5);
        await world.InteractAsync(first.Name, tree.Id, "采集篮");
        tree = Current(tree);
        await InvokeAction(await ActionTable(), "ChopTree", tree);
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (_, text) => notices.Add(text);
        world.SwitchScene("management:forest");
        Advance(tree, InteractionRules.DaySeconds);
        Assert.That(Current(tree).Data, Is.Not.EqualTo(tree.Data));
        await SimulationWorld.Instance.AdvanceWorkAsync(Environment.TickCount64 + 180000);
        Assert.That(Current(tree).Name, Is.EqualTo("树桩"));
        Assert.That(notices.Single(), Does.Contain("梨树已倒").And.Not.Contain("中断"));
    }

    [TestCase("灶台", "鸡蛋", "Cook", "CollectProduct", 300, "灶台")]
    [TestCase("鱼塘", "渔网", "StartFishing", "CollectFish", 3600, "渔网")]
    [TestCase("水井", "水桶", "Craft", "CollectProduct", 120, "水桶")]
    public async Task OnlyTheCurrentPetJobCanBeHelped(string station, string item, string start, string collect, int seconds, string tool)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        world.Produce(first.Name, "stock", [], [new(item, 3)]);
        WorldDrop device = world.Spawn("desktop", new(station, 1), .5, .5);
        XmlHandlerTable table = await ActionTable();
        await InvokeAction(table, start, device, item);
        string ticket = Progress(device)!.Ticket;
        Assert.That(Progress(device)!.Total, Is.EqualTo(seconds));
        Assert.That(Progress(device)!.Icon, Is.EqualTo(simulation.RenderIcon(device with { Name = tool, Data = "" })));
        await simulation.AssistAsync(Current(device), ticket);
        Assert.That(Progress(device)!.Remaining, Is.EqualTo(seconds * 4 / 5));
        for (int i = 0; i < 5; i++) await simulation.AssistAsync(Current(device), ticket);
        Assert.That(SimulationWorld.IsReady(Current(device)), Is.True);
        Assert.That(Progress(device), Is.Null);
        await InvokeAction(table, collect, device);
        Assert.CatchAsync(() => InvokeAction(table, collect, device));
        await InvokeAction(table, start, device, item);
        WorldDrop next = Current(device);
        await simulation.AssistAsync(next, ticket);
        Assert.That(Current(device), Is.EqualTo(next));
        Advance(next, seconds);
        await InvokeAction(table, collect, device);
        await world.InteractAsync(first.Name, device.Id, item);
        Assert.That(Progress(device), Is.Null);
        WorldDrop manual = Current(device);
        await simulation.AssistAsync(manual, ticket);
        Assert.That(Current(device), Is.EqualTo(manual));
    }

    [Test]
    public async Task ReloadShowsOnlyPetJobsAndPreservesOldProduction()
    {
        WorldDrop manual = world.Spawn("desktop", new("水井", 1), .3, .5);
        WorldDrop legacy = world.Spawn("desktop", new("水井", 1), .2, .5,
            """{"Item":"饮用水","RemainingSeconds":60,"Actor":"橙"}""");
        WorldDrop automatic = world.Spawn("desktop", new("水井", 1), .6, .5);
        world.Produce(first.Name, "stock", [], [new("水桶", 1)]);
        await world.InteractAsync(first.Name, manual.Id, "水桶");
        await InvokeAction(await ActionTable(), "Craft", automatic, "水桶");
        string ticket = Progress(automatic)!.Ticket;
        await SimulationWorld.Uninitialize();
        await SimulationWorld.Initialize(plugins, characters, app, Microsoft.Extensions.Logging.Abstractions.NullLogger<LifeSimulationWindow>.Instance,
            storage, new(storage));
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        await WaitFor(() => window.Messages.Any(message => message.Contains(ticket)));
        string state = window.Messages.Last(message => message.Contains(ticket));
        Assert.That(state.Split("\"ticket\""), Has.Length.EqualTo(2));
        Assert.That(Progress(legacy), Is.Null);
        Assert.That(Progress(manual), Is.Null);
        await SimulationWorld.Instance.AssistAsync(Current(automatic), ticket);
        Assert.That(Progress(automatic)!.Remaining, Is.EqualTo(96));
        Advance(legacy, 60);
        Assert.That(SimulationWorld.IsReady(Current(legacy)), Is.True);
    }

    [Test]
    public async Task HelpingBathLeavesGrowthFeedingAndOtherClocksAlone()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop bath = world.Spawn("desktop", new("浴缸", 1), .5, .5);
        WorldDrop pig = world.Spawn("desktop", new("猪", 1), .7, .5);
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .6, .5);
        WorldDrop fruit = world.Spawn("desktop", new("苹果树", 1), .2, .4);
        world.Produce(first.Name, "kit", [], [new("小麦种子", 1), new("采集篮", 1)]);
        await world.InteractAsync(first.Name, pot.Id, "小麦种子");
        await world.InteractAsync(first.Name, fruit.Id, "采集篮");
        await InvokeAction(await ActionTable(), "Bathe", bath);
        string ticket = Progress(bath)!.Ticket;
        Assert.That(Progress(bath)!.Icon, Is.EqualTo(simulation.RenderIcon(bath)));
        WorldDrop[] natural = [Current(pot), Current(pig), Current(fruit)];
        foreach (WorldDrop target in natural)
        {
            Assert.That(Progress(target), Is.Null);
            await simulation.AssistAsync(target, ticket);
        }
        for (int i = 0; i < 5; i++) await simulation.AssistAsync(bath, ticket);
        Assert.That(simulation.RestAt(bath)!.Actor, Is.Null);
        foreach (WorldDrop target in natural) Assert.That(Current(target), Is.EqualTo(target));
        await world.InteractAsync(first.Name, bath.Id);
        Assert.That(Progress(bath), Is.Null);
        await simulation.AssistAsync(bath, ticket);
        await simulation.AdvanceRestAsync(899);
        Assert.That(simulation.RestAt(bath)!.Actor, Is.EqualTo(first.Name));
    }
}
