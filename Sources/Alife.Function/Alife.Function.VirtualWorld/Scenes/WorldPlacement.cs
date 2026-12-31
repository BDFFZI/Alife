using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.Linq;

namespace Alife.Function.VirtualWorld;

public sealed record WorldSpawn(string Name, int Quantity);

public sealed record WorldDrop(string Id, string WorldId, string Name, int Quantity, double X, double Y,
    string Data = "", long Revision = 0);

public sealed partial class WorldPlatform
{
    public IReadOnlyList<WorldDrop> Drops
    {
        get { lock (gate) return state.Drops.Values.ToArray(); }
    }

    public IDisposable RegisterPlacement(string itemName, Func<string, InventoryInstance?, string> createData,
        int width = 52, int height = 52) => Register(placements, itemName, new Placement(createData, new(width, height)));

    public IDisposable RegisterPickup(string entityName, Func<WorldDrop, string> packData, string? requiredItem = null) =>
        Register(pickups, entityName, new Pickup(packData, requiredItem));

    public WorldDrop Spawn(string worldId, WorldSpawn item, double x, double y, string data = "")
    {
        WorldDrop drop = CreateDrop(worldId, item, x, y, data);
        lock (gate)
        {
            RequireWorld(worldId);
            Save(state with { Drops = state.Drops.Add(drop.Id, drop) });
        }
        NotifyEntities([new(null, drop)]);
        return drop;
    }

    public WorldDrop Place(string name, WorldItem item, double x, double y, string? instanceId = null) =>
        Place(name, item, x, y, instanceId, null);

    internal WorldDrop Place(string name, WorldItem item, double x, double y, string? instanceId, string? viewedScene)
    {
        ValidatePosition(x, y);
        WorldDrop drop;
        lock (gate)
        {
            WorldCharacter person = GetCharacter(name);
            if (viewedScene == null) RequireNear(name, person.WorldId, x, y);
            else
            {
                RequireScene(viewedScene);
                if (instanceId == null && person.StackCount(item.Name) < 1)
                    throw new InvalidOperationException("背包中的物品已变化。");
            }
            if (item.Quantity != 1 || placements.TryGetValue(item.Name, out Placement? place) == false)
                throw new InvalidOperationException("请选择一件可放置的物品。");
            WorldCharacter next = person.Take(item, instanceId, out InventoryInstance? carried);
            string data = place.CreateData(name, carried);
            drop = CreateDrop(viewedScene ?? person.WorldId, new(item.Name, 1), x, y, data);
            if (carried != null) drop = drop with { Id = carried.Id, Revision = checked(carried.Revision + 1) };
            Save(state.WithCharacter(name, next) with { Drops = state.Drops.Add(drop.Id, drop) });
        }
        NotifyEntities([new(null, drop)]);
        return drop;
    }

    public void PickUp(string name, string id) =>
        PickUp(name, id, drop => RequireNear(name, drop.WorldId, drop.X, drop.Y));

    internal void PickUp(string name, string id, long viewedRevision) =>
        PickUp(name, id, drop => {
            RequireScene(drop.WorldId);
            if (drop.Revision != viewedRevision) throw new InvalidOperationException("物品状态已变化，请重新拖动。");
        });

    void PickUp(string name, string id, Action<WorldDrop> verify)
    {
        WorldDrop? drop;
        lock (gate)
        {
            if (state.Drops.TryGetValue(id, out drop) == false)
                throw new InvalidOperationException("物品已被拾取。");
            verify(drop);
            if (pickups.TryGetValue(drop.Name, out Pickup? pickup) == false)
                throw new InvalidOperationException("该对象没有注册收取方式。");
            WorldCharacter person = GetCharacter(name);
            if (pickup.RequiredItem != null && person.StackCount(pickup.RequiredItem) == 0)
                throw new InvalidOperationException($"缺少{pickup.RequiredItem}。");
            string data = pickup.PackData(drop);
            if (data.Length != 0 && drop.Quantity != 1) throw new InvalidOperationException("有状态的物品必须单独收取。");
            InventoryInstance? carried = data.Length == 0 ? null : new(drop.Id, drop.Name, data, drop.Revision);
            Save(state.WithInventory(name, person.Receive(new(drop.Name, drop.Quantity), carried)) with { Drops = state.Drops.Remove(id) });
        }
        NotifyEntities([new(drop, null)]);
    }

    public WorldDrop UpdateDrop(string name, WorldDrop expected, string data, WorldItem[] costs, WorldItem[] products,
        string? itemName = null, WorldSpawn[]? spawnedItems = null, string? requiredItem = null) =>
        UpdateDrop(name, expected, data, null, costs, products, itemName, spawnedItems, requiredItem);

