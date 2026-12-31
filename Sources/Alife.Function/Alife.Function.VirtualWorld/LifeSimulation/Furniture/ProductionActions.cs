using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Linq;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("查合成和烹饪配方。输入成品名按制作顺序列出缺少的中间材料及配方。也可按材料或设备名查用途。")]
    public void FindRecipe(string itemName)
    {
        WorldPlatform platform = WorldPlatform.Current;
        WorldCharacter person = platform.GetCharacter(Character.Name);
        string[] results = SimulationWorld.FindRecipes(itemName, person)
            .Select(recipe => {
                string devices = string.Join("、", platform.Drops
                    .Where(drop => drop.WorldId == person.WorldId && drop.Name == recipe.Station)
                    .Select(drop => WorldPlatform.ShortId(drop.Id) + (drop.Data.Length == 0 ? "" : "占用")));
                string stock = string.Join("、", recipe.Materials.Append(recipe.Extra).OfType<string>()
                    .Where(name => person.StackCount(name) > 0).Select(name => $"{name}×{person.StackCount(name)}"));
                string input = recipe.Materials.FirstOrDefault(name => person.StackCount(name) > 0) ?? recipe.Materials[0];
                string command = IsKitchen(recipe.Station) ? nameof(Cook) : nameof(Craft);
                return $"{recipe.Station}({(devices.Length == 0 ? "未摆放" : devices)}) {recipe.Describe()}，持有{(stock.Length == 0 ? "无" : stock)}，{command} {input}";
            }).ToArray();
        interactor.Poke(results.Length == 0 ? "无此配方，请核对全名。" : string.Join("\n", results));
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用加工设备制作物品，传 FindRecipe 返回的主料名。井水传水桶，锯木传手锯。")]
    public Task Craft(string entityId, string itemName) =>
        StartProductionAsync(entityId, itemName, false);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在厨房设备烹饪料理，传 FindRecipe 返回的主料名，自动消耗辅料。")]
    public Task Cook(string entityId, string itemName) =>
        StartProductionAsync(entityId, itemName, true);

    [XmlFunction(FunctionMode.OneShot)]
    [Description("收取加工或烹饪完成的成品，开工后请等完成通知。")]
    public Task CollectProduct(string entityId) =>
        ActAsync(entityId, null, drop => InteractionRules.Recipes.Contains(drop.Name) && SimulationWorld.IsReady(drop));

    static bool IsKitchen(string name) => WorldPlatform.Current.MatchesTag(name, "厨房");

    Task StartProductionAsync(string id, string item, bool cooking) =>
        ActAsync(id, item, drop => drop.Data.Length == 0 && IsKitchen(drop.Name) == cooking && InteractionRules.Recipes.Contains(drop.Name));
}
