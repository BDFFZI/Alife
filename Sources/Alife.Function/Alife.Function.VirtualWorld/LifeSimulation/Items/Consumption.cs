using System;
using System.ComponentModel;
using System.Linq;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("吃掉背包里一份可以直接食用的食物或料理。")]
    public void Eat(string itemName)
    {
        if (IsDrink(itemName) || itemName == "肥皂") throw new InvalidOperationException("请选择可食用的食物。");
        Consume(itemName);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("喝一份饮用水、牛奶、羊奶、果汁或其他饮品。")]
    public void Drink(string itemName)
    {
        if (IsDrink(itemName) == false) throw new InvalidOperationException("请选择饮品。");
        Consume(itemName);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("消耗背包里的肥皂清洁身体。")]
    public void UseSoap() => Consume("肥皂");

    static bool IsDrink(string name) => WorldPlatform.Current.MatchesTag(name, "饮品") || InteractionRules.Milk.Contains(name);

    internal void Consume(string itemName)
    {
        SimulationWorld.Instance.Consume(Character.Name, itemName);
        interactor.Poke($"已使用{itemName}。");
    }
}
