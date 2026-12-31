using System.Text.Json;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.VirtualWorld;

public partial class WorldTests
{
    [Test]
    public async Task AbandonedHomeRemainsUsableUntilItsOwnerReturns()
    {
        string home = "home:" + first.Name;
        WorldDrop pot = world.Spawn(home, new("花盆", 1), .4, .5, "幼苗");
        world.SwitchScene(home);
        characters.DeleteCharacter(first);
        Assert.That(world.Scene, Is.EqualTo(home));
        Assert.That(world.Worlds[home], Does.Contain("已遗弃"));

        await ReloadWorldAsync();
        world.SwitchScene(home);
        using IDisposable pickup = world.RegisterPickup(pot.Name, drop => drop.Data);
        using IDisposable placement = world.RegisterPlacement(pot.Name, (_, item) => item!.Data);
        await world.NavigateAsync(second.Name, home, .4, .5);
        Assert.Throws<InvalidOperationException>(() => world.DeleteAbandonedWorld(home));
        world.PickUp(second.Name, pot.Id);
        await world.NavigateAsync(second.Name, WorldPlatform.Desktop, .5, .5);
        Assert.That(world.Worlds[home], Does.Contain("已遗弃"));
        await world.NavigateAsync(second.Name, home, .6, .5);
        WorldDrop placed = world.Place(second.Name, new(pot.Name, 1), .6, .5, pot.Id);
        Assert.That((placed.WorldId, placed.Data), Is.EqualTo((home, pot.Data)));
        await world.NavigateAsync(second.Name, WorldPlatform.Desktop, .5, .5);

        await characters.SaveCharacter(characters.CreateCharacter(first.Name));
        Assert.That(world.Worlds[home], Is.EqualTo(first.Name + "的家"));
        Assert.Throws<InvalidOperationException>(() => world.DeleteAbandonedWorld(home));
        Assert.That(world.Drops.Single(), Is.EqualTo(placed));
    }

    [Test]
    public async Task DesktopPermanentlyDeletesOnlyTheAbandonedHomeAndItsContents()
    {
        string home = "home:" + first.Name;
        await world.NavigateAsync(first.Name, home, .5, .5);
        world.Grant(first.Name, new("木材", 3));
        WorldDrop kept = world.Spawn(WorldPlatform.Desktop, new("床", 1), .5, .5);
        WorldDrop pot = world.Spawn(home, new("花盆", 1), .5, .5);
        world.Spawn(home, new("地板", 2), .3, .3);
        characters.DeleteCharacter(first);

        DesktopWindow window = await LoadDesktopAsync();
        window.Expand();
        using JsonDocument frame = JsonDocument.Parse(await window.Frames.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)));
        JsonElement state = frame.RootElement;
        Assert.That(state.GetProperty("abandoned").EnumerateArray().Single().GetString(), Is.EqualTo(home));
        Assert.That(state.GetProperty("worlds").GetProperty(home).GetString(), Is.EqualTo(first.Name + "的家"));
        window.Send(new { type = "view", id = home });
        Assert.That(world.Scene, Is.EqualTo(home));
        window.Send(new { type = "deleteWorld", scene = home, id = home });
        Assert.That(world.Scene, Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(world.Worlds.ContainsKey(home), Is.False);
        Assert.That(world.TryEditWorld([new(pot, "生长")]), Is.False);

        await ReloadWorldAsync();
        Assert.Throws<InvalidOperationException>(() => world.SwitchScene(home));
        await characters.SaveCharacter(characters.CreateCharacter(first.Name));
        Assert.That(world.GetCharacter(first.Name).WorldId, Is.EqualTo(WorldPlatform.Desktop));
        Assert.That(world.GetCharacter(first.Name).StackCount("木材"), Is.EqualTo(3));
        Assert.That(world.Drops.Single(), Is.EqualTo(kept));
    }

    [Test]
    public async Task LegacyHomeSurvivesRemovingItsLastItemAndReloading()
    {
        const string home = "home:旧邻居";
        WorldDrop chair = new(Guid.NewGuid().ToString("N"), home, "椅子", 1, .4, .5);
        await WorldPlatform.Uninitialize();
        await File.WriteAllTextAsync(storage.GetObjectAbsolutePath("VirtualWorld/World"),
            JsonSerializer.Serialize(new { Drops = new Dictionary<string, WorldDrop> { [chair.Id] = chair } }));
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
        Assert.That(world.Worlds[home], Does.Contain("已遗弃"));
        world.SwitchScene(home);
        using IDisposable pickup = world.RegisterPickup(chair.Name, _ => "");
        world.PickUp(first.Name, chair.Id, chair.Revision);

        await ReloadWorldAsync();
        Assert.That(world.Worlds[home], Does.Contain("已遗弃"));
        world.DeleteAbandonedWorld(home);
        Assert.That(world.Worlds.ContainsKey(home), Is.False);
        Assert.That(world.GetCharacter(first.Name).StackCount(chair.Name), Is.EqualTo(1));
    }

    [Test]
    public void OnlyAbandonedHomesCanBeDeletedEvenWhenEmpty()
    {
        string home = "home:" + first.Name;
        using IDisposable forest = world.RegisterWorld("forest", "森林");
        foreach (string id in new[] { WorldPlatform.Desktop, "forest", home, "home:不存在" })
            Assert.Throws<InvalidOperationException>(() => world.DeleteAbandonedWorld(id));
        characters.DeleteCharacter(first);
        Assert.That(world.Worlds[home], Does.Contain("已遗弃"));
        world.DeleteAbandonedWorld(home);
        Assert.That(world.Worlds.ContainsKey(home), Is.False);
    }

    async Task ReloadWorldAsync()
    {
        await WorldPlatform.Uninitialize();
        await WorldPlatform.Initialize(storage, characters, activities, app);
        world = WorldPlatform.Current;
    }
}
