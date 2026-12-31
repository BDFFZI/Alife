using Alife.Function.LifeSimulation;
using Alife.Function.VirtualWorld;
using NUnit.Framework;

namespace Alife.Test.LifeSimulation;

public partial class IntegrationTests
{
    [Test]
    public void RuleCatalogFollowsLiveRegistrationsAndGameplayValues()
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        Dictionary<string, ItemRule> rules = simulation.DescribeRules();
        Assert.That(rules.Keys, Is.EquivalentTo(world.ItemNames));
        Assert.That(rules["床"].Activity, Is.SameAs(InteractionRules.Sleep));
        Assert.That(rules["鱼塘"].Activity, Is.SameAs(InteractionRules.Fishing));
        Assert.That(rules["床"].Bindings, Does.Contain(new Mechanism("持续状态", "RoleActivity")));
        Assert.That(rules["浴缸"].Bindings, Does.Contain(new Mechanism("限时活动", "RoleActivity")));
        Assert.That(rules["橡树"].Bindings, Is.SupersetOf(rules["铁矿脉"].Bindings));
        Assert.That(rules["橡树"].Activity!.EnergyAt(180), Is.EqualTo(3));
        Assert.That(rules["橡树"].Matches("RegisterWork"), Is.True);
        Assert.That(rules["蘑菇菌种"].Matches("矿洞 100%"), Is.True);
        Assert.That(rules["鸭"].Matches(InteractionRules.Livestock["鸭"].FavoriteFood), Is.True);
        Assert.That(rules["种有荷花的水培花瓶"].Matches("荷花种子"), Is.True);
        Assert.That(rules["苹果树苗"].Matches("森林"), Is.True);
        foreach (Recipe recipe in InteractionRules.Recipes.SelectMany(group => group))
        {
            Assert.That(rules[recipe.Station].Matches("RegisterStation"), Is.True);
            Assert.That(rules.ContainsKey(recipe.Product), Is.True);
        }

        simulation.RegisterItem("试验口粮", new(simulation.GetIcon("apple"), Restores: new(13, 0, 0, 0)), "样例");
        ItemRule added = simulation.DescribeRules()["试验口粮"];
        Assert.That(added.Matches("样例"), Is.True);
        Assert.That(added.Matches("饱食 +13"), Is.True);
        Assert.That(added.Matches("Consume"), Is.True);
    }
}
