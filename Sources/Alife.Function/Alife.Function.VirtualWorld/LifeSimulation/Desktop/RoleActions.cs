using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.LifeSimulation;

namespace Alife.Function.VirtualWorld;

internal sealed record RoleActions(Dictionary<string, int> Stock, string[] Supplies, List<RoleTarget> Targets);
internal sealed record RoleTarget(string Id, long Revision, string Name, string Icon, List<EntityProfile.Action> Actions, Recipe[]? Recipes);

public sealed partial class WorldPlatform
{
    internal RoleActions? GetRoleActions(string actor, IReadOnlyList<WorldDrop> drops)
    {
        if (ActiveService(actor) == null) return null;
        SimulationWorld simulation = SimulationWorld.Instance;
        Dictionary<string, int> stock = simulation.MenuStock(actor);
        HashSet<string> available = simulation.AvailableItems(stock);
        List<RoleTarget> targets = [];
        foreach (WorldDrop drop in drops)
        {
            RoleTarget? target = simulation.RoleTarget(actor, drop, drops, available);
            if (target != null) targets.Add(target);
        }
        return new(stock, stock.Keys.Where(simulation.CanConsume).ToArray(), targets);
    }

    internal async Task<string> PerformRoleActionAsync(string actor, string scene, string? id, long revision, string? item)
    {
        LifeSimulationService service = ActiveService(actor) ?? throw new InvalidOperationException("请先激活角色并启用虚拟世界。");
        if (scene != Scene || GetCharacter(actor).WorldId != scene) throw new InvalidOperationException("角色已离开这个世界。");
        SimulationWorld simulation = SimulationWorld.Instance;
        Dictionary<string, int> stock = simulation.MenuStock(actor);
        if (id == null)
        {
            if (item == null || stock.ContainsKey(item) == false || simulation.CanConsume(item) == false)
                throw new InvalidOperationException("背包中没有这份补给。");
            service.Consume(item);
            return $"已使用{item}。";
        }
        IReadOnlyList<WorldDrop> drops = Drops;
        WorldDrop drop = drops.FirstOrDefault(d => d.Id == id && d.WorldId == scene && d.Revision == revision)
            ?? throw new InvalidOperationException("物品已变化，请重新选择。");
        RoleTarget? target = simulation.RoleTarget(actor, drop, drops, simulation.AvailableItems(stock));
        EntityProfile.Action? action = target?.Actions.FirstOrDefault(a => a.Item == item);
        if (item != null && target?.Recipes?.FirstOrDefault(r => r.Materials.Contains(item)) is Recipe recipe)
        {
            if (stock.GetValueOrDefault(item) < recipe.Quantity || recipe.Extra != null && stock.ContainsKey(recipe.Extra) == false)
                throw new InvalidOperationException("背包材料不足。");
            action = new("制作" + recipe.Product, item, false);
        }
        if (action == null) throw new InvalidOperationException("当前无法执行这项操作。");
        try
        {
            await service.PerformAsync(drop, action);
            return $"{actor} · {action.Label}";
        }
        catch (OperationCanceledException) { return "动作已取消。"; }
    }

    LifeSimulationService? ActiveService(string actor) =>
        activities.GetChatActivity(RequireCharacter(actor))?.Container.Instances.OfType<LifeSimulationService>()
            .FirstOrDefault(service => service.IsAwaked);
}
