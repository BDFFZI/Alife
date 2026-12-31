using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public class SimulationTests
{
    static readonly AnimalSpecies Chicken = InteractionRules.Livestock["鸡"];

    [Test]
    public void PlantUsesRealEnvironmentalConditions()
    {
        PotState seedling = PlantGrowth.Sow(new(), "小麦种子");
        PotState dark = PlantGrowth.Advance(seedling, 5 * 3600, 0, 50, 0);
        Assert.That(dark.Stage, Is.Zero);
        PotState first = PlantGrowth.Advance(seedling with { Tended = true }, InteractionRules.DaySeconds, 90, 50, 1);
        Assert.Multiple(() => {
            Assert.That(first.Stage, Is.EqualTo(1));
            Assert.That(first.Fertility, Is.EqualTo(seedling.Fertility - 8));
            Assert.That(first.Score, Is.EqualTo(4));
            Assert.That(first.Tended, Is.False);
        });
    }

    [Test]
    public void OverwateringAndDroughtCanKillAPlant()
    {
        PotState soaked = PlantGrowth.Water(PlantGrowth.Sow(new(), "小麦种子"), 100);
        PotState drowned = PlantGrowth.Advance(soaked, 2 * InteractionRules.DaySeconds, 90, 100, 0);
        PotState dried = PlantGrowth.Advance(PlantGrowth.Sow(new(Water: 0), "小麦种子"),
            2 * InteractionRules.DaySeconds, 90, 0, 0);
        Assert.That(drowned.Dead, Is.True);
        Assert.That(dried.Dead, Is.True);
    }

    [Test]
    public void RemainingFertilitySurvivesHarvest()
    {
        PotState pot = PlantGrowth.Sow(new(), "小麦种子");
        for (int i = 1; i <= 2; i++)
            pot = PlantGrowth.Advance(pot with { Water = 45, Tended = true }, InteractionRules.DaySeconds, 100, 50, 1);
        Assert.That(PlantGrowth.Harvest(pot), Is.EqualTo(("小麦", 4, true)));
        PotState empty = PlantGrowth.Empty(pot);
        Assert.That(empty.Seed, Is.Null);
        Assert.That(empty.Fertility, Is.EqualTo(44));
        Assert.Throws<InvalidOperationException>(() => PlantGrowth.Harvest(empty));
    }

    [Test]
    public void FavoriteFoodAndOverfeedingAffectMood()
    {
        AnimalState start = new(720, Fullness: 35);
        AnimalState fed = AnimalCare.Feed(start, Chicken, Chicken.FavoriteFood);
        AnimalState full = AnimalCare.Feed(fed, Chicken, Chicken.FavoriteFood);
        AnimalState overfed = AnimalCare.Feed(full, Chicken, Chicken.FavoriteFood);
        Assert.That(fed.Mood, Is.GreaterThan(start.Mood));
        Assert.That(overfed.Mood, Is.LessThan(full.Mood));
        AnimalState cared = AnimalCare.Comfort(start);
        Assert.That(AnimalCare.Comfort(cared), Is.EqualTo(cared));
    }

    [Test]
    public void AnimalProducesAndThenStarvesWithoutCare()
    {
        AnimalState animal = new(720, Fullness: 100, Mood: 95, Age: 2, Cared: true);
        (AnimalState updated, AnimalYield first) = AnimalCare.Advance(animal, Chicken, 720, 1);
        Assert.That(first.FineProducts, Is.EqualTo(1));
        Assert.That(first.Manure, Is.EqualTo(1));
        (AnimalState dead, AnimalYield later) = AnimalCare.Advance(updated, Chicken, 30 * 86400, 1);
        Assert.That(dead.Dead, Is.True);
        Assert.That(later.Products + later.FineProducts, Is.LessThan(5));
        Assert.That(AnimalCare.Advance(dead, Chicken, 365 * 86400, 1).Yield, Is.EqualTo(new AnimalYield(0, 0, 0)));
    }

    [Test]
    public void NaturalResourcesHaveFiniteToolDrivenWork()
    {
        ResourceNode iron = InteractionRules.Veins["铁矿脉"];
        Assert.Throws<InvalidOperationException>(() => iron.Extract(new(), "铲子"));
        (ResourceState partiallyMined, bool complete) = iron.Extract(new(), "矿镐");
        Assert.That(complete, Is.False);
        (ResourceState second, bool secondComplete) = iron.Extract(partiallyMined, "矿镐");
        Assert.That(secondComplete, Is.False);
        (ResourceState third, bool thirdComplete) = iron.Extract(second, "矿镐");
        Assert.That(thirdComplete, Is.True);
        Assert.Throws<InvalidOperationException>(() => iron.Extract(third, "矿镐"));
    }

    [Test]
    public void ResourceWaveRespectsTidesAndBoundedSceneCapacity()
    {
        Coast coast = new();
        Assert.That(coast.NextRefill(0), Is.EqualTo(12 * 3600));
        Assert.That(coast.NextRefill(7 * 3600), Is.EqualTo(24 * 3600));
        NaturalItem? resource = coast.Replenish([], new Random(13));
        Assert.That(resource, Is.Not.Null);
        Assert.That(coast.Resources, Does.Contain(resource!.Name));
        WorldDrop[] full = Enumerable.Range(0, 6).Select(i =>
            new WorldDrop(i.ToString(), coast.Id, "海藻", 1, .2, .2)).ToArray();
        Assert.That(coast.Replenish(full, new Random(13)), Is.Null);
    }

    [Test]
    public void ForestAndMineUseIndependentClocksAndIgnoreCoastalTides()
    {
        Forest forest = new();
        Mine mine = new();
        Random random = new(15);
        Assert.That(forest.Resources, Does.Contain(forest.Replenish([], random)!.Name));
        Assert.That(mine.Resources, Does.Contain(mine.Replenish([], random)!.Name));
        Assert.That(forest.NextRefill(7199), Is.EqualTo(7199 + 12 * 3600));
        Assert.That(mine.NextRefill(14399), Is.EqualTo(14399 + 24 * 3600));
    }

    [Test]
    public void CarriedStateRetainsRemainingGrowthTime()
    {
        PotState state = PlantGrowth.Advance(PlantGrowth.Sow(new(), "小麦种子"), 30, 100, 50, 0);
        string carried = System.Text.Json.JsonSerializer.Serialize(state);
        PotState replaced = System.Text.Json.JsonSerializer.Deserialize<PotState>(carried)!;
        Assert.That(replaced, Is.EqualTo(state));
        PotState afterPlacement = PlantGrowth.Advance(replaced, 30, 100, 50, 0);
        Assert.That(afterPlacement.RemainingSeconds, Is.EqualTo(InteractionRules.Crops["小麦种子"].StageSeconds - 60));
    }

    [Test]
    public void HydroponicsHaveDifferentWaterConditionsThanSoil()
    {
        PotState seedling = PlantGrowth.Sow(new(Water: 100), "小麦种子");
        PotState hydro = PlantGrowth.Advance(seedling, 2 * InteractionRules.Crops["小麦种子"].StageSeconds, 90, 90, 0, hydroponic: true);
        Assert.That(hydro.Dead, Is.False);
        Assert.That(hydro.Stage, Is.EqualTo(2));
        Assert.That(hydro.Water, Is.LessThan(100));
    }
}
