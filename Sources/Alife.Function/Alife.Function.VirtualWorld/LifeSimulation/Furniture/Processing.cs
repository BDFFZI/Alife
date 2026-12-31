using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    internal static void ValidateConstructionTrade(IReadOnlyList<WorldItem> costs, IReadOnlyList<WorldItem> products)
    {
        static long Parts(IReadOnlyList<WorldItem> items) => items.Where(i => i.Name is
            "室内墙" or "侧墙" or "门墙" or "窗墙" or "木地板" or "花砖地板" or "地板收边条").Sum(i => (long)i.Quantity);

        if (products.Any(i => i.Name is "烘干木料" or "防腐木料" or "木屋框架") || Parts(products) > Parts(costs))
            throw new InvalidOperationException("建房请用 FindRecipe 查门墙，商店可买原料或用成品墙板、地板等量换。");
    }

    internal static IEnumerable<Recipe> FindRecipes(string name, WorldCharacter person)
    {
        Recipe[] recipes = InteractionRules.Recipes.SelectMany(group => group).ToArray();
        Recipe? product = recipes.FirstOrDefault(recipe => recipe.Produces(name));
        if (product == null) return recipes.Where(recipe => recipe.Uses(name));

        HashSet<string> planned = [];
        List<Recipe> steps = [];
        Plan(product);
        return steps;

        void Plan(Recipe recipe)
        {
            if (planned.Add(recipe.Product) == false) return;
            if (recipe.Materials.All(item => person.StackCount(item) == 0) &&
                recipes.FirstOrDefault(source => recipe.Materials.Contains(source.Product)) is Recipe primary)
                Plan(primary);
            if (recipe.Extra is string extra && person.StackCount(extra) == 0 &&
                recipes.FirstOrDefault(source => source.Product == extra) is Recipe secondary)
                Plan(secondary);
            steps.Add(recipe);
        }
    }

    internal static bool IsReady(WorldDrop drop) =>
        drop.Data.Length != 0 && JsonSerializer.Deserialize<Production>(drop.Data)!.RemainingSeconds == 0;

    internal IEnumerable<Recipe>? RecipesAt(WorldDrop drop) =>
        InteractionRules.Recipes.Contains(drop.Name) == false ? null : drop.Data.Length == 0 ? InteractionRules.Recipes[drop.Name] : [];

    sealed record Production(string Item, int RemainingSeconds, string? Actor, int Seconds = 0, string? Ticket = null, string? Tool = null);

    TaskProgress? ProductionProgress(Production job, WorldDrop drop)
    {
        if (job.Ticket == null) return null;
        string label = job.Tool == "渔网" ? drop.Name + "收网" :
            drop.Name == "烤箱" ? job.Item + "出炉" : "制作" + job.Item;
        return Progress(drop, label, job.Tool, job.Ticket, job.RemainingSeconds, job.Seconds, Volatile.Read(ref lastGrowth));
    }

    void RegisterStation(string station)
    {
        IEnumerable<Recipe> recipes = InteractionRules.Recipes[station];
        string options = string.Join("\n", recipes.Select(recipe => recipe.Describe()));
        RegisterInteraction(station, "加工制作", (actor, drop, item) => Process(actor, drop, item, false), Describe,
            (actor, drop, item) => Process(actor, drop, item, true));

        EntityStatus Describe(WorldDrop drop, IReadOnlyList<WorldDrop> drops, EntityProfile? profile)
        {
            if (drop.Data.Length == 0)
            {
                profile?.Details.Add(new("配方", $"共{recipes.Count()}种"));
                return new(options);
            }
            Production job = JsonSerializer.Deserialize<Production>(drop.Data)!;
            profile?.Details.Add(new("成品", job.Item));
            profile?.Details.Add(new("状态", job.RemainingSeconds == 0 ? "可收取" : $"还需{Duration(job.RemainingSeconds)}"));
            return job.RemainingSeconds == 0
                ? new($"{job.Item}做好了，直接互动收取", ItemIcon(job.Item))
                : new($"{job.Item} · 还需{Duration(job.RemainingSeconds)}", Progress: ProductionProgress(job, drop));
        }

        Task<string> Process(string actor, WorldDrop drop, string? item, bool fromPet)
        {
            if (drop.Data.Length != 0) return CollectProduct(actor, drop);
            if (item == null) return Task.FromResult(options);
            Recipe recipe = recipes.SingleOrDefault(candidate => candidate.Materials.Contains(item))
                ?? throw new InvalidOperationException("请选择配方中的主料。");
            List<WorldItem> costs = [];
            if (recipe.Reusable == false) costs.Add(new(item, recipe.Quantity));
            if (recipe.Extra != null) costs.Add(new(recipe.Extra, 1));
            int seconds = recipe.Seconds;
            StartProduction(actor, drop, recipe.Product, seconds, fromPet, [.. costs], recipe.Reusable ? item : null);
            return Task.FromResult($"开始制作{recipe.Product}，{Duration(seconds)}后可收取。");
        }
    }

    WorldDrop StartProduction(string actor, WorldDrop drop, string product, int seconds, bool fromPet, WorldItem[] costs, string? tool = null)
    {
        if (drop.Quantity != 1) throw new InvalidOperationException("请单独摆放一个物品。");
        Production job = new(product, seconds, actor, seconds, fromPet ? Guid.NewGuid().ToString("N") : null, tool);
        return platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(job), costs, [], requiredItem: tool);
    }

    Task<string> CollectProduct(string actor, WorldDrop drop)
    {
        Production job = JsonSerializer.Deserialize<Production>(drop.Data)!;
        if (job.RemainingSeconds > 0) return Task.FromResult($"距收取约{Duration(job.RemainingSeconds)}");
        WorldItem[] extra = InteractionRules.Recipes[drop.Name].FirstOrDefault(r => r.Product == job.Item)?.Additional ?? [];
        platform.UpdateDrop(actor, drop, "", [], [new(job.Item, 1), .. extra]);
        Play(drop, "harvest", sound: "collect");
        string received = extra.Length == 0 ? job.Item : job.Item + "、" + string.Join("、", extra.Select(i => i.ToString()));
        return Task.FromResult($"已收取{received}，放入背包。");
    }

    void AdvanceProduction(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
    {
        if (drop.Data.Length == 0) return;
        Production job = JsonSerializer.Deserialize<Production>(drop.Data)!;
        if (job.RemainingSeconds == 0) return;
        Production next = job with { RemainingSeconds = Math.Max(0, job.RemainingSeconds - seconds) };
        if (platform.TryEditWorld([new(drop, JsonSerializer.Serialize(next))]) && next.RemainingSeconds == 0)
            NotifyProductionCompleted(drop, job);
    }

    void NotifyProductionCompleted(WorldDrop drop, Production job)
    {
        if (job.Actor == null) return;
        string action = InteractionRules.Recipes.Contains(drop.Name) ? "CollectProduct" : "CollectFish";
        ActivityCompleted?.Invoke(job.Actor, $"{drop.WorldId} {drop.Name}已完成{job.Item}，{action} {WorldPlatform.ShortId(drop.Id)}。");
    }
}
