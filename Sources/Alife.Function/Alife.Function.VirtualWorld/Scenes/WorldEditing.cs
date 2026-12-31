using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Alife.Foundation;

namespace Alife.Function.VirtualWorld;

public sealed record WorldEdit(WorldDrop Expected, string? Data = null, int QuantityDelta = 0,
    string? Name = null, (double X, double Y)? Position = null);
public sealed record WorldEntityChange(WorldDrop? Before, WorldDrop? After);

public sealed partial class WorldPlatform
{
    public event Action<IReadOnlyList<WorldEntityChange>>? EntitiesChanged;

    // 同一世界的编辑一起提交。数量减至零即移除，新增物品放在第一个实体附近。
    public bool TryEditWorld(WorldEdit[] edits, params WorldSpawn[] additions)
    {
        if (edits.Length == 0) throw new ArgumentException("请指定要编辑的实体。", nameof(edits));
        WorldEntityChange[] changes;
        lock (gate)
        {
            if (TrySaveEdits(state, edits, additions, out changes) == false) return false;
        }
        NotifyEntities(changes);
        return true;
    }

    bool TrySaveEdits(WorldState snapshot, WorldEdit[] edits, WorldSpawn[] additions, out WorldEntityChange[] changes)
    {
        WorldDrop origin = edits[0].Expected;
        ImmutableDictionary<string, WorldDrop> drops = snapshot.Drops;
        changes = new WorldEntityChange[edits.Length + additions.Length];
        for (int i = 0; i < edits.Length; i++)
        {
            WorldEdit edit = edits[i];
            WorldDrop before = edit.Expected;
            if (before.WorldId != origin.WorldId || snapshot.Drops.GetValueOrDefault(before.Id) != before ||
                drops.GetValueOrDefault(before.Id) != before) return false;
            int quantity = checked(before.Quantity + edit.QuantityDelta);
            if (quantity < 0) return false;
            string name = edit.Name ?? before.Name;
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            (double x, double y) = edit.Position ?? (before.X, before.Y);
            if (edit.Position.HasValue) ValidatePosition(x, y);
            WorldDrop? after = quantity == 0 ? null : before with {
                Name = name, Quantity = quantity, Data = edit.Data ?? before.Data,
                X = x, Y = y, Revision = checked(before.Revision + 1)
            };
            drops = after == null ? drops.Remove(before.Id) : drops.SetItem(before.Id, after);
            changes[i] = new(before, after);
        }
        // 拆除住宅后，上一轮模拟留下的实体快照应当像拾取后的快照一样失效。
        RequireWorld(origin.WorldId);
        if (additions.Length > 0)
        {
            (double X, double Y)[] positions = FreePositions(origin, drops.Values).Take(additions.Length).ToArray();
            if (positions.Length < additions.Length) return false;
            for (int i = 0; i < additions.Length; i++)
            {
                WorldDrop drop = CreateDrop(origin.WorldId, additions[i], positions[i].X, positions[i].Y, "");
                drops = drops.Add(drop.Id, drop);
                changes[edits.Length + i] = new(null, drop);
            }
        }
        Save(snapshot with { Drops = drops });
        return true;
    }

    void NotifyEntities(WorldEntityChange[] changes)
    {
        AlifeUtility.SafeInvoke(() => EntitiesChanged?.Invoke(changes));
        Notify();
    }
}
