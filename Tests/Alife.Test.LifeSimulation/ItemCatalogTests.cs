using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public void CatalogCoversSourcesAndGrowthStages()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        string[] names = world.ItemNames.Where(simulation.Owns).ToArray();
        TestContext.Out.WriteLine($"生活模拟物品 {names.Length}，家具 {world.FindItems("家具").Count()}，可消耗 {names.Count(simulation.CanConsume)}");
        foreach (string name in names)
        {
            Assert.That(world.GetIcon(name), Does.StartWith("data:image/png;base64,"), name);
            Assert.That(world.GetItemInfo(name).Tags, Is.Not.Empty, name);
        }
        foreach (NaturalScene scene in new NaturalScene[] { new Forest(), new Mine(), new Coast() })
            Assert.That(scene.Resources, Is.SubsetOf(names));
        Assert.That(InteractionRules.Veins.Values.SelectMany(node => node.Products).Distinct(), Is.SubsetOf(names));
        Assert.That(world.FindItems("水果"), Does.Contain("苹果").And.Contain("梨").And.Contain("香蕉"));
        foreach (Crop crop in InteractionRules.Crops.Values)
        {
            Assert.That(world.FindItems("种子"), Does.Contain(crop.Seed));
            Assert.That(world.FindItems("农产品"), Does.Contain(crop.Product));
            for (int stage = 1; stage <= 3; stage++)
                Assert.That(simulation.GetIcon(crop.Asset + "-stage" + stage), Does.StartWith("data:image/png;base64,"));
        }
        foreach (AnimalSpecies animal in InteractionRules.Livestock.Values)
        {
            Assert.That(names, Does.Contain(animal.FavoriteFood).And.Contain(animal.Product).And.Contain(animal.FineProduct));
            Assert.That(simulation.GetIcon(animal.Asset + "-young"), Does.StartWith("data:image/png;base64,"));
        }
    }

    [Test]
    public async Task CollectAndEatFallenAppleThenPickAnotherFromTree()
    {
        string actor = first.Name;
        WorldDrop apple = world.Drops.Single(d => d.Name == "苹果");
        await world.NavigateAsync(actor, apple.WorldId, apple.X, apple.Y);
        world.ChangeNeeds(actor, new(-40, -40, 0, 0));
        Assert.That(SimulationWorld.Instance.IsCollectible("苹果"), Is.True);
        world.PickUp(actor, apple.Id);
        SimulationWorld.Instance.Consume(actor, "苹果");
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(new WorldNeeds(72, 68, 100, 100)));
        Assert.That(world.GetCharacter(actor).StackCount("苹果"), Is.Zero);

        WorldDrop tree = world.Drops.Single(d => d.Name == "苹果树");
        await world.NavigateAsync(actor, tree.WorldId, tree.X, tree.Y);
        world.Produce(actor, "basket", [], [new("采集篮", 1)]);
        await world.InteractAsync(actor, tree.Id, "采集篮");
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, tree.Id, "采集篮"));
        Assert.That(world.Drops.Single(d => d.Name == "苹果").Quantity, Is.EqualTo(1));
    }

    [Test]
    public async Task HarvestCornAndFeedDuckUntilItLaysEggs()
    {
        string actor = first.Name;
        world.Produce(actor, "garden", [], [new("水培花瓶", 1), new("玉米种子", 1), new("采集篮", 1), new("鸭", 1)]);
        WorldDrop pot = world.Place(actor, new("水培花瓶", 1), .45, .4);
        await world.InteractAsync(actor, pot.Id, "玉米种子");
        for (int stage = 1; stage <= 3; stage++)
        {
            Assert.That(SimulationWorld.Instance.RenderIcon(Current(pot)), Is.EqualTo($"../Icons/corn-stage{stage}.png"));
            await world.InteractAsync(actor, pot.Id);
            Advance(Current(pot), InteractionRules.Crops["玉米种子"].StageSeconds);
        }
        await world.InteractAsync(actor, pot.Id, "采集篮");
        world.PickUp(actor, world.Drops.Single(d => d.Name == "玉米").Id);
        int corn = world.GetCharacter(actor).StackCount("玉米");
        WorldDrop duck = world.Place(actor, new("鸭", 1), .7, .65);
        world.Spawn(duck.WorldId, new("鸡舍", 1), .1, .5);
        world.Spawn(duck.WorldId, new("鱼塘", 1), .3, .5);
        Assert.That(SimulationWorld.Instance.RenderIcon(duck), Is.EqualTo("../Icons/duck-young.png"));
        for (int age = 0; age < 3; age++)
        {
            await world.InteractAsync(actor, duck.Id, "玉米");
            Advance(Current(duck), InteractionRules.DaySeconds);
            WorldDrop manure = world.Drops.Single(d => d.Name == "粪便" && d.WorldId == duck.WorldId);
            world.PickUp(actor, manure.Id);
        }
        Assert.That(SimulationWorld.Instance.RenderIcon(Current(duck)), Is.EqualTo("../Icons/duck-adult.png"));
        Assert.That(world.GetCharacter(actor).StackCount("玉米"), Is.EqualTo(corn - 3));
        Assert.That(world.Drops.Single(d => d.Name == "优质鸭蛋").Quantity, Is.EqualTo(1));
    }

    [TestCase("鱼塘", "鱼饵", "淡水鱼")]
    [TestCase("海钓浮漂", "蚯蚓", "海鱼")]
    public async Task FishingNeedsRodAndBaitButNetCanBeUsedAlone(string spot, string bait, string tag)
    {
        string actor = first.Name;
        WorldDrop target = world.Drops.Single(d => d.Name == spot);
        await world.NavigateAsync(actor, target.WorldId, target.X, target.Y);
        world.Produce(actor, "bait", [], [new(bait, 1)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, target.Id, "鱼竿"));
        Assert.That(world.GetCharacter(actor).StackCount(bait), Is.EqualTo(1));
        world.Produce(actor, "gear", [], [new("鱼竿", 1), new("渔网", 1)]);
        await world.InteractAsync(actor, target.Id, "鱼竿");
        WorldCharacter person = world.GetCharacter(actor);
        Assert.That(person.StackCount(bait), Is.Zero);
        Assert.That(person.StackCount("鱼竿"), Is.EqualTo(1));
        Assert.That(world.FindItems(tag).Sum(person.StackCount), Is.Zero);
        Advance(Current(target), 86400);
        Assert.That(SimulationWorld.IsReady(Current(target)), Is.False);
        await SimulationWorld.Instance.AdvanceRestAsync(30 * 60 - 30);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, target.Id, "渔网"));
        Assert.That(world.GetCharacter(actor).Inventory.Values.Sum(), Is.EqualTo(2));
        await SimulationWorld.Instance.AdvanceRestAsync(30);
        await world.InteractAsync(actor, target.Id);
        Assert.That(world.FindItems(tag).Sum(world.GetCharacter(actor).StackCount), Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, target.Id, "鱼竿"));
        await world.InteractAsync(actor, target.Id, "渔网");
        Advance(Current(target), 3600);
        await world.InteractAsync(actor, target.Id);
        Assert.That(world.GetCharacter(actor).Inventory.Values.Sum(), Is.EqualTo(4));
        Assert.That(Current(target).Data, Is.Empty);
    }
}
