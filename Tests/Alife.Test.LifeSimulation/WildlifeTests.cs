using System.Text.Json;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("兔子", "胡萝卜")]
    [TestCase("洞鼠", "蘑菇")]
    [TestCase("螃蟹", "海藻")]
    public async Task BaitDrawsOnlyLocalWildlifeAndCatchCanBeReleased(string name, string food)
    {
        string actor = first.Name;
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop animal = world.Drops.Single(d => d.Name == name);
        await world.NavigateAsync(actor, animal.WorldId, .5, .5);
        Assert.Throws<InvalidOperationException>(() => simulation.Take(actor, animal));
        Assert.ThrowsAsync<InvalidOperationException>(() => simulation.MoveAsync(actor, animal, .5, .5));
        world.Produce(actor, "bait", [], [new("陷阱", 1), new(food, 2), new("铲子", 1)]);
        WorldDrop trap = world.Place(actor, new("陷阱", 1), .5, animal.Y);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, trap.Id, "铲子"));
        await world.InteractAsync(actor, trap.Id, food);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, trap.Id, food));
        Assert.That(world.GetCharacter(actor).StackCount(food), Is.EqualTo(1));
        Assert.That(simulation.BaitIcon(Current(trap)), Does.StartWith("../Icons/"));
        WorldDrop other = world.Spawn("desktop", new(name, 1), trap.X, trap.Y);
        for (int i = 0; i < 6; i++) simulation.Wander(world.Drops, true);
        Assert.That(Current(other).Data, Is.Empty);
        Assert.That(Current(animal).Data, Is.EqualTo(trap.Id));
        Assert.That(Current(trap).Data, Is.Empty);
        Assert.That(simulation.RenderIcon(Current(animal)), Does.EndWith("-caught.png"));
        simulation.Take(actor, Current(animal));
        Assert.That(world.GetCharacter(actor).StackCount(name), Is.EqualTo(1));
        WorldDrop released = world.Place(actor, new(name, 1), .1, .1);
        Assert.That(released.Data, Is.Empty);
        Assert.Throws<InvalidOperationException>(() => simulation.Take(actor, released));
    }

    [Test]
    public async Task EmptyTrapCatchesOnContactAndHoldsOneAnimalUntilCollected()
    {
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldDrop trap = world.Spawn("desktop", new("陷阱", 1), .4, .5);
        WorldDrop rabbit = world.Spawn("desktop", new("兔子", 1), .41, .5);
        WorldDrop mouse = world.Spawn("desktop", new("洞鼠", 1), .4, .5);
        simulation.Wander([trap, rabbit, mouse], true);
        Assert.That(Current(rabbit).Data, Is.EqualTo(trap.Id));
        Assert.That(simulation.IsCoveredTrap(trap, world.Drops), Is.True);
        await WaitFor(() => window.Messages.Any(m => m.Contains("rabbit-caught.png") && m.Contains(trap.Id) == false));
        Assert.That(Current(mouse).Data, Is.Empty);
        simulation.Wander(world.Drops, true);
        Assert.That(Current(mouse).Data, Is.Empty);
        simulation.Take(first.Name, Current(rabbit));
        Assert.That(simulation.IsCoveredTrap(trap, world.Drops), Is.False);
        await WaitFor(() => window.Messages.Any(m => m.Contains(trap.Id) && m.Contains(rabbit.Id) == false && m.Contains("trap.png")));
        world.MoveDrop(Current(mouse), trap.X, trap.Y);
        simulation.Wander(world.Drops, true);
        Assert.That(Current(mouse).Data, Is.EqualTo(trap.Id));
    }

    [TestCase("蘑菇")]
    [TestCase("树枝")]
    [TestCase("海螺")]
    [TestCase("碎石")]
    public async Task PickUpLooseItemsWithEmptyHands(string name)
    {
        WorldDrop item = world.Drops.Single(drop => drop.Name == name);
        await world.NavigateAsync(first.Name, item.WorldId, item.X, item.Y);
        Assert.That(SimulationWorld.Instance.IsCollectible(name), Is.True);
        SimulationWorld.Instance.Take(first.Name, item);
        Assert.That(world.GetCharacter(first.Name).StackCount(name), Is.EqualTo(1));
    }

    [Test]
    public async Task UserCanDragTreeAndFreeRabbitIntoBagMoveToHomeAndTradeTree()
    {
        TestApplication host = ((TestApplication)(object)app);
        string actor = first.Name, scene = "management:forest";
        await world.NavigateAsync(actor, scene, .5, .5);
        world.SwitchScene(scene);
        host.Window.Send(new { type = "ready" });
        host.Hud.Send(new { type = "expand", open = true });
        host.Hud.Send(new { type = "actor", name = actor });
        await WaitFor(() => host.Hud.Messages.Any(m => m.Contains("management:forest")));
        host.Hud.Send(new { type = "regions", scene, rect = new[] { 420, 220, 140, 120 },
            targets = new[] { new { actor, left = .35, top = .28, right = .46, bottom = .42 } } });
        foreach (string item in new[] { "橡树", "兔子" })
        {
            WorldDrop drop = world.Drops.Single(d => d.Name == item);
            host.Window.Send(new { type = "move", scene, id = drop.Id, x = .6, y = .6, pointerX = .4, pointerY = .4 });
            await WaitFor(() => world.GetCharacter(actor).StackCount(item) == 1);
            Assert.That(world.Drops, Does.Not.Contain(drop));
        }
        scene = "home:" + actor;
        await world.NavigateAsync(actor, scene, .5, .5);
        world.SwitchScene(scene);
        host.Hud.Send(new { type = "actor", name = actor });
        host.Hud.Send(new { type = "place", actor, scene, item = "橡树", id = (string?)null, x = .4, y = .6 });
        await WaitFor(() => world.Drops.Any(d => d.WorldId == scene && d.Name == "橡树"));
        world.PickUp(actor, world.Drops.Single(d => d.Name == "橡树").Id);

        world.Shop.Modules = [ModuleSystem.GetModuleId(typeof(TestModel))];
        ChatActivity shop = (await activities.Activate(world.Shop))!;
        ((TestModel)shop.ChatBot.LanguageModel!).Reply =
            """{"Message":"可以加工","Costs":{"橡树":1},"Products":{"木材":3}}""";
        host.Hud.Send(new { type = "ask", actor, scene, request = "用橡树加工木材" });
        await WaitFor(() => host.Hud.Messages.Any(m => m.Contains("\"offer\":{")));
        using JsonDocument quote = JsonDocument.Parse(host.Hud.Messages.Last(m => m.Contains("\"offer\":{")));
        string id = quote.RootElement.GetProperty("offer").GetProperty("id").GetString()!;
        Assert.That(world.GetCharacter(actor).StackCount("橡树"), Is.EqualTo(1));
        host.Hud.Send(new { type = "confirm", actor, scene, id });
        await WaitFor(() => world.GetCharacter(actor).StackCount("木材") == 3);
        Assert.That(world.GetCharacter(actor).StackCount("橡树"), Is.Zero);
    }
}
