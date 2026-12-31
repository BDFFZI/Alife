using System;
using System.Collections.Generic;
using System.Linq;

namespace Alife.Function.LifeSimulation;

internal sealed record Cultivation(string? Vessel, Func<int, int, double> GrowthRate)
{
    internal bool Supports(string vessel) => Vessel == null || Vessel == vessel;
}

internal sealed record Crop(string Seed, string Product, int IdealWater, int Days, int CarePerDay,
    int Yield, string Asset, Cultivation Cultivation)
{
    internal int StageSeconds => Days * InteractionRules.DaySeconds / 3;
    internal int CareSeconds => InteractionRules.DaySeconds / CarePerDay;
}

internal static partial class InteractionRules
{
    internal const int FertilityGain = 50;
    internal const int FertilityCost = 8;
    internal const string Pot = "花盆";
    internal const string HydroPot = "水培花瓶";

    // 容器不限的作物与水生花卉都需要光照。菌类缺少遮阴或湿度时，每缺一项多用一倍基础时间。
    internal static readonly Cultivation Garden = new(null, Sunlight);
    internal static readonly Cultivation Aquatic = new(HydroPot, Sunlight);
    internal static readonly Cultivation Fungi = new(Pot, (light, humidity) =>
        1d / (1 + (light > 30 ? 1 : 0) + (humidity < 70 ? 1 : 0)));

    // 播种材料、收获物、土培目标水分（水生花卉为最低适宜水分）、成熟天数、每日照料次数、基础产量、图标、栽培方式
    internal static readonly IReadOnlyDictionary<string, Crop> Crops = new Crop[] {
        new("小麦种子", "小麦", 45, 2, 1, 2, "wheat", Garden),
        new("胡萝卜种子", "胡萝卜", 55, 2, 1, 3, "carrot", Garden),
        new("草莓种子", "草莓", 70, 3, 2, 3, "strawberry", Garden),
        new("番茄种子", "番茄", 65, 3, 2, 3, "tomato", Garden),
        new("玉米种子", "玉米", 55, 3, 1, 3, "corn", Garden),
        new("茄子种子", "茄子", 60, 3, 2, 3, "eggplant", Garden),
        new("黄瓜种子", "黄瓜", 75, 2, 2, 3, "cucumber", Garden),
        new("南瓜种子", "南瓜", 65, 3, 2, 2, "pumpkin", Garden),
        new("甜椒种子", "甜椒", 55, 3, 2, 3, "pepper", Garden),
        new("土豆种子", "土豆", 50, 2, 1, 4, "potato", Garden),
        new("水稻种子", "水稻", 85, 3, 2, 4, "rice", Garden),
        new("洋葱种子", "洋葱", 45, 2, 1, 3, "onion", Garden),
        new("卷心菜种子", "卷心菜", 65, 2, 2, 2, "cabbage", Garden),
        new("白萝卜种子", "白萝卜", 55, 2, 1, 3, "radish", Garden),
        new("大豆种子", "大豆", 50, 2, 1, 4, "soybean", Garden),
        new("荷花种子", "荷花", 55, 3, 2, 2, "lotus", Aquatic),
        new("睡莲种子", "睡莲", 50, 3, 2, 2, "water-lily", Aquatic),
        new("蘑菇菌种", "蘑菇", 65, 2, 2, 3, "mushroom", Fungi),
        new("牛肝菌菌种", "牛肝菌", 65, 3, 2, 2, "porcini", Fungi),
        new("鸡油菌菌种", "鸡油菌", 70, 3, 2, 2, "chanterelle", Fungi),
        new("木耳菌种", "木耳", 75, 2, 2, 3, "wood-ear", Fungi)
    }.ToDictionary(crop => crop.Seed, StringComparer.Ordinal);

    internal static readonly IReadOnlyDictionary<string, string> Fertilizers = new Dictionary<string, string>(StringComparer.Ordinal) {
        [Manure] = "manure", ["堆肥"] = "compost", ["草木灰"] = "ash"
    };

    static double Sunlight(int light, int humidity) => light < 15 ? 0 : light < 50 ? .5 : 1;
}
