using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("给家畜喂一份喜爱的食物或饲料，计入当天照料。")]
    public Task FeedAnimal(string entityId, string itemName) =>
        ActAsync(entityId, itemName, drop => InteractionRules.Livestock.ContainsKey(drop.Name));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("安抚今天尚未照料的家畜。")]
    public Task PetAnimal(string entityId) =>
        ActAsync(entityId, null, drop => InteractionRules.Livestock.ContainsKey(drop.Name) && SimulationWorld.Instance.ReadAnimal(drop).Cared == false);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("给空陷阱添加一份诱饵。无诱饵时动物碰到也能捕获。")]
    public Task BaitTrap(string entityId, string itemName) =>
        ActAsync(entityId, itemName, drop => drop.Name == "陷阱");
}
