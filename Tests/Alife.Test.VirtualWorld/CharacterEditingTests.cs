using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

public partial class WorldTests
{
    [Test]
    public async Task EditorPreservesUnchangedLiveNeedsAndSavesThroughTheDesktop()
    {
        DesktopWindow window = await LoadDesktopAsync();
        string actor = first.Name;
        window.Expand();
        window.Send(new { type = "actor", name = actor });
        WorldNeeds original = world.GetCharacter(actor).Needs;
        WorldNeeds live = world.ChangeNeeds(actor, new(0, -7, 0, -10));
        WorldNeeds? notified = null;
        world.NeedsChanged += (_, _, changed) => notified = changed;
        window.Send(new {
            type = "editNeeds", actor, scene = "desktop", original,
            needs = new { satiety = 0, hydration = 100, cleanliness = 67, energy = 81 }
        });
        WorldNeeds expected = new(0, live.Hydration, 67, 81);
        Assert.That(notified, Is.EqualTo(expected));
        Assert.Throws<InvalidOperationException>(() => world.EditNeeds(actor, expected, expected with { Energy = 101 }));
        Assert.Throws<InvalidOperationException>(() => world.EditNeeds(actor, expected, expected with { Satiety = -1 }));
        window.Send(new { type = "grant", actor, scene = "desktop", item = "金币", quantity = 3 });
        window.Send(new { type = "quantity", actor, scene = "desktop", item = "金币", expected = 3, quantity = 18, id = (string?)null });
        window.Send(new { type = "actor", name = second.Name });
        window.Send(new { type = "quantity", actor, scene = "desktop", item = "金币", expected = 18, quantity = 0, id = (string?)null });
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(expected));
        Assert.That(world.GetCharacter(actor).Inventory["金币"], Is.EqualTo(18));
        Assert.That(world.GetCharacter(second.Name).Inventory, Is.Empty);
    }

    [Test]
    public void StackEditsNeverDropIndependentItemsOrOverwriteConcurrentChanges()
    {
        string actor = first.Name;
        using IDisposable pickup = world.RegisterPickup("花盆", drop => drop.Data);
        WorldDrop pot = world.Spawn("desktop", new("花盆", 1), .5, .5, "已发芽");
        world.PickUp(actor, pot.Id);
        world.Grant(actor, new("花盆", 4));
        Assert.Throws<InvalidOperationException>(() => world.SetItemQuantity(actor, "花盆", 3, 0, null));
        Assert.Throws<InvalidOperationException>(() => world.SetItemQuantity(actor, "花盆", 4, -1, null));
        Assert.Throws<InvalidOperationException>(() => world.SetItemQuantity(actor, "花盆", 4, int.MaxValue, null));
        Assert.That(world.GetCharacter(actor).Inventory["花盆"], Is.EqualTo(5));
        Assert.That(world.GetCharacter(actor).GetSlots(), Is.EquivalentTo(new[] {
            new InventorySlot("花盆", 4, null), new InventorySlot("花盆", 1, pot.Id)
        }));
        world.SetItemQuantity(actor, "花盆", 4, 0, null);
        Assert.That(world.GetCharacter(actor).Inventory["花盆"], Is.EqualTo(1));
        Assert.That(world.GetCharacter(actor).Instances[pot.Id].Data, Is.EqualTo("已发芽"));
        Assert.That(world.GetCharacter(actor).GetSlots().Single().Id, Is.EqualTo(pot.Id));
        Assert.Throws<InvalidOperationException>(() => world.SetItemQuantity(actor, "其他物品", 1, 0, pot.Id));
        world.SetItemQuantity(actor, "花盆", 1, 0, pot.Id);
        Assert.That(world.GetCharacter(actor).Inventory, Is.Empty);
        Assert.That(world.GetCharacter(actor).Instances, Is.Empty);
    }
}
