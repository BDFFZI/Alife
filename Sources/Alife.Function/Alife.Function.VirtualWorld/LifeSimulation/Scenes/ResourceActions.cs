using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("斧头伐木，果树3分钟，橡树5分钟。" + HeavyWorkHint)]
    public Task ChopTree(string entityId, CancellationToken cancellationToken) =>
        WorkAsync(entityId, "斧头", cancellationToken);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("矿镐开采2至4分钟。" + HeavyWorkHint)]
    public Task MineOre(string entityId, CancellationToken cancellationToken) =>
        WorkAsync(entityId, "矿镐", cancellationToken);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("铲子挖树桩、草丛、黏土堆或沙滩贝壳堆，耗1精力。饱食、水分须大于0。")]
    public Task Dig(string entityId, CancellationToken cancellationToken) =>
        WorkAsync(entityId, "铲子", cancellationToken);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在矿架上挂一盏矿灯。")]
    public Task HangLantern(string entityId) =>
        ActAsync(entityId, "矿灯", drop => drop.Name == "矿架");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("取回矿架上的矿灯。")]
    public Task RemoveLantern(string entityId) =>
        ActAsync(entityId, null, drop => drop.Name == "挂灯矿架");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("持竿在场30分钟，耗1份鱼饵或蚯蚓，完成耗1精力，离开暂停可续钓。渔网免饵免精力，1小时可收，能离开。")]
    public async Task StartFishing(string entityId, string itemName = "鱼竿")
    {
        if (itemName == "渔网")
        {
            await ActAsync(entityId, itemName, drop => IsFishingSpot(drop) && drop.Data.Length == 0);
            return;
        }
        WorldDrop target = FindDrop(entityId);
        if (itemName != "鱼竿" || IsFishingSpot(target) == false) throw new InvalidOperationException("请在钓点使用鱼竿或渔网。");
        interactor.Poke(await SimulationWorld.Instance.StartRestAsync(Character.Name, target, InteractionRules.Fishing, ChatActivity));
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("收取已完成的鱼获。")]
    public Task CollectFish(string entityId) =>
        ActAsync(entityId, null, drop => IsFishingSpot(drop) && SimulationWorld.IsReady(drop));

    const string HeavyWorkHint = "每分钟耗1精力，离开或饱食、水分、精力归零时暂停，可续作。";

    async Task WorkAsync(string id, string tool, CancellationToken cancellationToken)
    {
        WorldDrop drop = FindDrop(id);
        SimulationWorld simulation = SimulationWorld.Instance;
        OnSiteMotion motion = simulation.WorkMotion(drop.Name, tool) ?? throw new InvalidOperationException($"不能用{tool}处理{drop.Name}。");
        WorldPlatform platform = WorldPlatform.Current;
        string actor = Character.Name;
        if (platform.GetCharacter(actor).StackCount(tool) == 0) throw new InvalidOperationException($"背包中缺少{tool}。");
        using CancellationTokenSource work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, DestroyCancellationToken);
        work.Token.ThrowIfCancellationRequested();
        simulation.CheckWork(actor, drop);
        await simulation.StopRestAsync(actor);
        bool played = await simulation.PlayAtAsync(ChatActivity, drop, motion);
        if (played) await platform.LocateAsync(actor);
        else await ApproachAsync(drop);
        work.Token.ThrowIfCancellationRequested();
        if (tool == "铲子") interactor.Poke(await simulation.ActAsync(actor, drop, tool));
        else simulation.StartWork(ChatActivity, drop);
    }

    static bool IsFishingSpot(WorldDrop drop) =>
        Array.Exists(InteractionRules.FishingSpots, spot => spot.Name == drop.Name && spot.Supports(drop.WorldId));
}
