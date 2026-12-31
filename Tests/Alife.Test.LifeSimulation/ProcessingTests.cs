using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public async Task AHouseTakesThreeDaysAndCannotBeBoughtFromRawMaterials()
    {
        Recipe[] recipes = InteractionRules.Recipes.SelectMany(group => group).ToArray();
        Assert.That(recipes.Max(r => r.Minutes), Is.LessThanOrEqualTo(48 * 60));
        string actor = first.Name;
        WorldDrop kiln = world.Spawn("desktop", new("窑炉", 1), .5, .5);
        WorldDrop bench = world.Spawn("desktop", new("工作台", 1), .5, .5);
        world.Produce(actor, "materials", [], [new("木材", 11), new("煤炭", 1), new("树脂", 1), new("铁锭", 1), new("木板", 1)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, kiln.Id, "木材"));
        Assert.That(world.GetCharacter(actor).StackCount("木材"), Is.EqualTo(11));
        world.Produce(actor, "last", [], [new("木材", 1)]);
        int minutes = 0;
        foreach (string product in new[] { "烘干木料", "防腐木料", "木屋框架", "门墙" })
        {
            Assert.Throws<InvalidOperationException>(() => SimulationWorld.ValidateConstructionTrade([new("木材", 99)], [new(product, 1)]));
            Recipe recipe = recipes.Single(r => r.Product == product);
            WorldDrop station = recipe.Station == "窑炉" ? kiln : bench;
            await world.InteractAsync(actor, station.Id, recipe.Materials[0]);
            minutes += recipe.Minutes;
            Advance(Current(station), recipe.Minutes * 60);
            await world.InteractAsync(actor, station.Id);
        }
        Assert.That(minutes, Is.EqualTo(72 * 60));
        WorldCharacter resident = world.GetCharacter(actor);
        Assert.That(resident.StackCount("木地板"), Is.EqualTo(18));
        Assert.That(resident.StackCount("室内墙"), Is.EqualTo(3));
        Assert.That(resident.StackCount("窗墙"), Is.EqualTo(1));
        Assert.That(resident.StackCount("侧墙"), Is.EqualTo(6));
        Assert.That(resident.StackCount("门墙"), Is.EqualTo(1));
        SimulationWorld.ValidateConstructionTrade([new("木地板", 2)], [new("窗墙", 2)]);
    }

    [Test]
    public async Task EachRecipeUsesRealInputsAndCanOnlyBeCollectedOnce()
    {
        string actor = first.Name;
        foreach (IGrouping<string, Recipe> station in InteractionRules.Recipes)
        {
            WorldDrop drop = world.Spawn(WorldPlatform.Desktop, new(station.Key, 1), .5, .5);
            foreach (Recipe recipe in station)
            {
                Assert.That(recipe.Materials, Is.SubsetOf(world.ItemNames));
                Assert.That(world.ItemNames, Does.Contain(recipe.Product));
                string material = recipe.Materials[0];
                world.Produce(actor, Guid.NewGuid().ToString(), [], [new(material, recipe.Quantity + 1)]);
                int materials = world.GetCharacter(actor).StackCount(material);
                if (recipe.Extra != null) world.Produce(actor, Guid.NewGuid().ToString(), [], [new(recipe.Extra, 1)]);
                int before = world.GetCharacter(actor).StackCount(recipe.Product);
                await world.InteractAsync(actor, drop.Id, material);
                Assert.That(SimulationWorld.Instance.RecipesAt(Current(drop)), Is.Empty);
                Assert.That(world.Describe(Current(drop)), Does.Contain(recipe.Product));
                Advance(Current(drop), recipe.Minutes * 60 - 30);
                Assert.That(await world.InteractAsync(actor, drop.Id, material), Does.Contain("距收取"));
                Assert.That(world.GetCharacter(actor).StackCount(material), Is.EqualTo(recipe.Reusable ? materials : materials - recipe.Quantity));
                Assert.That(world.GetCharacter(actor).StackCount(recipe.Product), Is.EqualTo(before));
                Advance(Current(drop), 30);
                await world.InteractAsync(actor, drop.Id);
                await world.InteractAsync(actor, drop.Id);
                Assert.That(world.GetCharacter(actor).StackCount(recipe.Product), Is.EqualTo(before + 1));
                Assert.That(Current(drop).Data, Is.Empty);
            }
            world.PickUp(actor, drop.Id);
        }
    }

    [Test]
    public void RecipeSearchOrdersTheMissingStepsAndSkipsStock()
    {
        string actor = first.Name;
        world.Produce(actor, "raw", [], [new("羊毛", 1), new("手锯", 1), new("木材", 1)]);
        string[] Products(string name) => SimulationWorld.FindRecipes(name, world.GetCharacter(actor)).Select(recipe => recipe.Product).ToArray();
        Assert.That(Products("床"), Is.EqualTo(new[] { "麻线", "布料", "木板", "床" }));
        world.Produce(actor, "stock", [], [new("布料", 1), new("水桶", 1)]);
        Assert.That(Products("床"), Is.EqualTo(new[] { "木板", "床" }));
        Assert.That(Products("蔬菜汤"), Is.EqualTo(new[] { "饮用水", "蔬菜汤" }));
        Assert.That(Products("羊毛"), Is.EqualTo(new[] { "麻线" }));
    }

    [Test]
    public async Task RemoteObjectGivesTheActorTravelCoordinates()
    {
        WorldDrop well = world.Spawn("management:forest", new("水井", 1), .25, .75);
        LifeSimulationService service = (await activities.Activate(first))!.Container.Instances.OfType<LifeSimulationService>().Single();
        InvalidOperationException error = Assert.ThrowsAsync<InvalidOperationException>(() => service.Craft(well.Id, "水桶"))!;
        Assert.That(error.Message, Does.Contain("worldId=management:forest").And.Contain("x=0.250").And.Contain("y=0.750"));
        Assert.That(Current(well).Data, Is.Empty);
    }

    [Test]
    public async Task DinnerNeedsBothIngredientsAndNotifiesTheCookOnce()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        string actor = first.Name;
        WorldDrop stove = world.Spawn(WorldPlatform.Desktop, new("灶台", 1), .5, .5);
        WorldDrop well = world.Spawn(WorldPlatform.Desktop, new("水井", 1), .3, .5);
        world.Produce(actor, "pantry", [], [new("蘑菇", 1), new("水桶", 1)]);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, stove.Id, "蘑菇"));
        Assert.That(world.GetCharacter(actor).StackCount("蘑菇"), Is.EqualTo(1));
        Assert.That(Current(stove).Data, Is.Empty);
        await world.InteractAsync(actor, well.Id, "水桶");
        Advance(Current(well), 120);
        await world.InteractAsync(actor, well.Id);
        Assert.That(world.GetCharacter(actor).StackCount("水桶"), Is.EqualTo(1));
        List<string> notices = [];
        SimulationWorld.ActivityCompleted += (recipient, message) => notices.Add(recipient + message);
        await world.InteractAsync(actor, stove.Id, "蘑菇");
        WorldDrop cooking = Current(stove);
        Advance(cooking, 1800);
        Advance(cooking, 1800);
        Assert.That(notices.Single(), Does.StartWith(actor).And.Contain("蔬菜汤").And.Contain(WorldPlatform.ShortId(stove.Id)));
        Assert.That(simulation.Status(Current(stove), world.Drops).Need, Does.EndWith("soup.png"));
        await world.InteractAsync(actor, stove.Id);
        world.ChangeNeeds(actor, new(-50, -40, 0, 0));
        simulation.Consume(actor, "蔬菜汤");
        Assert.That(world.GetCharacter(actor).Needs, Is.EqualTo(new WorldNeeds(62, 78, 100, 100)));
        Assert.That(world.GetCharacter(actor).StackCount("蔬菜汤"), Is.Zero);
    }

    [Test]
    public async Task SmeltingSurvivesPackingAndFeedsBarnConstruction()
    {
        string actor = first.Name;
        world.Produce(actor, "ore", [], [new("铁矿石", 1), new("木材", 1)]);
        WorldDrop furnace = world.Spawn(WorldPlatform.Desktop, new("熔炉", 1), .5, .5);
        Assert.ThrowsAsync<InvalidOperationException>(() => world.InteractAsync(actor, furnace.Id, "铁矿石"));
        Assert.That(Current(furnace), Is.EqualTo(furnace));
        Assert.That(world.GetCharacter(actor).StackCount("铁矿石"), Is.EqualTo(1));
        world.Produce(actor, "coal", [], [new("煤炭", 1)]);
        await world.InteractAsync(actor, furnace.Id, "铁矿石");
        Assert.That(world.GetCharacter(actor).StackCount("煤炭"), Is.Zero);
        Assert.That(world.GetCharacter(actor).StackCount("铁矿石"), Is.Zero);
        Advance(Current(furnace), 3600);
        world.PickUp(actor, furnace.Id);
        WorldDrop moved = world.Place(actor, new("熔炉", 1), .55, .5, furnace.Id);
        Assert.That(world.Describe(moved), Does.Contain("还需1小时"));
        Advance(moved, 3600);
        await world.InteractAsync(actor, moved.Id);
        WorldDrop table = world.Spawn(WorldPlatform.Desktop, new("工作台", 1), .45, .5);
        await world.InteractAsync(actor, table.Id, "铁锭");
        Assert.That(world.GetCharacter(actor).StackCount("木材"), Is.Zero);
        Advance(Current(table), 8 * 3600);
        await world.InteractAsync(actor, table.Id);
        world.Place(actor, new("谷仓", 1), .4, .5);
        WorldDrop sheep = world.Spawn(WorldPlatform.Desktop, new("羊", 1), .5, .6);
        Assert.That(world.Describe(sheep), Does.Not.Contain("缺谷仓"));
    }
}
