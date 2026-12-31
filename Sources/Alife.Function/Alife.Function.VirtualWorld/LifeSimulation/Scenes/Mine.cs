using System.Collections.Generic;

namespace Alife.Function.LifeSimulation;

internal sealed class Mine() : NaturalScene("management:mine", "矿洞", "drip", new(0, 80),
    [.. InteractionRules.Veins.Keys, "黏土堆", "碎石", "洞鼠", "石头", "石灰石", "大理石", "黑曜石", "岩盐"], limit: 6, refillHours: 24,
    [new("挂灯矿架", .46, .31), new("铜矿脉", .21, .58), new("铁矿脉", .75, .56),
     new("洞鼠", .23, .81), new("碎石", .46, .72), new("黏土堆", .78, .82), new("煤矿脉", .18, .31)])
{
    internal override void RegisterItems(SimulationWorld world)
    {
        world.RegisterItem("矿镐", new(world.GetIcon("pickaxe"), Width: 56, Height: 56, Usable: true), "工具", "采集", "矿洞");
        foreach ((string name, ResourceNode vein) in InteractionRules.Veins)
            world.RegisterNode(name, vein, "矿脉", "矿洞");
        world.RegisterLighting();
        world.RegisterWildlife("洞鼠", "mouse");
    }
}
