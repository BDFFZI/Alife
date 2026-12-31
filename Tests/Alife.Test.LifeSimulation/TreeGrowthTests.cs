using System.Text.Json;
using Alife.Function.FunctionCaller;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task TendingASaplingReportsItsNaturalGrowthWithoutChangingIt()
    {
        XmlHandlerTable table = await ActionTable();
        world.Grant(first.Name, new("桃树苗", 1));
        WorldDrop tree = world.Place(first.Name, new("桃树苗", 1), .5, .5);
        Advance(tree, Day * 3 / 4);
        WorldDrop before = Current(tree);
        string status = world.Describe(before);
        Assert.That(status, Does.Contain("自然生长").And.Contain("无需照料").And.Contain("75%").And.Contain("还需6小时"));
        Assert.That(world.CanInteract(before), Is.False);
        Exception error = Assert.CatchAsync(() => InvokeAction(table, "TendPlant",
            before with { Id = WorldPlatform.ShortId(before.Id) }))!;
        Assert.That(error.GetBaseException().Message, Does.Contain(status));
        Assert.That(Current(tree), Is.EqualTo(before));
    }

    [Test]
    public async Task TreeProfilesFollowGrowthAcrossScenesAndOffline()
    {
        WorldDrop oak = world.Drops.Single(drop => drop.Name == "橡树苗");
        world.Produce(first.Name, "trees", [], InteractionRules.Trees.Select(tree => new WorldItem(tree.Seed, 1)).ToArray());
        Dictionary<TreeSpecies, WorldDrop> planted = InteractionRules.Trees.ToDictionary(tree => tree,
            tree => world.Place(first.Name, new(tree.Seed, 1), .5, .5));
        world.SwitchScene("management:mine");
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        SimulationWorld.Instance.AdvanceTo(start + Day / 2);
        CheckStage(oak, "树苗 → 橡树");
        foreach ((TreeSpecies tree, WorldDrop drop) in planted) CheckStage(drop, $"种子 → {tree.Sapling}");
        SimulationWorld.Instance.AdvanceTo(start + Day + Day / 2);
        Assert.That(Current(oak).Name, Is.EqualTo("橡树"));
        foreach ((TreeSpecies tree, WorldDrop drop) in planted) CheckStage(drop, $"树苗 → {tree.Name}");

        storage.SetObject("LifeSimulation/LastGrowth", start - Day / 2);
        await RestartFromLiveSnapshot();
        foreach ((TreeSpecies tree, WorldDrop drop) in planted) Assert.That(Current(drop).Name, Is.EqualTo(tree.Name));

        void CheckStage(WorldDrop original, string stage)
        {
            SimulationWorld simulation = SimulationWorld.Instance;
            WorldDrop drop = Current(original);
            EntityProfile profile = simulation.CreateProfile(drop);
            Assert.That(simulation.Status(drop, world.Drops, profile).Progress, Is.Null);
            Assert.That(profile.Details, Does.Contain(new EntityProfile.Detail("阶段", stage))
                .And.Contain(new EntityProfile.Detail("进度", "50% · 还需12小时")));
        }
    }

    [Test]
    public async Task TreeMenuDistinguishesUnplantedSeedsAndGrowthPausedInTheDark()
    {
        const string scene = "management:mine";
        world.SwitchScene(scene);
        await world.NavigateAsync(first.Name, scene, .9, .9);
        WorldDrop seed = world.Spawn(scene, new("梨种子", 1), .9, .9);
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        window.Send(new { type = "inspect", scene, id = seed.Id });
        JsonElement loose = await ReadProfile(window, seed.Id, scene);
        Assert.That(loose.GetProperty("details")[0].GetProperty("value").GetString(), Is.EqualTo("未播种"));

        world.PickUp(first.Name, seed.Id);
        WorldDrop planted = world.Place(first.Name, new(seed.Name, 1), .9, .9);
        Advance(planted, Day);
        Assert.That(Current(planted), Is.EqualTo(planted));
        Assert.That(world.Describe(planted), Does.Contain("光照不足").And.Contain("生长暂停"));
        window.Send(new { type = "inspect", scene, id = planted.Id });
        JsonElement dark = await ReadProfile(window, planted.Id, scene);
        Assert.That(dark.GetProperty("stats")[0].GetProperty("value").GetInt32(), Is.Zero);
        Assert.That(dark.GetProperty("details").EnumerateArray().Select(row => row.GetProperty("value").GetString()),
            Has.Some.Contains("生长暂停"));
        world.Spawn(scene, new("矿灯", 1), .85, .9);
        Advance(planted, Day / 4);
        JsonElement lit = await ReadProfile(window, planted.Id, scene, planted.Revision + 1);
        Assert.That(lit.GetProperty("stats")[0].GetProperty("value").GetInt32(), Is.EqualTo(60));
        Assert.That(lit.GetProperty("details").EnumerateArray().Select(row => row.GetProperty("value").GetString()),
            Does.Contain("25% · 还需18小时").And.Contain("光照 ≥ 15"));
        Assert.That(lit.GetProperty("playerActions").GetArrayLength(), Is.Zero);
    }
}