    internal WorldDrop UpdateDrop(string name, WorldDrop expected, string data, Func<WorldNeeds, WorldNeeds>? updateNeeds,
        WorldItem[] costs, WorldItem[] products,
        string? itemName = null, WorldSpawn[]? spawnedItems = null, string? requiredItem = null)
    {
        WorldEntityChange[] changes;
        WorldNeeds before, after;
        lock (gate)
        {
            RequireCurrent(expected);
            RequireNear(name, expected.WorldId, expected.X, expected.Y);
            WorldCharacter person = GetCharacter(name);
            if (requiredItem != null && person.StackCount(requiredItem) == 0)
                throw new InvalidOperationException($"缺少{requiredItem}。");
            before = person.Needs;
            WorldCharacter next = person.Exchange(costs, products);
            if (updateNeeds != null) next = next with { Needs = updateNeeds(before) };
            after = next.Needs;
            if (TrySaveEdits(state.WithInventory(name, next),
                [new(expected, data, Name: itemName)], spawnedItems ?? [], out changes) == false)
                throw new InvalidOperationException("桌面没有放置产物的空位。");
        }
        NotifyNeedsChanged(name, before, after);
        NotifyEntities(changes);
        return changes[0].After!;
    }

    public WorldDrop UpdateDrop(WorldDrop expected, string data, WorldSpawn[] spawnedItems, string? itemName = null)
    {
        WorldEntityChange[] changes;
        lock (gate)
        {
            RequireCurrent(expected);
            // 自动推进时保留原状态，腾出空间后下一次结算仍可产出。
            if (TrySaveEdits(state, [new(expected, data, Name: itemName)], spawnedItems, out changes) == false) return expected;
        }
        NotifyEntities(changes);
        return changes[0].After!;
    }

    public WorldDrop MoveDrop(WorldDrop expected, double x, double y)
    {
        ValidatePosition(x, y);
        WorldDrop next = expected with { X = x, Y = y, Revision = checked(expected.Revision + 1) };
        lock (gate)
        {
            RequireCurrent(expected);
            Save(state with { Drops = state.Drops.SetItem(next.Id, next) });
        }
        NotifyEntities([new(expected, next)]);
        return next;
    }

    internal Size? PlacementSize(string name)
    {
        lock (gate) return placements.GetValueOrDefault(name)?.Size;
    }

    internal bool CanPickUp(WorldDrop drop)
    {
        lock (gate) return pickups.ContainsKey(drop.Name);
    }

    sealed partial record WorldState
    {
        public ImmutableDictionary<string, WorldDrop> Drops { get; init; } = ImmutableDictionary<string, WorldDrop>.Empty;
    }

    sealed record Pickup(Func<WorldDrop, string> PackData, string? RequiredItem);
    sealed record Placement(Func<string, InventoryInstance?, string> CreateData, Size Size);
    readonly Dictionary<string, Placement> placements = new();
    readonly Dictionary<string, Pickup> pickups = new();

    static WorldDrop CreateDrop(string worldId, WorldSpawn item, double x, double y, string data)
    {
        if (string.IsNullOrWhiteSpace(item.Name) || item.Quantity <= 0)
            throw new InvalidOperationException("实体名称和数量无效。");
        ValidatePosition(x, y);
        return new(Guid.NewGuid().ToString("N"), worldId, item.Name, item.Quantity, x, y, data);
    }

    IEnumerable<(double X, double Y)> FreePositions(WorldDrop source, IEnumerable<WorldDrop> drops)
    {
        // 在逻辑像素中预留独立的点击区域，屏幕边缘的对象按向内收拢后的中心计算。
        const int spacing = 72;
        const int margin = spacing / 2;
        Size screen = application.GetScreenSize();
        float scale = application.GetDpiScale();
        int width = (int)(screen.Width / scale), height = (int)(screen.Height / scale);
        if (width < spacing || height < spacing) yield break;
        Point Center(double x, double y) => new(
            Math.Clamp((int)Math.Round(x * width), margin, width - margin),
            Math.Clamp((int)Math.Round(y * height), margin, height - margin));

        List<Point> occupied = drops.Where(d => d.WorldId == source.WorldId).Select(d => Center(d.X, d.Y))
            .Concat(GetObjects(source.WorldId).Select(o => Center(o.X, o.Y))).ToList();
        Point origin = Center(source.X, source.Y);
        IEnumerable<Point> candidates =
            from column in Enumerable.Range(0, width / margin - 1)
            from row in Enumerable.Range(0, height / margin - 1)
            let x = (column + 1) * margin
            let y = (row + 1) * margin
            orderby (x - origin.X) * (x - origin.X) + (y - origin.Y) * (y - origin.Y)
            select new Point(x, y);
        foreach (Point point in candidates)
        {
            if (occupied.Any(p => Math.Abs(point.X - p.X) < spacing && Math.Abs(point.Y - p.Y) < spacing)) continue;
            occupied.Add(point);
            yield return ((double)point.X / width, (double)point.Y / height);
        }
    }

    void RequireCurrent(WorldDrop expected)
    {
        if (state.Drops.GetValueOrDefault(expected.Id) != expected)
            throw new InvalidOperationException("物品状态已变化，请重新查看。");
    }

    static void ValidatePosition(double x, double y)
    {
        if (x is >= 0 and <= 1 && y is >= 0 and <= 1) return;
        throw new InvalidOperationException("坐标须在 0 到 1 之间。");
    }
}
