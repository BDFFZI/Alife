using System.ComponentModel;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("走到座椅或沙发坐下休息，每15分钟恢复1精力。")]
    public Task SitDown(string entityId) => UseFurnitureAsync(entityId, InteractionRules.Sit);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("走到床或其他寝具睡觉，每15分钟恢复4精力。饱食或水分≤10时减半，清洁≤10再减1，最低1。")]
    public Task Sleep(string entityId) => UseFurnitureAsync(entityId, InteractionRules.Sleep);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在浴缸泡澡，15分钟后恢复清洁和精力，自动结束。")]
    public Task Bathe(string entityId) => UseFurnitureAsync(entityId, InteractionRules.Washing["浴缸"]);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在洗手池洗漱，2分钟后恢复清洁，自动结束。")]
    public Task Wash(string entityId) => UseFurnitureAsync(entityId, InteractionRules.Washing["洗手池"]);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("离开正在使用的家具。提前结束洗漱或泡澡不会获得清洁收益。")]
    public async Task GetUp() =>
        interactor.Poke(await SimulationWorld.Instance.GetUpAsync(Character.Name));

    internal async Task UseFurnitureAsync(string id, FurnitureActivity activity) =>
        interactor.Poke(await SimulationWorld.Instance.StartRestAsync(Character.Name, FindDrop(id), activity, ChatActivity));
}
