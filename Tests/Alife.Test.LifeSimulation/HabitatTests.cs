using System.Text.Json;
using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public void AbandonedHomeKeepsGrowingUntilDeletedAndRejectsLateUpdates()
    {
        string home = "home:" + second.Name;
        WorldDrop hen = world.Spawn(home, new("鸡", 1), .5, .5);
        PotState plant = PlantGrowth.Sow(new(), "小麦种子");
        WorldDrop pot = world.Spawn(home, new("种有小麦的花盆", 1), .3, .4, JsonSerializer.Serialize(plant));
        characters.DeleteCharacter(second);
        Advance(pot, 30);
        pot = Current(pot);
        Assert.That(JsonSerializer.Deserialize<PotState>(pot.Data)!.RemainingSeconds, Is.EqualTo(plant.RemainingSeconds - 30));

        world.DeleteAbandonedWorld(home);
        Advance(pot, 30);
        Advance(hen, Day);
        Assert.That(world.Drops.Any(drop => drop.WorldId == home), Is.False);
    }

    [TestCase("鸭", "鱼塘", "鸡舍", "狐狸")]
    [TestCase("羊", "草地", "谷仓", "狼")]
    public void OnlyNearbyLoosePredatorsAndAccumulatedManureAffectMood(string species, string habitat, string shelter, string predator)
    {
        string scene = WorldPlatform.Desktop;
        WorldDrop animal = world.Spawn(scene, new(species, 1), .5, .5);
        Assert.That(world.Describe(animal), Does.Contain("每日心情 −5"));
        world.Spawn(scene, new(habitat, 1), .8, .1);
        world.Spawn(scene, new(shelter, 1), .2, .8);
        world.Spawn("home:" + first.Name, new(predator, 1), .5, .5);
        world.Spawn(scene, new("粪便", 3), .9, .9);
        WorldDrop waste = world.Spawn(scene, new("粪便", 1), .53, .52);
        Assert.That(world.Describe(animal), Does.Contain("环境适宜"));
        WorldDrop secondWaste = world.Spawn(scene, new("粪便", 1), .45, .52);
        Assert.That(Bubble(animal), Does.EndWith("/manure.png"));
        WorldDrop hunter = world.Spawn(scene, new(predator, 1), .6, .5);
        Assert.That(Bubble(animal), Is.EqualTo(SimulationWorld.Instance.RenderIcon(hunter)));
        Assert.That(world.Describe(animal), Does.Contain("每日心情 −20"));
        Advance(animal, Day);
        Assert.That(JsonSerializer.Deserialize<AnimalState>(Current(animal).Data)!.Mood, Is.EqualTo(32));
        world.PickUp(first.Name, waste.Id);
        world.PickUp(first.Name, secondWaste.Id);
        Assert.That(world.Describe(Current(animal)), Does.Contain("每日心情 −12"));
        WorldDrop trap = world.Spawn(scene, new("陷阱", 1), hunter.X, hunter.Y);
        SimulationWorld.Instance.Wander([hunter, trap], true);
        Assert.That(Current(hunter).Data, Is.EqualTo(trap.Id));
        Assert.That(SimulationWorld.Instance.RenderIcon(Current(hunter)), Does.EndWith("-caught.png"));
        Assert.That(world.Describe(Current(animal)), Does.Contain("环境适宜"));
    }

    [Test]
    public void ShelterAndLampsRelieveDifferentProblemsAndWaterfowlTolerateHumidity()
    {
        const string scene = "management:mine";
        WorldDrop sheep = world.Spawn(scene, new("羊", 1), .15, .2);
        WorldDrop duck = world.Spawn(scene, new("鸭", 1), .7, .7);
        Assert.That(Bubble(sheep), Does.EndWith("/lantern.png"));
        Assert.That(world.Describe(sheep), Does.Contain("太潮了").And.Contain("每日心情 −13"));
        Assert.That(world.Describe(duck), Does.Not.Contain("太潮了"));
        world.Spawn(scene, new("矿灯", 1), .24, .2);
        Assert.That(Bubble(sheep), Does.EndWith("/barn.png"));
        world.Spawn(scene, new("谷仓", 1), .8, .3);
        world.Spawn(scene, new("草地", 1), .3, .8);
        Assert.That(Bubble(sheep), Is.Null);
        Assert.That(world.Describe(sheep), Does.Contain("环境适宜"));
        Assert.That(Bubble(duck), Does.EndWith("/lantern.png"));
    }

    [Test]
    public async Task GroundFoodAndAttentionClearSeparateWarnings()
    {
        string scene = WorldPlatform.Desktop;
        WorldDrop hen = world.Spawn(scene, new("鸡", 1), .5, .5, JsonSerializer.Serialize(new AnimalState(Day, Fullness: 30, Mood: 45)));
        world.Spawn("home:" + first.Name, new("小麦", 1), .4, .5);
        Assert.That(Bubble(hen), Does.EndWith("/wheat.png"));
        world.Spawn(scene, new("小麦", 1), .6, .5);
        Assert.That(Bubble(hen), Does.EndWith("/need-mood.png"));
        await world.InteractAsync(first.Name, hen.Id);
        Assert.That(Bubble(hen), Is.Null);
        Advance(Current(hen), Day - 7200);
        Assert.That(Bubble(hen), Does.EndWith("/grass.png"));
        world.Spawn(scene, new("草地", 1), .9, .7);
        world.Spawn(scene, new("鸡舍", 1), .2, .8);
        Assert.That(Bubble(hen), Is.Null);
    }

    [Test]
    public async Task PotBubbleUsesActualSoilAndUpdatesThroughDesktopBridge()
    {
        string actor = first.Name;
        world.Produce(actor, "gardener", [], [new("水壶", 1), new("草木灰", 1)]);
        PotState dry = PlantGrowth.Sow(new(Water: 10, Fertility: 15), "小麦种子");
        WorldDrop pot = world.Spawn(WorldPlatform.Desktop, new("种有小麦的花盆", 1), .5, .5, JsonSerializer.Serialize(dry));
        TestWindow window = ((TestApplication)(object)app).Window;
        window.Send(new { type = "ready" });
        await WaitFor(() => VisibleNeed("../Icons/need-water.png"));
        await world.InteractAsync(actor, pot.Id, "水壶");
        await WaitFor(() => VisibleNeed("../Icons/compost.png"));
        await world.InteractAsync(actor, pot.Id, "草木灰");
        await WaitFor(() => VisibleNeed(null));
        Assert.That(world.Describe(Current(pot)), Does.Contain("肥力 65").And.Contain("已照料"));
        Advance(Current(pot), Day);
        Assert.That(Bubble(pot), Does.EndWith("/need-water.png"));

        bool VisibleNeed(string? icon)
        {
            string? state = window.Messages.LastOrDefault(message => message.Contains(pot.Id) && message.Contains("\"objects\""));
            if (state == null) return false;
            using JsonDocument message = JsonDocument.Parse(state);
            JsonElement need = message.RootElement.GetProperty("objects").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == pot.Id).GetProperty("need");
            return icon == null ? need.ValueKind == JsonValueKind.Null : need.ValueKind == JsonValueKind.String && need.GetString() == icon;
        }
    }

    [Test]
    public async Task LegacyPotCombinesNutrientsAndWarnsOnlyNearDeadline()
    {
        WorldDrop pot = world.Spawn(WorldPlatform.Desktop, new("种有小麦的花盆", 1), .5, .5,
            """{"Seed":"小麦种子","Water":45,"RemainingSeconds":57600,"Nitrogen":60,"Phosphorus":30,"Potassium":45,"CareRemaining":7230}""");
        Assert.That(world.Describe(pot), Does.Contain("肥力 45"));
        Assert.That(Bubble(pot), Is.Null);
        Advance(pot, 30);
        Assert.That(Bubble(pot), Does.EndWith("/need-care.png"));
        await world.InteractAsync(first.Name, pot.Id);
        Assert.That(Bubble(pot), Is.Null);
        Assert.That(Current(pot).Data, Does.Not.Contain("Nitrogen"));
        Assert.That(JsonSerializer.Deserialize<PotState>(Current(pot).Data)!.Fertility, Is.EqualTo(45));
    }

    string? Bubble(WorldDrop drop) => SimulationWorld.Instance.Status(Current(drop), world.Drops).Need;
}
