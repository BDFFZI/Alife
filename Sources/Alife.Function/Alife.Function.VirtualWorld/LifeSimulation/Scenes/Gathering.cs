using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record ResourceState(int Progress = 0);

internal sealed record ResourceNode(string Tool, string[] Products, string Remains, string Icon, string Hint, int Work, Harvest? Harvest = null)
{
    internal (ResourceState State, bool Finished) Extract(ResourceState state, string? tool)
    {
        if (tool != Tool) throw new InvalidOperationException(Hint);
        if (state.Progress >= Work) throw new InvalidOperationException("资源已经开采完毕。");
        ResourceState next = state with { Progress = state.Progress + 1 };
        return (next, next.Progress == Work);
    }
}

internal sealed partial class SimulationWorld
{
    readonly Dictionary<string, ResourceNode> nodes = new();

    internal void RegisterNode(string name, ResourceNode node, params string[] tags)
    {
        nodes.Add(name, node);
        RegisterItem(name, new(GetIcon(node.Icon), Width: 76, Height: 60, InitialData: JsonSerializer.Serialize(new ResourceState())), ["资源点", .. tags]);
        if (node.Harvest is Harvest harvest)
            RegisterWork(name, new("开采", node.Tool, harvest.Seconds, new(nameof(LifeSimulationService.MineOre), .44f),
                "stone", drop => ReadState(drop).Progress * harvest.Seconds / node.Work, Finish), Interact, Describe);
        else
            RegisterInteraction(name, "资源挖掘", (actor, drop, tool) => Task.FromResult(Interact(actor, drop, tool)),
                (drop, _, profile) => new(Describe(drop, profile)),
                (actor, drop, _) => Task.FromResult(Finish(actor, drop, 1)));

        string Describe(WorldDrop drop, EntityProfile? profile)
        {
            int progress = ReadState(drop).Progress * 100 / node.Work;
            if (profile != null)
            {
                string action = node.Tool == Shovel ? "挖掘" : "开采";
                if (progress > 0) profile.Details.Add(new(action, $"{progress}%"));
                profile.Details.Add(new("工具", node.Tool));
                profile.Details.Add(new("产物", string.Join("、", node.Products)));
                profile.Offer(action, node.Tool, perform: node.Tool == Shovel
                    ? role => role.Dig(drop.Id, role.DestroyCancellationToken)
                    : role => role.MineOre(drop.Id, role.DestroyCancellationToken));
            }
            return progress == 0 ? node.Hint : $"{node.Hint} · {progress}%";
        }

        string Interact(string actor, WorldDrop drop, string? item)
        {
            (ResourceState next, bool finished) = node.Extract(ReadState(drop), item);
            if (finished) return Finish(actor, drop, 0);
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(next), [], [], requiredItem: node.Tool);
            Play(drop, "mine", sound: item == "矿镐" ? "stone" : "soil");
            return $"开采进度 {next.Progress * 100 / node.Work}%。";
        }

        string Finish(string actor, WorldDrop drop, int energy)
        {
            string product = node.Products[Random.Shared.Next(node.Products.Length)];
            int quantity = node.Harvest?.Roll() ?? Random.Shared.Next(1, 4);
            platform.UpdateDrop(actor, drop, "", InteractionRules.HeavyWorkCost(energy), [], [], node.Remains,
                spawnedItems: [new(product, quantity)], requiredItem: node.Tool);
            Play(drop, "mine", sound: node.Tool == Shovel ? "soil" : "stone");
            return $"开采完成，地上有{product}×{quantity}。";
        }

        static ResourceState ReadState(WorldDrop drop) => drop.Data.Length == 0 ? new() : JsonSerializer.Deserialize<ResourceState>(drop.Data)!;
    }
}
