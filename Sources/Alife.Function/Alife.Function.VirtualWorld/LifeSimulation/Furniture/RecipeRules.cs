using System;
using System.Linq;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record Recipe(string Station, string[] Materials, string Product, int Minutes, string? Extra = null,
    bool Reusable = false, int Quantity = 1, WorldItem[]? Additional = null)
{
    internal int Seconds => Minutes * 60;

    internal bool Produces(string name) => Product == name || Additional?.Any(item => item.Name == name) == true;
    internal bool Uses(string name) => Station == name || Extra == name || Materials.Contains(name);

    internal string Describe() =>
        $"{string.Join("或", Materials)}{(Quantity == 1 ? "" : $"×{Quantity}")}{(Reusable ? "（保留）" : "")}{(Extra == null ? "" : " + " + Extra)} → {Product}" +
        $"{(Additional == null ? "" : "、" + string.Join("、", Additional.Select(i => i.ToString())))} · {SimulationWorld.Duration(Seconds)}";
}

internal static partial class InteractionRules
{
    static readonly string[] Eggs = ["鸡蛋", "鸭蛋", "鹅蛋", "火鸡蛋", "优质鸡蛋", "优质鸭蛋", "优质鹅蛋", "优质火鸡蛋"];
    static readonly string[] FoodFish = ["鲤鱼", "鲫鱼", "草鱼", "鲶鱼", "虹鳟鱼", "三文鱼", "金枪鱼", "鳕鱼", "比目鱼", "海鲈鱼", "沙丁鱼"];
    internal static readonly string[] Milk = ["牛奶", "优质牛奶", "羊奶", "优质羊奶"];

    // 家具、主料任选一种、成品、分钟、辅料。Reusable 表示主料是可重复使用的工具。
    internal static readonly ILookup<string, Recipe> Recipes = new Recipe[] {
        new("木桶", ["青草", "海藻", "干草", "树叶"], "堆肥", 1440),
        new("篝火", ["树枝", "浮木"], "草木灰", 60),
        new("石磨", ["大豆", "玉米", "小麦"], "饲料", 30),
        new("窑炉", ["黏土"], "花盆", 360, "煤炭"),
        new("熔炉", ["铁矿石"], "铁锭", 120, "煤炭"),
        new("工作台", ["木材"], "鸡舍", 240, "树枝"),
        new("工作台", ["铁锭"], "谷仓", 480, "木材"),
        new("工作台", ["树枝"], "陷阱", 60, "青草"),
        new("榨汁机", ["苹果"], "苹果汁", 5),
        new("榨汁机", ["橙子"], "橙汁", 5),
        new("烧烤架", FoodFish, "烤鱼", 30),
        new("灶台", Eggs, "煎蛋", 5),
        new("灶台", ["胡萝卜", "番茄", "洋葱", "南瓜", "卷心菜", "蘑菇", "木耳"], "蔬菜汤", 30, "饮用水"),
        new("水井", ["水桶"], "饮用水", 2, Reusable: true),
        new("工作台", ["手锯"], "木板", 15, "木材", Reusable: true),
        new("窑炉", ["木材"], "烘干木料", 36 * 60, "煤炭", Quantity: 12),
        new("工作台", ["烘干木料"], "防腐木料", 24 * 60, "树脂"),
        new("工作台", ["防腐木料"], "木屋框架", 8 * 60, "铁锭"),
        new("工作台", ["木屋框架"], "门墙", 4 * 60, "木板",
            Additional: [new("室内墙", 3), new("窗墙", 1), new("侧墙", 6), new("木地板", 18)]),
        new("工作台", ["木板"], "椅子", 45, "木材"),
        new("工作台", ["布料"], "床", 120, "木板"),
        new("工作台", ["绳子"], "水桶", 30, "木板"),
        new("工作台", ["石头", "碎石"], "灶台", 90, "黏土"),
        new("工作台", ["砖块"], "烤箱", 120, "铁锭"),
        new("工作台", ["铜锭"], "浴缸", 120, "木板"),
        new("窑炉", ["碎石"], "砖块", 360, "黏土"),
        new("熔炉", ["铜矿石"], "铜锭", 90, "煤炭"),
        new("铁砧", ["铁锭"], "矿镐", 60, "木材"),
        new("铁砧", ["铜锭"], "斧头", 45, "木材"),
        new("纺车", ["棉花", "亚麻", "羊毛", "优质羊毛"], "麻线", 30),
        new("织布机", ["麻线"], "布料", 60),
        new("织布机", ["干草", "亚麻"], "绳子", 20),
        new("风车", ["小麦"], "面粉", 15),
        new("石磨", ["岩盐"], "食盐", 15),
        new("黄油桶", Milk, "黄油", 15),
        new("电饭煲", ["水稻"], "米饭", 30, "饮用水"),
        new("灶台", ["米饭"], "蛋炒饭", 10, "煎蛋"),
        new("灶台", ["牛肉"], "牛排", 15, "黄油"),
        new("灶台", ["虾"], "白灼虾", 5, "饮用水"),
        new("灶台", ["面粉"], "松饼", 15, "牛奶"),
        new("吊锅", FoodFish, "鱼汤", 30, "饮用水"),
        new("吊锅", ["茶叶"], "茶", 5, "饮用水"),
        new("吊锅", Milk, "奶酪", 180, "食盐"),
        new("烧烤架", ["鱿鱼"], "烤鱿鱼", 15),
        new("烤箱", ["面粉"], "面包", 160, "饮用水"),
        new("烤箱", ["苹果"], "苹果派", 120, "面粉"),
        new("烤箱", Eggs, "蛋糕", 180, "面粉"),
        new("烤箱", ["鸡腿"], "烤鸡", 45, "食盐"),
        new("烤箱", ["面包"], "吐司", 5, "黄油"),
        new("水槽", ["生菜", "黄瓜", "卷心菜"], "沙拉", 5, "番茄")
    }.ToLookup(recipe => recipe.Station, StringComparer.Ordinal);
}
