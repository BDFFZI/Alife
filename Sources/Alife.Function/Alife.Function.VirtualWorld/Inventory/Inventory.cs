using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Alife.Function.VirtualWorld;

public sealed record WorldItemInfo(string Icon, ImmutableArray<string> Tags);

public sealed record WorldItem(string Name, int Quantity)
{
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name != Name.Trim() || Quantity <= 0)
            throw new InvalidOperationException("物品名不能为空或带首尾空格，数量必须为正整数。");
    }

    public override string ToString() => $"{Name} × {Quantity}";
}

public sealed record InventoryInstance(string Id, string Name, string Data, long Revision = 0);

internal sealed record InventorySlot(string Name, int Quantity, string? Id);

public sealed partial record WorldCharacter
{
    public ImmutableDictionary<string, int> Inventory { get; init; } = ImmutableDictionary<string, int>.Empty;
    public ImmutableDictionary<string, InventoryInstance> Instances { get; init; } = ImmutableDictionary<string, InventoryInstance>.Empty;

    public int StackCount(string name) => Inventory.GetValueOrDefault(name) -
        Instances.Values.Count(d => d.Name == name);

    internal IEnumerable<InventorySlot> GetSlots()
    {
        ILookup<string, InventoryInstance> instances = Instances.Values.ToLookup(item => item.Name);
        foreach (string name in Inventory.Keys.Order())
        {
            int stack = Inventory[name] - instances[name].Count();
            if (stack > 0) yield return new(name, stack, null);
            foreach (InventoryInstance item in instances[name]) yield return new(name, 1, item.Id);
        }
    }

    internal WorldCharacter Take(WorldItem item, string? instanceId, out InventoryInstance? carried)
    {
        carried = instanceId == null ? null : Instances.GetValueOrDefault(instanceId);
        if (instanceId != null && (carried?.Name != item.Name || item.Quantity != 1))
            throw new InvalidOperationException("背包中没有该物品实例。");
        if (instanceId == null && item.Quantity == 1 && StackCount(item.Name) == 0)
        {
            InventoryInstance[] matches = Instances.Values.Where(d => d.Name == item.Name).Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("请指定要使用的物品实例 ID。");
            carried = matches.FirstOrDefault();
        }
        WorldCharacter source = carried == null ? this : this with { Instances = Instances.Remove(carried.Id) };
        return source.Exchange([item], []);
    }

    internal WorldCharacter Receive(WorldItem item, InventoryInstance? carried)
    {
        WorldCharacter result = Exchange([], [item]);
        return carried == null ? result : result with { Instances = Instances.Add(carried.Id, carried) };
    }

    internal WorldCharacter Exchange(IEnumerable<WorldItem> costs, IEnumerable<WorldItem> products)
    {
        ImmutableDictionary<string, int> items = Inventory;
        foreach (WorldItem cost in costs)
        {
            cost.Validate();
            int left = items.GetValueOrDefault(cost.Name) - cost.Quantity;
            if (left < Instances.Values.Count(d => d.Name == cost.Name))
                throw new InvalidOperationException($"背包中的「{cost.Name}」不足。");
            items = left == 0 ? items.Remove(cost.Name) : items.SetItem(cost.Name, left);
        }
        foreach (WorldItem product in products)
        {
            product.Validate();
            int count = items.GetValueOrDefault(product.Name);
            if (count > int.MaxValue - product.Quantity)
                throw new InvalidOperationException($"「{product.Name}」数量超出上限。");
            items = items.SetItem(product.Name, count + product.Quantity);
        }
        return this with { Inventory = items };
    }
}

public sealed partial class WorldPlatform
{
    public const string Currency = "金币";

    public IReadOnlyList<string> ItemNames
    {
        get
        {
            lock (gate) return state.Items.Union(definitions.Keys).Add(Currency).Order().ToArray();
        }
    }

    public void Give(string sender, string recipient, WorldItem item, string? instanceId = null)
    {
        if (sender == recipient) throw new InvalidOperationException("不能给自己送礼。");
        lock (gate)
        {
            WorldCharacter from = GetCharacter(sender).Take(item, instanceId, out InventoryInstance? carried);
            WorldCharacter to = GetCharacter(recipient).Receive(item, carried);
            Save(state.WithCharacter(sender, from).WithCharacter(recipient, to));
        }
        Notify();
    }

    public IDisposable RegisterIcon(string name, string icon) => RegisterItem(name, icon);

    public IDisposable RegisterItem(string name, string icon, params string[] tags)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(icon);
        return Register(definitions, name, new WorldItemInfo(icon, NormalizeTags(tags)));
    }

    public WorldItemInfo GetItemInfo(string name)
    {
        lock (gate) return definitions.GetValueOrDefault(name, name == Currency ? Coins : Unknown);
    }

    public string GetIcon(string name) => GetItemInfo(name).Icon;

    public bool MatchesTag(string name, string tag) => string.IsNullOrWhiteSpace(tag)
        || GetItemInfo(name).Tags.Contains(tag.Trim(), StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> FindItems(string tag) => ItemNames.Where(name => MatchesTag(name, tag));

    internal IEnumerable<string> TagsFor(IEnumerable<string> names) =>
        names.SelectMany(name => GetItemInfo(name).Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order();

    internal string DescribeMatches(string tag, string matches, IEnumerable<string>? localNames = null)
    {
        tag = tag.Trim();
        if (tag.Length == 0) return matches.Length == 0 ? "空" : matches;
        if (matches.Length > 0) return $"[{tag}] {matches}";
        if (localNames != null && FindItems(tag).Any()) return $"标签“{tag}”没有匹配物品";
        string available = string.Join("、", TagsFor(localNames ?? ItemNames).DefaultIfEmpty("无"));
        return $"标签“{tag}”不存在。可用标签：{available}" + (localNames == null ? "" : "。省略 tag 查看全部");
    }

    internal string TagLabel(string name)
    {
        ImmutableArray<string> tags = GetItemInfo(name).Tags;
        return tags.IsEmpty ? "" : $" [{string.Join("、", tags)}]";
    }

    internal void Grant(string name, WorldItem item)
    {
        lock (gate) Save(state.WithInventory(name, GetCharacter(name).Exchange([], [item])));
        Notify();
    }

    internal void SetItemQuantity(string name, string item, int expected, int quantity, string? instanceId)
    {
        lock (gate)
        {
            WorldCharacter person = GetCharacter(name);
            int count = instanceId == null ? person.StackCount(item) : 1;
            if (count != expected) throw new InvalidOperationException("物品数量已变化，请重新编辑。");
            if (quantity < 0 || instanceId != null && quantity != 0) throw new InvalidOperationException("物品数量无效。");
            if (quantity == count) return;
            WorldCharacter next = quantity < count
                ? person.Take(new(item, count - quantity), instanceId, out _)
                : person.Exchange([], [new(item, quantity - count)]);
            Save(state.WithInventory(name, next));
        }
        Notify();
    }

    sealed partial record WorldState
    {
        public ImmutableHashSet<string> Items { get; init; } = [];

        public WorldState WithInventory(string name, WorldCharacter person) =>
            WithCharacter(name, person) with { Items = Items.Union(person.Inventory.Keys) };
    }

    static readonly WorldItemInfo Coins = new("🪙", ["货币"]);
    static readonly WorldItemInfo Unknown = new("📦", []);
    readonly Dictionary<string, WorldItemInfo> definitions = new();

    static ImmutableArray<string> NormalizeTags(IEnumerable<string> tags) =>
        [.. tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
}
