using System.Text.Json;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task EntityMenuOpensWithoutSelectingAnyoneOrMovingThePet()
    {
        (_, PosePet pet) = await PetActions();
        TestApplication host = (TestApplication)(object)app;
        WorldDrop chair = world.Spawn("desktop", new("椅子", 1), .2, .2);
        host.Hud.Send(new { type = "expand", open = true });
        JsonElement initial = (await ReadSceneMessage("desktop")).GetProperty("drops")[0];
        Assert.That(initial.GetProperty("menu").GetBoolean(), Is.False);
        Assert.That(initial.GetProperty("title").GetString(), Is.EqualTo(world.Describe(chair)));

        host.Window.Send(new { type = "ready" });
        JsonElement state = await ReadSceneMessage("desktop");
        Assert.That(state.GetProperty("actor").ValueKind, Is.EqualTo(JsonValueKind.Null));
        JsonElement visible = state.GetProperty("drops")[0];
        Assert.That(visible.GetProperty("menu").GetBoolean(), Is.True);
        Assert.That(visible.GetProperty("title").ValueKind, Is.EqualTo(JsonValueKind.Null));
        await ReadProfile(host.Window, null);

        host.Hud.Send(new { type = "entityMenu", scene = "desktop", id = chair.Id });
        await WaitFor(() => host.Window.Messages.Any(m => m.Contains("\"entityMenu\"") && m.Contains(chair.Id)));
        host.Window.Send(new { type = "inspect", scene = "desktop", id = chair.Id });
        JsonElement profile = await ReadProfile(host.Window, chair.Id);
        Assert.That(profile.GetProperty("playerActions").GetArrayLength(), Is.Zero);
        foreach (string command in new[] { "approach", "interact", "take", "consume" })
            host.Window.Send(new { type = command, actor = first.Name, scene = "desktop", id = chair.Id });
        await WaitFor(() => host.Window.Messages.Count(m => m.Contains("\"notice\"")) == 4);
        Assert.That(pet.Calls, Is.Empty);
        Assert.That(SimulationWorld.Instance.RestAt(Current(chair))!.Actor, Is.Null);
    }

    [Test]
    public async Task EntityMenuRejectsCoveredForeignRemovedAndStaleTargets()
    {
        TestApplication host = (TestApplication)(object)app;
        string scene = "home:" + first.Name;
        world.SwitchScene(scene);
        WorldDrop trap = world.Spawn(scene, new("陷阱", 1), .3, .4);
        WorldDrop rabbit = world.Spawn(scene, new("兔子", 1), trap.X, trap.Y, trap.Id);
        WorldDrop other = world.Spawn(scene, new("外部插件物品", 1), .8, .5);
        using IDisposable registered = world.RegisterObject(scene, new("entry", "入口", "", .4, .5, _ => Task.FromResult("")));
        ExpandWithEntities();
        JsonElement state = await ReadSceneMessage(scene);
        Assert.That(state.GetProperty("people").GetArrayLength(), Is.Zero);
        Assert.That(state.GetProperty("objects")[0].TryGetProperty("menu", out _), Is.False);
        Assert.That(state.GetProperty("drops").EnumerateArray().Where(d => d.GetProperty("menu").GetBoolean())
            .Select(d => d.GetProperty("id").GetString()), Is.EqualTo(new[] { rabbit.Id }));

        host.Hud.Send(new { type = "entityMenu", scene, id = trap.Id });
        host.Hud.Send(new { type = "entityMenu", scene, id = other.Id });
        host.Hud.Send(new { type = "entityMenu", scene = "desktop", id = rabbit.Id });
        host.Hud.Send(new { type = "entityMenu", scene, id = rabbit.Id });
        await WaitFor(() => host.Window.Messages.Any(m => m.Contains("\"entityMenu\"") && m.Contains(rabbit.Id)));
        Assert.That(world.TryEditWorld([new(rabbit, QuantityDelta: -1)]), Is.True);
        host.Hud.Send(new { type = "entityMenu", scene, id = rabbit.Id });
        await WaitFor(() => host.Hud.Messages.Count(m => m.Contains("\"notice\"")) == 4);
        Assert.That(host.Window.Messages.Count(m => m.Contains("\"entityMenu\"")), Is.EqualTo(1));
    }

    [Test]
    public async Task PlayerCanStillWaterFromTheEntityMenuAfterAllCharactersDisableSimulation()
    {
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .4, .4);
        TestWindow hud = ExpandWithEntities();
        Assert.That((await ReadSceneMessage("desktop")).GetProperty("drops")[0].GetProperty("menu").GetBoolean(), Is.True);
        first.Modules.Remove(ModuleSystem.GetModuleId(typeof(LifeSimulationService)));
        await characters.SaveCharacter(first);
        Assert.That((await ReadSceneMessage("desktop")).GetProperty("drops")[0].GetProperty("menu").GetBoolean(), Is.True);
        TestWindow window = ((TestApplication)(object)app).Window;
        hud.Send(new { type = "entityMenu", scene = "desktop", id = pot.Id });
        await WaitFor(() => window.Messages.Any(m => m.Contains("\"entityMenu\"") && m.Contains(pot.Id)));
        window.Send(new { type = "inspect", scene = "desktop", id = pot.Id });
        await ReadProfile(window, pot.Id);
        window.Send(new { type = "player", scene = "desktop", id = pot.Id, action = "water", revision = pot.Revision });
        await ReadProfile(window, pot.Id, revision: pot.Revision + 1);
        Assert.That(JsonSerializer.Deserialize<PotState>(Current(pot).Data)!.Water, Is.EqualTo(70));
    }
}
