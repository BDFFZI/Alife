using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    internal RoleTarget? RoleTarget(string actor, WorldDrop drop, IReadOnlyList<WorldDrop> drops, HashSet<string> available)
    {
        if (drop.Quantity != 1 || interactions.ContainsKey(drop.Name) == false || Desktop.HasMenu(drop, drops) == false) return null;
        EntityProfile profile = new() { Available = available };
        Recipe[]? recipes = null;
        if (RestAt(drop) is RestView rest)
        {
            if (rest.Actor != null && rest.Actor != actor) return null;
            if (rest.Actor == null)
                profile.Offer(rest.Action, perform: role => role.UseFurnitureAsync(drop.Id, rest.Activity));
            else profile.Offer("起身", perform: role => role.GetUp());
        }
        else if (InteractionRules.Recipes.Contains(drop.Name))
        {
            if (drop.Data.Length == 0) recipes = InteractionRules.Recipes[drop.Name].ToArray();
            else if (IsReady(drop)) profile.Offer("收取成品");
        }
        else Status(drop, drops, profile);
        if (profile.Actions.Count == 0 && recipes == null) return null;
        return new(drop.Id, drop.Revision, drop.Name, platform.GetIcon(drop.Name), profile.Actions, recipes);
    }
}

public sealed partial class LifeSimulationService
{
    internal async Task PerformAsync(WorldDrop drop, EntityProfile.Action action)
    {
        if (action.Perform == null) await ActAsync(drop.Id, action.Item, current => current == drop);
        else
        {
            await action.Perform(this);
            if (action.Item is "斧头" or "矿镐")
                interactor.Poke($"你正在{action.Label}{drop.Name}，完成后会收到通知。");
        }
    }
}
