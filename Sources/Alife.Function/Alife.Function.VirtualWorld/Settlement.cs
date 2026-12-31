using System;
using System.Collections.Immutable;
using System.Text.Json;

namespace Alife.Function.VirtualWorld;

public sealed partial class WorldPlatform
{
    // 由经营插件在结算时调用，操作号由持久化的生产批次决定，不能由角色生成。
    public void Produce(string name, string operationId, WorldItem[] costs, WorldItem[] products, WorldNeeds? delta = null)
    {
        if (string.IsNullOrWhiteSpace(operationId) || costs.Length + products.Length == 0)
            throw new InvalidOperationException("结算需要批次号和物品明细。");
        string receipt = delta == null
            ? JsonSerializer.Serialize(new { name, costs, products })
            : JsonSerializer.Serialize(new { name, costs, products, delta });
        WorldNeeds before;
        WorldNeeds after;
        lock (gate)
        {
            if (state.Receipts.TryGetValue(operationId, out string? existing))
            {
                if (existing != receipt) throw new InvalidOperationException("该批次已经按其他明细结算。");
                return;
            }
            WorldCharacter person = GetCharacter(name).Exchange(costs, products);
            before = person.Needs;
            after = delta == null ? before : before.Add(delta);
            Save(state.WithInventory(name, person with { Needs = after }) with {
                Receipts = state.Receipts.Add(operationId, receipt)
            });
        }
        NotifyCharacter(name, before, after);
    }

    sealed partial record WorldState
    {
        public ImmutableDictionary<string, string> Receipts { get; init; } = ImmutableDictionary<string, string>.Empty;
    }
}
