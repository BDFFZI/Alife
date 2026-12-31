using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

[Module("虚拟世界", "探索场景、管理背包和属性、交易、种植养殖、采集、钓鱼、制作、烹饪和起居。", editorUI: typeof(WorldSettingsUI), defaultCategory: "Alife 官方/创意娱乐")]
public sealed partial class LifeSimulationService(XmlFunctionCaller functions, Interactor<LifeSimulationService> interactor,
    CharacterSystem characters, ChatActivitySystem activities) : ChatBehaviour, IConfigurable<SurvivalPressureConfig>
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("放置生活模拟中的花盆、动物、家具、工具或资源，坐标0~1。消耗实际背包对应物品。放置橡子或果树种子即可种树，需要光照。携带状态的物品可指定实例ID。")]
    public async Task PlaceSimulationItem(string itemName, double x, double y, string instanceId = "")
    {
        if (SimulationWorld.Instance.Owns(itemName) == false)
            throw new InvalidOperationException($"「{itemName}」不在生活模拟物品清单中。用 FindItems 查准确名称，再向商店换货。");
        WorldPlatform platform = WorldPlatform.Current;
        string worldId = platform.GetCharacter(Character.Name).WorldId;
        await SimulationWorld.Instance.ApproachAsync(Character.Name, worldId, x, y);
        DestroyCancellationToken.ThrowIfCancellationRequested();
        string? carried = instanceId.Length == 0 ? null :
            WorldPlatform.ResolveId(instanceId, platform.GetCharacter(Character.Name).Instances.Keys);
        WorldDrop drop = platform.Place(Character.Name, new(itemName, 1), x, y, carried);
        interactor.Poke($"已放置{itemName} {WorldPlatform.ShortId(drop.Id)}");
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("收起花盆、树苗、动物、家具或工具。野生动物需先捕获，成树只能砍伐。")]
    public async Task PackSimulationItem(string entityId)
    {
        WorldDrop drop = FindMovable(entityId);
        if (SimulationWorld.Instance.CanPack(drop.Name) == false) throw new InvalidOperationException("请选择可以收纳的生活模拟物品。");
        await ApproachAsync(drop);
        if (FindDrop(entityId).Name != drop.Name) throw new InvalidOperationException("收纳目标已变化。");
        SimulationWorld.Instance.Take(Character.Name, drop);
        interactor.Poke($"已收起{drop.Name}。");
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("徒手捡散物或掉落物。新掉落物用 WorldStatus 查新编号，多个编号用逗号分隔一起拾取。")]
    public async Task GatherResource(string entityId, CancellationToken cancellationToken)
    {
        List<string> results = [];
        List<string> errors = [];
        foreach (string id in entityId.Split([',', '，'], StringSplitOptions.TrimEntries).Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { results.Add(await PickUpAsync(id, false)); }
            catch (InvalidOperationException error) { errors.Add($"{id}：{error.Message}"); }
        }
        if (results.Count == 0) throw new InvalidOperationException(string.Join("；", errors));
        string message = "已拾取" + string.Join("、", results);
        if (errors.Count > 0) message += "。失败：" + string.Join("；", errors);
        interactor.Poke(message);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("清理地上的粪便，放入背包作为肥料。")]
    public async Task CleanManure(string entityId) => interactor.Poke($"已拾取{await PickUpAsync(entityId, true)}。");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("自动走近并搬动物品到坐标0~1，保留状态。成树、树桩和资源点不可搬。")]
    public async Task MoveSimulationItem(string entityId, double x, double y)
    {
        WorldDrop drop = FindMovable(entityId);
        if (SimulationWorld.Instance.Owns(drop.Name) == false) throw new InvalidOperationException("请选择生活模拟物品。");
        await SimulationWorld.Instance.MoveAsync(Character.Name, drop, x, y);
        interactor.Poke($"已移动{drop.Name}。");
    }

    protected override Task OnAwake()
    {
        ChatBot.ChatContentSend += OnChatContentSend;
        SimulationWorld.ActivityCompleted += OnActivityCompleted;
        functions.RegisterHandler(new XmlHandler(this) { Description = "背包和场景以查询、回执为准，口头赠送不入账。entityId 用 WorldStatus 编号。同世界自动走近，直接调用，可批量。砍树、采矿、挖掘先简短 Speak，再调用一次。作业中可聊天，原地等通知。" },
            cancellationToken: DestroyCancellationToken);
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        ChatBot.ChatContentSend -= OnChatContentSend;
        SimulationWorld.ActivityCompleted -= OnActivityCompleted;
        return DetachAsync();
    }

    void OnActivityCompleted(string actor, string message)
    {
        if (actor == Character.Name) interactor.Poke(message);
    }

    WorldDrop FindMovable(string id)
    {
        WorldDrop drop = FindDrop(id);
        WorldPlatform platform = WorldPlatform.Current;
        if (platform.MatchesTag(drop.Name, "树木") || platform.MatchesTag(drop.Name, "资源点") || drop.Name == "树桩")
            throw new InvalidOperationException($"{drop.Name}不能搬走。{platform.Describe(drop)}");
        return drop;
    }

    async Task<string> PickUpAsync(string id, bool manure)
    {
        WorldDrop drop = FindDrop(id);
        if (SimulationWorld.Instance.IsCollectible(drop.Name) == false || (drop.Name == InteractionRules.Manure) != manure)
            throw new InvalidOperationException(manure ? "请指定地上的粪便。" : "请选择可拾取的散物或产物。粪便请用 CleanManure。");
        await WorldPlatform.Current.PickUpGroundItemAsync(Character.Name, drop, SimulationWorld.Instance.DesktopBounds(drop));
        return $"{drop.Name}×{drop.Quantity}";
    }

    async Task ActAsync(string id, string? item, Func<WorldDrop, bool> accepts)
    {
        WorldDrop drop = FindDrop(id);
        if (accepts(drop) == false)
            throw new InvalidOperationException($"不能对{drop.Name}执行这项操作，当前状态：{WorldPlatform.Current.Describe(drop)}");
        await ApproachAsync(drop);
        interactor.Poke(await SimulationWorld.Instance.ActAsync(Character.Name, drop, item));
    }

    Task ApproachAsync(WorldDrop drop) =>
        SimulationWorld.Instance.ApproachAsync(Character.Name, drop.WorldId, drop.X, drop.Y);

    WorldDrop FindDrop(string id)
    {
        WorldPlatform platform = WorldPlatform.Current;
        IReadOnlyList<WorldDrop> drops = platform.Drops;
        string world = platform.GetCharacter(Character.Name).WorldId;
        string full = WorldPlatform.ResolveId(id, drops.Where(d => d.WorldId == world).Select(d => d.Id));
        WorldDrop drop = drops.FirstOrDefault(drop => drop.Id == full)
            ?? throw new InvalidOperationException("场景中没有该实体。");
        if (world != drop.WorldId)
            throw new InvalidOperationException(FormattableString.Invariant($"{drop.Name}在另一个世界。请先用 WorldTravel 前往 worldId={drop.WorldId}，x={drop.X:F3}，y={drop.Y:F3}。"));
        return drop;
    }
}
