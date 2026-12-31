using System.Text.Json;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("椅子", 1)]
    [TestCase("沙发", 1)]
    [TestCase("扶手椅", 1)]
    [TestCase("床", 4)]
    [TestCase("吊床", 4)]
    [TestCase("长椅", 1)]
    public async Task RestUsesRealEnergyAndStopsWhenStanding(string name, int amount)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        string actor = first.Name;
        WorldDrop seat = world.Spawn("desktop", new(name, 1), .5, .5);
        world.ChangeNeeds(actor, new(0, 0, 0, -50));
        await world.InteractAsync(actor, seat.Id);
        Assert.That(simulation.RestAt(seat)!.Actor, Is.EqualTo(actor));
        Assert.That(simulation.RestAt(seat)!.ShowSprite, Is.True);
        await simulation.AdvanceRestAsync(15 * 60 - 5);
        Assert.That(world.GetCharacter(actor).Needs.Energy, Is.EqualTo(50));
        await simulation.AdvanceRestAsync(5);
        Assert.That(world.GetCharacter(actor).Needs.Energy, Is.EqualTo(50 + amount));
        await world.InteractAsync(actor, seat.Id);
        Assert.That(simulation.RestAt(seat)!.Actor, Is.Null);
        await simulation.AdvanceRestAsync(3600);
        Assert.That(world.GetCharacter(actor).Needs.Energy, Is.EqualTo(50 + amount));
    }

    [TestCase("浴缸", 900, 45, 2)]
    [TestCase("洗手池", 120, 8, 0)]
    public async Task WashingEndsOnceAndRequiresTheWholeSession(string name, int seconds, int cleanliness, int energy)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        string actor = first.Name;
        WorldDrop fixture = world.Spawn("desktop", new(name, 1), .5, .5);
        WorldNeeds start = world.ChangeNeeds(actor, new(0, 0, -60, -50));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (recipient, message) => notices.Add(recipient + message);
        await world.InteractAsync(actor, fixture.Id);
        await simulation.AdvanceRestAsync(seconds - 1);
        await world.InteractAsync(actor, fixture.Id);
        await simulation.AdvanceRestAsync(5);
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(start));
        Assert.That(notices, Is.Empty);
        await world.InteractAsync(actor, fixture.Id);
        await simulation.AdvanceRestAsync(seconds - 1);
        world.MoveDrop(fixture, .4, .5);
        await simulation.AdvanceRestAsync(10);
        Assert.That(simulation.RestAt(Current(fixture))!.Actor, Is.Null);
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(start));
        await world.InteractAsync(actor, fixture.Id);
        await simulation.AdvanceRestAsync(seconds * 3);
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(new WorldNeeds(100, 100, 40 + cleanliness, 50 + energy)));
        Assert.That(simulation.RestAt(Current(fixture))!.Actor, Is.Null);
        Assert.That(notices.Single(), Does.StartWith(actor).And.Contain("清洁"));
    }

    [TestCase("床", 11, 11, 11, 4)]
    [TestCase("床", 10, 11, 11, 2)]
    [TestCase("床", 11, 10, 11, 2)]
    [TestCase("吊床", 10, 10, 11, 2)]
    [TestCase("床", 11, 11, 10, 3)]
    [TestCase("床", 10, 10, 10, 1)]
    [TestCase("沙发", 0, 0, 0, 1)]
    public async Task LowNeedsReduceSleepRecoveryPerRound(string name, int satiety, int hydration, int cleanliness, int gain)
    {
        WorldDrop furniture = world.Spawn("desktop", new(name, 1), .5, .5);
        world.ChangeNeeds(first.Name, new(satiety - 100, hydration - 100, cleanliness - 100, -100));
        await world.InteractAsync(first.Name, furniture.Id);
        await SimulationWorld.Instance.AdvanceRestAsync(1800);
        Assert.That(world.GetCharacter(first.Name).Needs.Energy, Is.EqualTo(2 * gain));
    }

    [Test]
    public async Task OccupancyFollowsTravelMovingPickingUpAndDisabling()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        string actor = first.Name;
        second.Modules.Add(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(second);
        WorldDrop sofa = world.Spawn("desktop", new("沙发", 1), .3, .4);
        WorldDrop bed = world.Spawn("desktop", new("床", 1), .6, .4);
        await world.InteractAsync(actor, sofa.Id);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(second.Name, sofa.Id));
        await world.InteractAsync(actor, bed.Id);
        Assert.That(simulation.RestAt(sofa)!.Actor, Is.Null);
        await world.InteractAsync(second.Name, sofa.Id);
        world.MoveDrop(sofa, .4, .5);
        Assert.That(simulation.RestAt(sofa)!.Actor, Is.Null);
        world.SwitchScene("management:mine");
        Assert.That(simulation.RestAt(bed)!.Actor, Is.EqualTo(actor));
        await world.NavigateAsync(actor, "management:mine", .4, .5);
        Assert.That(simulation.RestAt(bed)!.Actor, Is.Null);
        await world.NavigateAsync(actor, "desktop", .4, .5);
        await world.InteractAsync(actor, bed.Id);
        world.PickUp(actor, bed.Id);
        Assert.That(simulation.RestAt(bed)!.Actor, Is.Null);
        Assert.That(world.GetCharacter(actor).StackCount("床"), Is.EqualTo(1));
        WorldDrop placed = world.Place(actor, new("床", 1), .3, .6);
        await world.InteractAsync(actor, placed.Id);
        first.Modules.Remove(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(first);
        Assert.That(simulation.RestAt(placed)!.Actor, Is.Null);
    }

    [TestCase("落地灯")]
    [TestCase("壁炉")]
    [TestCase("壁灯")]
    [TestCase("吊灯")]
    [TestCase("纸灯笼")]
    [TestCase("床头灯")]
    [TestCase("庭院灯")]
    public void MovingLightChangesPlantConditions(string name)
    {
        Assert.That(world.GetItemInfo(name).Tags, Does.Contain("家具").And.Contain("照明"));
        WorldDrop pot = world.Spawn("management:mine", new("种有小麦的花盆", 1), .1, .1);
        WorldDrop light = world.Spawn(pot.WorldId, new(name, 1), .2, .1);
        Assert.That(world.Describe(pot), Does.Contain("光照 60"));
        world.MoveDrop(light, .9, .9);
        Assert.That(world.Describe(pot), Does.Contain("光照 0"));
    }

    [Test]
    public async Task FurnitureAndFarmingTagsReachTheDesktopAndOnlyTheHudUsesAvatars()
    {
        TestApplication host = (TestApplication)(object)app;
        Assert.That(world.FindItems("种植"), Does.Contain("花盆").And.Contain("水培花瓶").And.Contain("小麦种子"));
        Assert.That(world.FindItems("养殖"), Does.Contain("牛").And.Contain("羊").And.Contain("鸡").And.Contain("牛奶"));
        Assert.That(world.FindItems("座椅"), Does.Contain("椅子").And.Contain("沙发").And.Contain("扶手椅").And.Contain("长椅"));
        Assert.That(world.FindItems("家具").Count(), Is.GreaterThanOrEqualTo(100));
        foreach (string name in world.FindItems("家具"))
        {
            Assert.That(world.GetIcon(name), Does.StartWith("data:image/png;"));
            Assert.That(SimulationWorld.Instance.Owns(name), Is.True);
        }
        world.Produce(first.Name, "furniture", [], [new("沙发", 1), new("花盆", 1)]);
        host.Hud.Send(new { type = "expand", open = true });
        host.Hud.Send(new { type = "actor", name = first.Name });
        await WaitFor(() => host.Hud.Messages.Any(m => m.Contains("\"items\":[")));
        using JsonDocument message = JsonDocument.Parse(host.Hud.Messages.Last(m => m.Contains("\"items\":[")));
        JsonElement person = message.RootElement.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("name").GetString() == first.Name);
        Assert.That(person.TryGetProperty("avatar", out _), Is.True);
        JsonElement sofa = message.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "沙发");
        Assert.That(sofa.GetProperty("tags").EnumerateArray().Select(t => t.GetString()), Does.Contain("家具").And.Contain("座椅"));
        host.Hud.Send(new { type = "place", actor = first.Name, scene = "desktop", item = "沙发", id = (string?)null, x = .35, y = .4 });
        await WaitFor(() => world.Drops.Any(d => d.Name == "沙发"));
        WorldDrop drop = world.Drops.Single(d => d.Name == "沙发");
        await WaitFor(() => host.Hud.Messages.LastOrDefault(m => m.Contains("\"drops\":["))?
            .Contains(JsonSerializer.Serialize(world.Describe(drop))) == true);
        host.Window.Send(new { type = "ready" });
        await world.InteractAsync(first.Name, drop.Id);
        await WaitFor(() => host.Window.Messages.Any(m => m.Contains(drop.Id) && m.Contains("\"rest\":{") && m.Contains("\"actor\":null") == false));
        using JsonDocument state = JsonDocument.Parse(host.Window.Messages.Last(m => m.Contains("\"objects\":[")));
        JsonElement entity = state.RootElement.GetProperty("objects").EnumerateArray().Single(item => item.GetProperty("id").GetString() == drop.Id);
        Assert.That(entity.TryGetProperty("avatar", out _), Is.False);
        Assert.That(entity.GetProperty("rest").GetProperty("showSprite").GetBoolean(), Is.True);
        host.Window.Send(new { type = "inspect", scene = "desktop", id = drop.Id });
        JsonElement details = (await ReadProfile(host.Window, drop.Id)).GetProperty("details");
        Assert.That(details.EnumerateArray().Select(row => row.GetProperty("value").GetString()), Does.Contain(first.Name + "正在坐下"));
        string html = await File.ReadAllTextAsync(Path.Combine(plugins.PluginContext.GetPluginDirectoryPath(SimulationWorld.PluginId),
            "Resources", "Desktop", "index.html"));
        Assert.That(html, Does.Not.Contain("occupant").And.Not.Contain("obj.avatar").And.Contain("rest-sit.png"));
        await world.InteractAsync(first.Name, drop.Id);
        await WaitFor(EntityShowsDescription);

        bool EntityShowsDescription() => host.Window.Messages.LastOrDefault(m => m.Contains("\"objects\":["))?
            .Contains(JsonSerializer.Serialize(SimulationWorld.Instance.Status(drop, world.Drops).Hint)) == true;
    }
}
