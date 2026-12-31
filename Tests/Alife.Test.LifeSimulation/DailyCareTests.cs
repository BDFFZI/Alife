using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    const int Day = 24 * 3600;

    [TestCase("小麦", 24)]
    [TestCase("黄瓜", 12)]
    [TestCase("草莓", 12)]
    public async Task CareRoundsIncludeWaterAndFertilizerAndDoNotStack(string crop, int hours)
    {
        string actor = first.Name;
        world.Produce(actor, "garden", [], [new("水壶", 1), new("堆肥", 1)]);
        WorldDrop pot = world.Spawn(WorldPlatform.Desktop, new($"种有{crop}的花盆", 1), .5, .5);
        await world.InteractAsync(actor, pot.Id, "水壶");
        Assert.That(world.Describe(Current(pot)), Does.Contain("本轮已照料"));
        WorldDrop watered = Current(pot);
        await world.InteractAsync(actor, pot.Id);
        Assert.That(Current(pot), Is.EqualTo(watered));
        Advance(watered, hours * 3600 - 30);
        Assert.That(world.Describe(Current(pot)), Does.Contain("本轮已照料"));
        Advance(Current(pot), 30);
        Assert.That(world.Describe(Current(pot)), Does.Contain("本轮待照料"));
        await world.InteractAsync(actor, pot.Id, "堆肥");
        PotState next = JsonSerializer.Deserialize<PotState>(Current(pot).Data)!;
        Assert.That(next.Tended, Is.True);
        Assert.That(next.Checks, Is.EqualTo(1));
        Assert.That(world.GetCharacter(actor).StackCount("堆肥"), Is.Zero);
    }

    [Test]
    public async Task OfflineDaysEatOncePerDayAndDoNotRepeatOnReload()
    {
        string actor = first.Name;
        world.Produce(actor, "farm", [], [new("鸭", 1), new("玉米", 2), new("小麦种子", 1), new("花盆", 1)]);
        WorldDrop duck = world.Place(actor, new("鸭", 1), .4, .5);
        WorldDrop corn = world.Spawn(duck.WorldId, new("玉米", 3), .5, .5);
        WorldDrop pot = world.Place(actor, new("花盆", 1), .6, .5);
        await world.InteractAsync(actor, pot.Id, "小麦种子");
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        SimulationWorld.Instance.AdvanceTo(start + Day - 30);
        Assert.That(Current(corn), Is.EqualTo(corn));
        SimulationWorld.Instance.AdvanceTo(start + Day);
        Assert.That(Current(corn).Quantity, Is.EqualTo(2));
        Assert.That(JsonSerializer.Deserialize<AnimalState>(Current(duck).Data)!.Fullness, Is.EqualTo(67));
        SimulationWorld.Instance.AdvanceTo(start + Day);
        Assert.That(Current(corn).Quantity, Is.EqualTo(2));
        SimulationWorld.Instance.AdvanceTo(start + 3 * Day);
        Assert.That(world.Drops.Any(item => item.Id == corn.Id), Is.False);
        Assert.That(world.GetCharacter(actor).StackCount("玉米"), Is.EqualTo(2));
        Assert.That(world.Describe(Current(pot)), Does.Contain("成熟"));
        WorldDrop grown = Current(duck);
        AnimalState animal = JsonSerializer.Deserialize<AnimalState>(grown.Data)!;
        Assert.That(animal.Fullness, Is.EqualTo(71));
        Assert.That(animal.Age, Is.EqualTo(2));
        Assert.That(world.Drops.Count(item => item.Name.EndsWith("鸭蛋")), Is.EqualTo(1));
        await SimulationWorld.Uninitialize();
        await SimulationWorld.Initialize(plugins, characters, app, NullLogger<LifeSimulationWindow>.Instance, storage, new(storage));
        Assert.That(Current(duck), Is.EqualTo(grown));
    }

    [Test]
    public async Task DucksApproachGroundFoodAndShareTheLastPortionWithoutEatingBagOrOtherWorld()
    {
        string actor = first.Name;
        world.Produce(actor, "farm", [], [new("玉米", 2)]);
        WorldDrop corn = world.Place(actor, new("玉米", 1), .7, .6);
        WorldDrop far = world.Spawn("home:" + actor, new("玉米", 1), .2, .2);
        WorldDrop seed = world.Spawn(corn.WorldId, new("玉米种子", 1), .2, .2);
        WorldDrop duck = world.Spawn(corn.WorldId, new("鸭", 1), .2, .2);
        WorldDrop secondDuck = world.Spawn(corn.WorldId, new("鸭", 1), .3, .2);
        long start = storage.GetObject<long>("LifeSimulation/LastGrowth");
        SimulationWorld.Instance.AdvanceTo(start + Day - 600);
        SimulationWorld.Instance.Wander(world.Drops, true);
        Assert.That(Current(duck).X, Is.GreaterThan(duck.X));
        Assert.That(Current(duck).Y, Is.GreaterThan(duck.Y));
        SimulationWorld.Instance.AdvanceTo(start + Day);
        Assert.That(new[] { duck, secondDuck }.Select(d => JsonSerializer.Deserialize<AnimalState>(Current(d).Data)!.Fullness),
            Is.EquivalentTo(new[] { 67, 37 }));
        Assert.That(world.Drops.Any(d => d.Id == corn.Id), Is.False);
        Assert.That(Current(far), Is.EqualTo(far));
        Assert.That(Current(seed), Is.EqualTo(seed));
        Assert.That(world.GetCharacter(actor).StackCount("玉米"), Is.EqualTo(1));
        await world.InteractAsync(actor, duck.Id, "玉米");
        Assert.That(world.Describe(Current(duck)), Does.Contain("今日已照料"));
        bool full = JsonSerializer.Deserialize<AnimalState>(Current(duck).Data)!.Fullness >= 80;
        WorldDrop extra = world.Spawn(corn.WorldId, new("玉米", 1), .3, .4);
        await world.InteractAsync(actor, secondDuck.Id);
        Assert.That(world.Describe(Current(secondDuck)), Does.Contain("今日已照料"));
        Advance(Current(duck), Day);
        Assert.That(world.Describe(Current(duck)), Does.Contain("今日待照料"));
        Assert.That(world.Drops.Any(d => d.Id == extra.Id), Is.EqualTo(full));
    }

    [Test]
    public void MixedCrowdsReduceQualityAndMoodOnlyInTheSameWorld()
    {
        WorldDrop pot = world.Spawn(WorldPlatform.Desktop, new("种有小麦的花盆", 1), .2, .2);
        WorldDrop duck = world.Spawn(WorldPlatform.Desktop, new("鸭", 1), .8, .8);
        world.Spawn(duck.WorldId, new("鸡舍", 1), .1, .5);
        world.Spawn(duck.WorldId, new("鱼塘", 1), .3, .5);
        world.Spawn("home:" + first.Name, new("鸡", 1), .8, .8);
        world.Spawn(duck.WorldId, new("鸡", 1), .84, .8);
        world.Spawn(pot.WorldId, new("种有草莓的花盆", 1), .24, .2);
        Assert.That(world.Describe(duck), Does.Contain("周围1只，舒适"));
        Assert.That(world.Describe(pot), Does.Contain("周围1株，舒适"));
        foreach (double offset in new[] { -.05, .1 })
        {
            world.Spawn(duck.WorldId, new("牛", 1), .8, .8 + offset);
            world.Spawn(pot.WorldId, new("种有番茄的花盆", 1), .2, .2 + offset);
        }
        Assert.That(world.Describe(duck), Does.Contain("周围3只，拥挤"));
        Assert.That(world.Describe(pot), Does.Contain("周围3株，拥挤"));
        Advance(duck, Day);
        Advance(pot, Day);
        Assert.That(JsonSerializer.Deserialize<AnimalState>(Current(duck).Data)!.Mood, Is.EqualTo(50));
        Assert.That(JsonSerializer.Deserialize<PotState>(Current(pot).Data)!.Quality, Is.EqualTo(3));
    }
}
