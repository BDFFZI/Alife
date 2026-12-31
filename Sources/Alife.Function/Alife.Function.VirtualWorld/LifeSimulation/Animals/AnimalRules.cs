using System;
using System.Collections.Generic;
using System.Linq;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record AnimalSpecies(string Name, string FavoriteFood, string Product, string FineProduct,
    string Habitat, string Shelter, string Predator, string Asset, string ProductIcon, int Width, int Height, WorldNeeds? Restores = null, WorldNeeds? FineRestores = null);

internal static partial class InteractionRules
{
    // 家畜、喜食、普通产物、优质产物、偏好环境、住所、天敌、动物图标、产物图标、宽、高、两种产物的食用恢复
    internal static readonly IReadOnlyDictionary<string, AnimalSpecies> Livestock = new AnimalSpecies[] {
        new("鸡", "小麦", "鸡蛋", "优质鸡蛋", "草地", "鸡舍", "狐狸", "chicken", "egg", 48, 32),
        new("羊", "青草", "羊毛", "优质羊毛", "草地", "谷仓", "狼", "sheep", "wool", 56, 36),
        new("牛", "胡萝卜", "牛奶", "优质牛奶", "草地", "谷仓", "狼", "cow", "milk", 64, 38, new(8, 18, 0, 0), new(12, 22, 0, 0)),
        new("鸭", "玉米", "鸭蛋", "优质鸭蛋", "鱼塘", "鸡舍", "狐狸", "duck", "duck-egg", 49, 32),
        new("鹅", "青草", "鹅蛋", "优质鹅蛋", "鱼塘", "鸡舍", "狐狸", "goose", "goose-egg", 56, 38),
        new("山羊", "青草", "羊奶", "优质羊奶", "草地", "谷仓", "狼", "goat", "goat-milk", 56, 38, new(8, 16, 0, 0), new(12, 20, 0, 0)),
        new("猪", "土豆", "松露", "优质松露", "干草堆", "谷仓", "狼", "pig", "truffle", 62, 38),
        new("火鸡", "玉米", "火鸡蛋", "优质火鸡蛋", "草地", "鸡舍", "狐狸", "turkey", "turkey-egg", 56, 36),
        new("羊驼", "青草", "羊驼毛", "优质羊驼毛", "草地", "谷仓", "狼", "alpaca", "alpaca-wool", 59, 40)
    }.ToDictionary(animal => animal.Name, StringComparer.Ordinal);

    // 对应食物可引诱动物靠近，空陷阱也能捕捉路过的动物。
    internal static readonly IReadOnlyDictionary<string, string[]> WildlifeFood = new Dictionary<string, string[]> {
        ["狐狸"] = ["鸡蛋", "鸭蛋"],
        ["狼"] = ["鲤鱼", "三文鱼"],
        ["兔子"] = ["胡萝卜", "青草"],
        ["洞鼠"] = ["小麦", "蘑菇"],
        ["螃蟹"] = ["海藻", "蛤蜊"]
    };
}
