using Alife.Function.LifeSimulation;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public class InteractionRulesTests
{
    [Test]
    public void HandbookMatchesRegisteredRules()
    {
        string[] rows = File.ReadAllLines(Path.Combine(TestContext.CurrentContext.TestDirectory, "LifeSimulation.md"))
            .Where(line => line.StartsWith('|')).Select(line => line.Replace(" ", "")).ToArray();

        foreach (Crop crop in InteractionRules.Crops.Values)
        {
            Check(crop.Product, crop.Seed, crop.Cultivation.Vessel ?? "两用", crop.IdealWater,
                crop.Days, crop.CarePerDay, crop.Yield, crop.Yield + 2);
        }
        foreach (AnimalSpecies animal in InteractionRules.Livestock.Values)
            Check(animal.Name, animal.FavoriteFood, animal.Habitat, animal.Shelter, animal.Predator, animal.Product, animal.FineProduct);
        foreach (TreeSpecies tree in InteractionRules.Trees)
            Check(tree.Seed, tree.Sapling, tree.Name, tree.Fruit ?? "无");
        NaturalScene[] scenes = [new Forest(), new Mine(), new Coast()];
        foreach ((string name, string[] foods) in InteractionRules.WildlifeFood)
            Check(name, scenes.Single(scene => scene.Resources.Contains(name)).Name, string.Join("、", foods));
        foreach (Recipe recipe in InteractionRules.Recipes.SelectMany(group => group))
            Check(recipe.Station, string.Join("、", recipe.Materials), recipe.Extra ?? "无", recipe.Product, recipe.Minutes);
        foreach (FishingSpot spot in InteractionRules.FishingSpots)
        {
            string location = spot.WorldId == null ? "可放在各世界" : "仅限" + scenes.Single(scene => scene.Id == spot.WorldId).Name;
            Check(spot.Name, location, string.Join("、", spot.Rod), string.Join("、", spot.Net));
        }
        foreach ((string name, ResourceNode vein) in InteractionRules.Veins)
            Check(name, vein.Tool, SimulationWorld.Duration(vein.Harvest!.Seconds), string.Join("、", vein.Products), vein.Remains);

        void Check(params object[] cells) => Assert.That(rows, Does.Contain("|" + string.Join("|", cells) + "|"));
    }

    [Test]
    public void AllCropsReachMaximumYieldWithIdealCare()
    {
        foreach (Crop crop in InteractionRules.Crops.Values)
        {
            Assert.That(crop.CarePerDay, Is.InRange(1, 2));
            string vessel = crop.Cultivation.Vessel ?? InteractionRules.Pot;
            PotState pot = PlantGrowth.Sow(new(), crop.Seed, vessel);
            bool fungi = crop.Cultivation == InteractionRules.Fungi;
            int rounds = crop.Days * crop.CarePerDay;
            for (int round = 1; round <= rounds; round++)
            {
                pot = PlantGrowth.Advance(pot with { Fertility = 60, Water = crop.IdealWater - (fungi ? 15 : 0), Tended = true },
                    crop.CareSeconds, fungi ? 0 : 100, fungi ? 80 : 50, 1, vessel == InteractionRules.HydroPot);
                Assert.That(pot.Stage, Is.EqualTo(3 * round / rounds), crop.Seed);
            }
            Assert.That(PlantGrowth.Harvest(pot), Is.EqualTo((crop.Product, crop.Yield + 2, true)), crop.Seed);
        }
    }

    [Test]
    public void WellFedLivestockFirstProduceOnThirdCycle()
    {
        foreach (AnimalSpecies species in InteractionRules.Livestock.Values)
        {
            int seconds = InteractionRules.DaySeconds;
            AnimalState animal = new(seconds);
            for (int cycle = 1; cycle <= 3; cycle++)
            {
                if (cycle > 1) animal = AnimalCare.Feed(animal, species, species.FavoriteFood);
                (animal, AnimalYield yield) = AnimalCare.Advance(AnimalCare.Comfort(animal), species, seconds, 1);
                Assert.That(yield, Is.EqualTo(new AnimalYield(0, cycle == 3 ? 1 : 0, 1)), species.Name);
            }
        }
    }
}
