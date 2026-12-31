using System.Text.Json;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task HudSelectedRoleReceivesTargetsAndUsesItsOwnSupplies()
    {
        await PetActions();
        TestApplication host = (TestApplication)app;
        TestWindow hud = host.Hud;
        host.Window.Send(new { type = "ready" });
        WorldDrop kiln = world.Spawn("desktop", new("窑炉", 1), .5, .5);
        world.ChangeNeeds(first.Name, new(-50, 0, 0, 0));
        world.Produce(first.Name, "supplies", [], [new("胡萝卜", 1), new("木材", 12)]);
        hud.Send(new { type = "expand", open = true });
        Assert.That((await ReadSceneMessage("desktop")).GetProperty("roleActions").ValueKind, Is.EqualTo(JsonValueKind.Null));
        hud.Send(new { type = "actor", name = first.Name });
        await WaitFor(() => hud.Messages.Any(m => m.Contains("\"roleActions\":{")));
        using JsonDocument state = JsonDocument.Parse(hud.Messages.Last(m => m.Contains("\"roleActions\":{")));
        JsonElement actions = state.RootElement.GetProperty("roleActions");
        Assert.That(actions.GetProperty("stock").GetProperty("木材").GetInt32(), Is.EqualTo(12));
        Assert.That(actions.GetProperty("supplies").Deserialize<string[]>(), Does.Contain("胡萝卜"));
        JsonElement target = actions.GetProperty("targets").EnumerateArray().Single(t => t.GetProperty("id").GetString() == kiln.Id);
        Assert.That(target.GetProperty("revision").GetInt64(), Is.EqualTo(kiln.Revision));
        Assert.That(target.GetProperty("recipes").EnumerateArray().Any(r => r.GetProperty("quantity").GetInt32() == 12), Is.True);

        int before = world.GetCharacter(first.Name).Needs.Satiety;
        hud.Send(new { type = "roleAction", scene = "desktop", actor = first.Name, id = (string?)null, revision = 0, item = "胡萝卜" });
        await WaitFor(() => hud.Messages.Any(m => m.Contains("\"roleActionDone\"")));
        Assert.That(world.GetCharacter(first.Name).Needs.Satiety, Is.EqualTo(before + 12));
        Assert.That(world.GetCharacter(first.Name).StackCount("胡萝卜"), Is.Zero);
        Assert.That(hud.Messages.Any(m => m.Contains("\"notice\"")), Is.True);
    }

    [Test]
    public async Task HudRejectsStaleAndDirectSimulationActionsButKeepsRegisteredWorldObjects()
    {
        await PetActions();
        TestApplication host = (TestApplication)app;
        host.Window.Send(new { type = "ready" });
        TestWindow hud = host.Hud;
        WorldDrop well = world.Spawn("desktop", new("水井", 1), .5, .5);
        world.Produce(first.Name, "tool", [], [new("水桶", 1)]);
        string? visitor = null;
        using IDisposable registration = world.RegisterObject("desktop", new("entry", "入口", "📦", .5, .5,
            actor => Task.FromResult(visitor = actor)));
        hud.Send(new { type = "expand", open = true });
        hud.Send(new { type = "actor", name = first.Name });
        await WaitFor(() => hud.Messages.Any(m => m.Contains("\"roleActions\":{")));
        hud.Send(new { type = "interact", scene = "desktop", actor = first.Name, id = well.Id });
        hud.Send(new { type = "roleAction", scene = "desktop", actor = first.Name, id = well.Id, revision = well.Revision + 1, item = "水桶" });
        await WaitFor(() => hud.Messages.Count(m => m.Contains("\"notice\"")) == 2);
        Assert.That(hud.Messages.Any(m => m.Contains("\"roleActionDone\"")), Is.True);
        Assert.That(Current(well), Is.EqualTo(well));
        hud.Send(new { type = "interact", scene = "desktop", actor = first.Name, id = "entry" });
        await WaitFor(() => visitor == first.Name);
        hud.Send(new { type = "roleAction", scene = "desktop", actor = first.Name, id = well.Id, revision = well.Revision, item = "水桶" });
        await WaitFor(() => hud.Messages.Count(m => m.Contains("\"roleActionDone\"")) == 2);
        Assert.That(Current(well).Revision, Is.GreaterThan(well.Revision));
    }
}
