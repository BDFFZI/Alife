using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed class EntityProfile
{
    public sealed record Stat(string Label, int Value, int Max = 100);
    public sealed record Detail(string Label, string Value);
    public sealed record Action(string Label, string? Item, bool Confirm,
        [property: JsonIgnore] Func<LifeSimulationService, Task>? Perform = null);
    public sealed record PlayerAction(string Key, string Label, string Icon, [property: JsonIgnore] System.Action Perform);

    public string Category { get; init; } = "";
    public List<Stat> Stats { get; } = [];
    public List<Detail> Details { get; } = [];
    public long Revision { get; init; }
    public List<PlayerAction>? PlayerActions { get; init; }
    internal List<Action> Actions { get; } = [];
    internal HashSet<string> Available { get; init; } = [];
    public Dictionary<string, string> Icons { get; } = [];

    internal void Offer(string label, string? item = null, bool confirm = false, Func<LifeSimulationService, Task>? perform = null)
    {
        if (PlayerActions == null && (item == null || Available.Contains(item))) Actions.Add(new(label, item, confirm, perform));
    }

    internal void AddEffects(string label, WorldNeeds change)
    {
        string effects = Effects(change);
        if (effects.Length > 0) Details.Add(new(label, effects));
    }

    internal static string Effects(WorldNeeds change)
    {
        List<string> effects = [];
        Add("饱食", change.Satiety);
        Add("水分", change.Hydration);
        Add("清洁", change.Cleanliness);
        Add("精力", change.Energy);
        return string.Join(" · ", effects);

        void Add(string name, int amount)
        {
            if (amount != 0) effects.Add($"{name} {amount:+0;-0}");
        }
    }
}

internal sealed partial class SimulationWorld
{
    internal Dictionary<string, int> MenuStock(string actor)
    {
        WorldCharacter person = platform.GetCharacter(actor);
        Dictionary<string, int> stock = [];
        foreach (string name in person.Inventory.Keys)
        {
            if (Owns(name) == false) continue;
            int count = person.StackCount(name);
            if (count > 0) stock.Add(name, count);
        }
        return stock;
    }

    internal HashSet<string> AvailableItems(Dictionary<string, int> stock) =>
        stock.Keys.Where(name => CanUse(name) || CanConsume(name)).ToHashSet();

    internal EntityProfile CreateProfile(WorldDrop drop)
    {
        EntityProfile profile = new() {
            Category = string.Join(" · ", platform.GetItemInfo(drop.Name).Tags.Take(2)),
            Revision = drop.Revision, PlayerActions = []
        };
        if (items[drop.Name].Restores is WorldNeeds restores) profile.AddEffects("每份", restores);
        foreach (Recipe recipe in InteractionRules.Recipes[drop.Name])
            profile.Icons[recipe.Product] = ItemIcon(recipe.Product);
        return profile;
    }

    void SavePlayerCare(WorldDrop drop, object state)
    {
        if (platform.TryEditWorld([new(drop, JsonSerializer.Serialize(state))]) == false)
            throw new InvalidOperationException("实体状态已变化，请重试。");
    }
}
