using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record EntityStatus(string Hint, string? Need = null, TaskProgress? Progress = null);

internal sealed record SimulationItem(string Icon, string Kind = "item", int Width = 40, int Height = 40,
    bool Collectible = false, bool Usable = false,
    WorldNeeds? Restores = null, string InitialData = "", Func<WorldDrop, string>? RenderIcon = null,
    Action<WorldDrop, IReadOnlyList<WorldDrop>, int>? Advance = null,
    Func<WorldDrop, IReadOnlyList<WorldDrop>, EntityProfile?, string>? Describe = null);

internal sealed partial class SimulationWorld
{
    internal bool Owns(string item) => items.ContainsKey(item);
    internal bool CanPack(string item) => items.TryGetValue(item, out SimulationItem? entry) && entry.Collectible == false;
    internal bool IsCollectible(string item) => items.TryGetValue(item, out SimulationItem? entry) && entry.Collectible;
    internal bool CanUse(string item) => usableItems.Contains(item);
    internal bool CanConsume(string item) => items[item].Restores != null;

    // 用已校验的实体快照执行。走近期间物品若被替换，UpdateDrop 会拒绝旧版本。
    internal Task<string> ActAsync(string actor, WorldDrop drop, string? item)
    {
        if (item != null && platform.GetCharacter(actor).StackCount(item) == 0)
            throw new InvalidOperationException($"背包中缺少{item}。");
        return interactions[drop.Name].Run(actor, drop, item);
    }

    internal void Consume(string actor, string item)
    {
        if (items.GetValueOrDefault(item)?.Restores is not WorldNeeds delta)
            throw new InvalidOperationException("该物品不能用于恢复属性。");
        platform.Produce(actor, Guid.NewGuid().ToString("N"), [new(item, 1)], [], delta);
    }

    internal SimulationItem GetItem(string name) => items[name];
    internal string RenderIcon(WorldDrop drop)
    {
        SimulationItem item = items[drop.Name];
        return LocalIcon(item.RenderIcon?.Invoke(drop) ?? item.Icon);
    }

    internal EntityStatus Status(WorldDrop drop, IReadOnlyList<WorldDrop> drops, EntityProfile? profile = null)
    {
        if (interactions.TryGetValue(drop.Name, out Interaction? interaction)) return interaction.Describe(drop, drops, profile);
        if (items[drop.Name].Describe is { } describe) return new(describe(drop, drops, profile));
        return new($"{drop.Name} × {drop.Quantity}");
    }

    string ItemIcon(string item) => LocalIcon(items[item].Icon);

    internal void RegisterItem(string name, SimulationItem item, params string[] tags)
    {
        items.Add(name, item);
        if (item.Usable) usableItems.Add(name);
        if (Array.IndexOf(tags, "照明") >= 0) lights.Add(name);
        registrations.Add(platform.RegisterItem(name, item.Icon, tags));
        if (item.Describe != null)
            registrations.Add(platform.RegisterInteraction(name, null, drop => item.Describe(drop, platform.Drops, null)));
        registrations.Add(platform.RegisterPlacement(name, (_, instance) => instance?.Data ?? item.InitialData, item.Width, item.Height));
        registrations.Add(platform.RegisterPickup(name, drop => InteractionRules.WildlifeFood.ContainsKey(name) ? "" : drop.Data));
    }

    const string Basket = "采集篮";
    const string Shovel = "铲子";
    readonly HashSet<string> usableItems = new(StringComparer.Ordinal);
    readonly Dictionary<string, SimulationItem> items = new(StringComparer.Ordinal);
    sealed record Interaction(Mechanism Binding, Func<string, WorldDrop, string?, Task<string>> Run,
        Func<WorldDrop, IReadOnlyList<WorldDrop>, EntityProfile?, EntityStatus> Describe);
    readonly Dictionary<string, Interaction> interactions = new(StringComparer.Ordinal);

    sealed record ItemDefinition(string Name, string Asset, string[] Tags, int Width = 40, int Height = 40, WorldNeeds? Restores = null);

    void RegisterItems(string path)
    {
        RegisterItem(Basket, new(GetIcon("basket"), Usable: true), "工具", "采集");
        RegisterItem(Shovel, new(GetIcon("trowel"), Usable: true), "工具", "种植");
        RegisterItem("地毯", new(GetIcon("rug"), "rug", 128, 66), "家具", "装饰", "地毯");
        foreach ((string name, string asset, string category) in InteractionRules.Terrain)
            RegisterItem(name, new(GetIcon(asset), "ground", 48, 48, Collectible: true), "地形", "地块", category);
        foreach (ItemDefinition item in JsonSerializer.Deserialize<ItemDefinition[]>(File.ReadAllText(path))!)
        {
            bool furniture = item.Tags.Contains("家具");
            bool station = InteractionRules.Recipes.Contains(item.Name);
            bool panel = item.Tags.Contains("墙壁") || item.Tags.Contains("收边");
            string kind = panel ? "wall" : item.Tags.Contains("台面") ? "surface" : furniture ? "furniture" : "item";
            RegisterItem(item.Name, new(GetIcon(item.Asset), kind, item.Width, item.Height,
                Collectible: !furniture, Restores: item.Restores, Advance: station ? AdvanceProduction : null), item.Tags);
            if (station) RegisterStation(item.Name);
            if (item.Tags.Contains("休息")) RegisterActivity(item.Name, item.Tags.Contains("睡眠") ? InteractionRules.Sleep : InteractionRules.Sit);
            if (InteractionRules.Washing.TryGetValue(item.Name, out FurnitureActivity? washing)) RegisterActivity(item.Name, washing);
        }
    }

    void RegisterInteraction(string name, string mechanism, Func<string, WorldDrop, string?, Task<string>> interact,
        Func<WorldDrop, EntityProfile?, string> describe, [CallerMemberName] string source = "")
        => RegisterInteraction(name, mechanism, interact, (drop, _, profile) => new(describe(drop, profile)), source: source);

    void RegisterInteraction(string name, string mechanism, Func<string, WorldDrop, string?, Task<string>> interact,
        Func<WorldDrop, IReadOnlyList<WorldDrop>, EntityProfile?, EntityStatus> describe,
        Func<string, WorldDrop, string?, Task<string>>? fromPet = null, [CallerMemberName] string source = "")
    {
        interactions.Add(name, new(new(mechanism, source), fromPet ?? interact, describe));
        registrations.Add(platform.RegisterInteraction(name, interact, drop => describe(drop, platform.Drops, null).Hint));
    }
}
