using System.Collections.Generic;

namespace Alife.Function.LifeSimulation;

internal static partial class InteractionRules
{
    // 工具、随机掉落池、采完留下的实体、图标、操作提示、操作次数
    internal static ResourceNode Grass => new("铲子", [.. Crops.Keys], "青草", "tuft", "用铲子挖出青草和播种材料", 1);
    internal static readonly ResourceNode Shells = new("铲子", ["蛤蜊"], "海螺", "shells", "用铲子挖掘潮间带", 1);
    internal static readonly ResourceNode Clay = new("铲子", ["黏土"], "碎石", "clay-pile", "用铲子挖取黏土", 2);

    // 矿脉图标、开采次数、随机掉落池
    internal static readonly IReadOnlyDictionary<string, ResourceNode> Veins = new Dictionary<string, ResourceNode> {
        ["铜矿脉"] = Vein("copper", 2, "铜矿石"),
        ["铁矿脉"] = Vein("iron", 3, "铁矿石"),
        ["煤矿脉"] = Vein("coal", 2, "煤炭"),
        ["银矿脉"] = Vein("silver", 3, "银矿石"),
        ["金矿脉"] = Vein("gold", 4, "金矿石"),
        ["锡矿脉"] = Vein("tin", 2, "锡矿石"),
        ["铅矿脉"] = Vein("lead", 3, "铅矿石"),
        ["石英矿脉"] = Vein("quartz", 4, "石英", "钻石", "红宝石", "绿宝石", "蓝宝石", "紫水晶", "黄玉")
    };

    static ResourceNode Vein(string asset, int work, params string[] products) =>
        new("矿镐", products, "碎石", asset + "-vein", $"用矿镐开采{products[0]}", work,
            new(work * 60, work * 3, work * 4));
}
