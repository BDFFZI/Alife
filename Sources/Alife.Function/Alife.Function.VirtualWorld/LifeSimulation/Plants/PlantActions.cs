using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("在花盆或水培花瓶中播种。传种子或菌种全名，荷花睡莲必须水培，菌种必须土培且喜阴湿。")]
    public Task PlantSeed(string entityId, string itemName) =>
        ActAsync(entityId, itemName, drop => IsPot(drop) && InteractionRules.Crops.ContainsKey(itemName));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用背包中的水壶给花盆或水培花瓶浇水。")]
    public async Task WaterPlant(string entityId)
    {
        SimulationWorld simulation = SimulationWorld.Instance;
        WorldPlatform platform = WorldPlatform.Current;
        WorldDrop pot = FindDrop(entityId);
        if (IsPot(pot) == false || pot.Quantity != 1) throw new InvalidOperationException("请选择单独摆放的花盆或水培花瓶。");
        PotState before = simulation.ReadPot(pot);
        if (before.Water >= 100) throw new InvalidOperationException("水分已经充足。");
        if (platform.GetCharacter(Character.Name).StackCount(SimulationWorld.WateringCan) == 0)
            throw new InvalidOperationException("背包中缺少水壶。");

        bool played = await simulation.PlayAtAsync(ChatActivity, pot, nameof(WaterPlant), simulation.WateringPoint(pot));
        if (played) await platform.LocateAsync(Character.Name);
        else await ApproachAsync(pot);
        DestroyCancellationToken.ThrowIfCancellationRequested();

        // 播放期间作物可以自然生长。使用最新进度，不能覆盖别人刚浇的水。
        WorldDrop current = FindDrop(entityId);
        if (current.WorldId != pot.WorldId || current.X != pot.X || current.Y != pot.Y || current.Name != pot.Name ||
            current.Quantity != 1)
            throw new InvalidOperationException("花盆已变化，浇水已取消。");
        PotState state = simulation.ReadPot(current);
        if (state.Water > before.Water) throw new InvalidOperationException("花盆已经浇过水了。");
        interactor.Poke(simulation.WaterPot(Character.Name, current, state, showEffect: !played));
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("给盆栽施肥，消耗粪便、堆肥或草木灰一份。")]
    public Task Fertilize(string entityId, string itemName) =>
        ActAsync(entityId, itemName, drop => IsPot(drop) && InteractionRules.Fertilizers.ContainsKey(itemName) && SimulationWorld.Instance.ReadPot(drop).Fertility < 100);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("仅照料花盆或水培花瓶中本轮未照料的生长期作物，不耗道具。树苗靠光照生长，无需照料。")]
    public Task TendPlant(string entityId) =>
        ActAsync(entityId, null, drop => IsPot(drop) && SimulationWorld.Instance.ReadPot(drop) is { Seed: not null, Tended: false, Dead: false, Mature: false });

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用铲子清除盆内作物，保留容器。")]
    public Task ClearPlant(string entityId) =>
        ActAsync(entityId, "铲子", drop => IsPot(drop) && SimulationWorld.Instance.ReadPot(drop).Seed != null);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用采集篮收获成熟作物或采摘果树，产物掉落在地上。")]
    public Task Harvest(string entityId) =>
        ActAsync(entityId, "采集篮", drop => IsPot(drop) || WorldPlatform.Current.MatchesTag(drop.Name, "树木"));

    static bool IsPot(WorldDrop drop) => WorldPlatform.Current.MatchesTag(drop.Name, "花盆");
}
