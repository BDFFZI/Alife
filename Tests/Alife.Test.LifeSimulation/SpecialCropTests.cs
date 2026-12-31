using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [TestCase("荷花种子", "水培花瓶", "management:beach")]
    [TestCase("睡莲种子", "水培花瓶", "management:beach")]
    [TestCase("蘑菇菌种", "花盆", "management:mine")]
    [TestCase("木耳菌种", "花盆", "management:mine")]
    [TestCase("牛肝菌菌种", "花盆", "management:mine")]
    [TestCase("鸡油菌菌种", "花盆", "management:mine")]
    public async Task SpecialCropsOnlyUseCompatibleVesselsAndReturnRealProducts(string seed, string vessel, string scene)
    {
        string actor = first.Name;
        Crop crop = InteractionRules.Crops[seed];
        string wrong = vessel == "花盆" ? "水培花瓶" : "花盆";
        Assert.That(world.ItemNames, Does.Not.Contain($"种有{crop.Product}的{wrong}"));
        world.Produce(actor, "gardening", [], [new(seed, 1), new(wrong, 1), new(vessel, 1), new("采集篮", 1), new("水壶", 1)]);
        await world.NavigateAsync(actor, scene, .5, .6);
        WorldDrop other = world.Place(actor, new(wrong, 1), .5, .6);
        InvalidOperationException? error = Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, other.Id, seed));
        Assert.That(error!.Message, Does.Contain(vessel));
        Assert.That(Current(other), Is.EqualTo(other));
        Assert.That(world.GetCharacter(actor).StackCount(seed), Is.EqualTo(1));

        WorldDrop pot = world.Place(actor, new(vessel, 1), .4, .6);
        await world.InteractAsync(actor, pot.Id, seed);
        Assert.That(world.GetCharacter(actor).StackCount(seed), Is.Zero);
        Assert.That(Current(pot).Name, Is.EqualTo($"种有{crop.Product}的{vessel}"));
        for (int round = 0; round < crop.Days * crop.CarePerDay; round++)
        {
            int stage = 1 + round * crop.CareSeconds / crop.StageSeconds;
            Assert.That(SimulationWorld.Instance.RenderIcon(Current(pot)), Is.EqualTo($"../Icons/{crop.Asset}-stage{stage}.png"));
            PotState state = JsonSerializer.Deserialize<PotState>(Current(pot).Data)!;
            await world.InteractAsync(actor, pot.Id, state.Water < 45 ? "水壶" : null);
            Advance(Current(pot), crop.CareSeconds);
        }
        Assert.That(world.Describe(Current(pot)), Does.Contain("成熟"));
        await world.InteractAsync(actor, pot.Id, "采集篮");
        Assert.That(Current(pot).Name, Is.EqualTo(vessel));
        WorldDrop product = world.Drops.Single(d => d.WorldId == scene && d.Name == crop.Product);
        world.PickUp(actor, product.Id);
        Assert.That(world.GetCharacter(actor).StackCount(crop.Product), Is.EqualTo(product.Quantity));
    }

    [Test]
    public async Task MushroomRespondsToLightAndHumidityAfterMoving()
    {
        string actor = first.Name;
        string mine = "management:mine";
        await world.NavigateAsync(actor, mine, .2, .36);
        WorldDrop pot = world.Spawn(mine, new("种有蘑菇的花盆", 1), .2, .36);
        Assert.That(world.Describe(pot), Does.Contain("距成熟约2天").And.Contain("喜阴湿"));
        Advance(pot, 6 * 3600);
        WorldDrop lantern = world.Spawn(mine, new("矿灯", 1), .23, .36);
        Assert.That(world.Describe(Current(pot)), Does.Contain("距成熟约3天12小时"));
        Advance(Current(pot), 12 * 3600);
        world.PickUp(actor, lantern.Id);
        Assert.That(world.Describe(Current(pot)), Does.Contain("距成熟约1天12小时"));
        world.PickUp(actor, pot.Id);
        await world.NavigateAsync(actor, WorldPlatform.Desktop, .5, .5);
        WorldDrop moved = world.Place(actor, new(pot.Name, 1), .5, .5, pot.Id);
        Assert.That(world.Describe(moved), Does.Contain("距成熟约4天12小时"));
        Advance(moved, 12 * 3600);
        Assert.That(world.Describe(Current(moved)), Does.Contain("第2阶段"));
    }

    [Test]
    public async Task FreshGrassIsFeedAndPastureIsTerrain()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        Assert.That(simulation.GetItem("青草").Kind, Is.EqualTo("item"));
        Assert.That(simulation.GetItem("草地").Kind, Is.EqualTo("ground"));
        Assert.That(world.GetIcon("青草"), Is.Not.EqualTo(world.GetIcon("草地")));
        Assert.That(world.FindItems("地块"), Does.Contain("草地").And.Not.Contain("青草"));
        Assert.That(world.FindItems("地形"), Is.EquivalentTo(new[] { "草地", "沙地", "石板路", "木地板", "花砖地板", "拼接地毯" }));
        Assert.That(world.FindItems("地毯"), Is.EquivalentTo(new[] { "地毯", "拼接地毯" }));
        foreach (string terrain in world.FindItems("地形"))
        {
            SimulationItem item = simulation.GetItem(terrain);
            Assert.That((item.Kind, item.Width, item.Height), Is.EqualTo(("ground", 48, 48)));
        }
        string actor = first.Name;
        world.Produce(actor, "feed", [], [new("草地", 1), new("青草", 1)]);
        WorldDrop sheep = world.Spawn(WorldPlatform.Desktop, new("羊", 1), .5, .5);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, sheep.Id, "草地"));
        await world.InteractAsync(actor, sheep.Id, "青草");
        Assert.That(world.GetCharacter(actor).StackCount("青草"), Is.Zero);
        Assert.That(world.GetCharacter(actor).StackCount("草地"), Is.EqualTo(1));
    }
}
