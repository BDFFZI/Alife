using System.Text.Json;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task HudTasksSortProductionAndNetsByTheActualGrowthClock()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        XmlHandlerTable table = await ActionTable();
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        world.Produce(first.Name, "supplies", [], [new("面粉", 1), new("饮用水", 1), new("渔网", 1), new("水桶", 1)]);
        WorldDrop oven = world.Spawn("desktop", new("烤箱", 1), .2, .4);
        WorldDrop pond = world.Spawn("desktop", new("鱼塘", 1), .5, .4);
        WorldDrop well = world.Spawn("desktop", new("水井", 1), .8, .4);
        await InvokeAction(table, "Cook", oven, "面粉");
        await InvokeAction(table, "StartFishing", pond, "渔网");
        await InvokeAction(table, "Craft", well, "水桶");
        simulation.AdvanceTo(start + 47);
        TestWindow hud = ExpandWithEntities();
        WorldTask[] expected = [
            new(well.Id, "制作饮用水", start + 120),
            new(pond.Id, "鱼塘收网", start + 3600),
            new(oven.Id, "面包出炉", start + 9600)
        ];
        Assert.That(await ReadTasks(), Is.EqualTo(expected));
        string home = "home:" + first.Name;
        hud.Send(new { type = "view", id = home });
        Assert.That(await ReadTasks(home), Is.Empty);
        hud.Send(new { type = "view", id = "desktop" });
        Assert.That(await ReadTasks(), Is.EqualTo(expected));

        await simulation.AssistAsync(Current(well), Progress(well)!.Ticket);
        Assert.That((await ReadTasks())[0].At, Is.EqualTo(start + 96));
        simulation.AdvanceTo(start + 120);
        Assert.That(await ReadTasks(), Is.EqualTo(expected[1..]));
        simulation.AdvanceTo(start + 9600);
        Assert.That(await ReadTasks(), Is.Empty);
    }

    [Test]
    public async Task HudTasksExcludeManualActionsAndNaturalGrowth()
    {
        world.Produce(first.Name, "inventory", [],
            [new("鱼竿", 1), new("鱼饵", 1), new("渔网", 1), new("水桶", 1), new("小麦种子", 1)]);
        WorldDrop well = world.Spawn("desktop", new("水井", 1), .2, .4);
        WorldDrop net = world.Spawn("desktop", new("鱼塘", 1), .5, .4);
        WorldDrop rod = world.Spawn("desktop", new("鱼塘", 1), .8, .4);
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .2, .7);
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .5, .7);
        await world.InteractAsync(first.Name, well.Id, "水桶");
        await world.InteractAsync(first.Name, net.Id, "渔网");
        await world.InteractAsync(first.Name, pot.Id, "小麦种子");
        await world.InteractAsync(first.Name, bed.Id);
        ExpandWithEntities();
        Assert.That(await ReadTasks(), Is.Empty);
        await world.InteractAsync(first.Name, rod.Id, "鱼竿");
        Assert.That(SimulationWorld.Instance.RestAt(Current(rod))!.Actor, Is.EqualTo(first.Name));
        Assert.That(await ReadTasks(), Is.Empty);
    }

    [TestCase("橡树", "ChopTree", "斧头", "砍伐橡树", 300)]
    [TestCase("铁矿脉", "MineOre", "矿镐", "开采铁矿脉", 180)]
    public async Task HudTasksFollowActiveWorkAndAssistance(string name, string action, string tool, string label, int seconds)
    {
        world.Produce(first.Name, "tool", [], [new(tool, 1)]);
        WorldDrop target = world.Spawn("desktop", new(name, 1), .4, .4);
        XmlHandlerTable table = await ActionTable();
        long start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await InvokeAction(table, action, target);
        ExpandWithEntities();
        WorldTask task = (await ReadTasks()).Single();
        Assert.That((task.Id, task.Label), Is.EqualTo((target.Id, label)));
        Assert.That(task.At, Is.InRange(start + seconds, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds));
        SimulationWorld simulation = SimulationWorld.Instance;
        await simulation.AssistAsync(Current(target), Progress(target)!.Ticket);
        Assert.That((await ReadTasks()).Single().At, Is.EqualTo(task.At - seconds / 5).Within(1));
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "inspect", scene = "desktop", id = target.Id });
        JsonElement details = (await ReadProfile(window, target.Id)).GetProperty("details");
        string? percent = details.EnumerateArray().Single(row => row.GetProperty("label").GetString() == "进度")
            .GetProperty("value").GetString();
        Assert.That(percent, Does.StartWith("20%"));
        simulation.StopWork(first.Name);
        Assert.That(await ReadTasks(), Is.Empty);
        window.Send(new { type = "inspect", scene = "desktop", id = target.Id });
        JsonElement paused = (await ReadProfile(window, target.Id)).GetProperty("details");
        Assert.That(paused.EnumerateArray().Select(row => row.GetProperty("value").GetString()),
            Does.Contain($"{first.Name} · 20%"));
    }

    [TestCase("椅子", "SitDown", 1)]
    [TestCase("床", "Sleep", 4)]
    public async Task OngoingRestHasAnEffectButNoTimerOrAssistance(string name, string method, int amount)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        XmlHandlerTable table = await ActionTable();
        WorldDrop bath = world.Spawn("desktop", new("浴缸", 1), .7, .4);
        WorldDrop furniture = world.Spawn("desktop", new(name, 1), .4, .4);
        world.ChangeNeeds(first.Name, new(0, 0, 0, -amount));
        await InvokeAction(table, "Bathe", bath);
        string ticket = Progress(bath)!.Ticket;
        await InvokeAction(table, method, furniture);
        ExpandWithEntities();
        Assert.That(await ReadTasks(), Is.Empty);
        Assert.That(Progress(furniture), Is.Null);
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "inspect", scene = "desktop", id = furniture.Id });
        JsonElement details = (await ReadProfile(window, furniture.Id)).GetProperty("details");
        Assert.That(details.EnumerateArray().Select(row => row.GetProperty("label").GetString()), Does.Not.Contain("时长"));
        JsonElement effect = details.EnumerateArray().Single(row => row.GetProperty("label").GetString() == "每15分钟");
        Assert.That(effect.GetProperty("value").GetString(), Is.EqualTo($"精力 +{amount}"));

        for (int i = 0; i < 5; i++) await simulation.AssistAsync(furniture, ticket);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100 - amount));
        await simulation.AdvanceRestAsync(900);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(100));
        await simulation.AdvanceRestAsync(900);
        Assert.That(simulation.RestAt(furniture)!.Actor, Is.EqualTo(first.Name));
        Assert.That(Progress(furniture), Is.Null);
    }

    [TestCase("浴缸", "Bathe", "泡澡", 900)]
    [TestCase("洗手池", "Wash", "洗漱", 120)]
    public async Task HudTasksFollowTimedFurnitureUse(string name, string method, string action, int seconds)
    {
        WorldDrop furniture = world.Spawn("desktop", new(name, 1), .4, .4);
        await InvokeAction(await ActionTable(), method, furniture);
        ExpandWithEntities();
        WorldTask task = (await ReadTasks()).Single();
        Assert.That(task.Id, Is.EqualTo(furniture.Id));
        Assert.That(task.Label, Does.Contain(action));
        await SimulationWorld.Instance.AdvanceRestAsync(seconds);
        Assert.That(await ReadTasks(), Is.Empty);
    }

    [Test]
    public async Task HudTasksHidePausedAndFinishedRodFishing()
    {
        XmlHandlerTable table = await ActionTable();
        world.Produce(first.Name, "bait", [], [new("鱼竿", 1), new("鱼饵", 1)]);
        WorldDrop pond = world.Spawn("desktop", new("鱼塘", 1), .5, .4);
        await InvokeAction(table, "StartFishing", pond);
        ExpandWithEntities();
        WorldTask task = (await ReadTasks()).Single();
        Assert.That(task.Label, Is.EqualTo("鱼塘垂钓"));
        SimulationWorld simulation = SimulationWorld.Instance;
        await simulation.AssistAsync(Current(pond), Progress(pond)!.Ticket);
        Assert.That((await ReadTasks()).Single().At, Is.EqualTo(task.At - 360));
        await InvokeAction(table, "GetUp");
        Assert.That(await ReadTasks(), Is.Empty);
        await InvokeAction(table, "StartFishing", pond);
        Assert.That((await ReadTasks()).Single().At, Is.EqualTo(task.At - 360));
        await simulation.AdvanceRestAsync(1440);
        Assert.That(await ReadTasks(), Is.Empty);
        Assert.That(SimulationWorld.IsReady(Current(pond)), Is.True);
    }

    TestWindow ExpandWithEntities()
    {
        TestApplication host = (TestApplication)(object)app;
        host.Window.Send(new { type = "ready" });
        host.Hud.Send(new { type = "expand", open = true });
        return host.Hud;
    }

    async Task<WorldTask[]> ReadTasks(string scene = "desktop")
    {
        JsonElement tasks = (await ReadSceneMessage(scene)).GetProperty("tasks");
        foreach (JsonElement entry in tasks.EnumerateArray())
            Assert.That(entry.EnumerateObject().Select(field => field.Name), Is.EquivalentTo(new[] { "id", "label", "at" }));
        return tasks.Deserialize<WorldTask[]>(JsonSerializerOptions.Web)!;
    }
}
