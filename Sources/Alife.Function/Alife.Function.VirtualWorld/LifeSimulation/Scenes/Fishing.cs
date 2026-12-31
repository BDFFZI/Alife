using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    internal void RegisterFishing()
    {
        RegisterItem("鱼竿", new(GetIcon("fishing-rod"), Width: 64, Height: 64, Usable: true), "钓鱼", "工具");
        RegisterItem("渔网", new(GetIcon("net"), Width: 56, Height: 56, Usable: true), "钓鱼", "工具");
        RegisterItem("鱼塘", new(GetIcon("pond"), Width: 142, Height: 114, Advance: WaitForCatch), "钓鱼", "庭院");
        RegisterItem("海钓浮漂", new(GetIcon("float"), Advance: WaitForCatch), "钓鱼", "海岸");
        foreach (FishingSpot spot in InteractionRules.FishingSpots)
        {
            activities.Add(spot.Name, InteractionRules.Fishing);
            RegisterInteraction(spot.Name, "钓鱼与下网", (actor, drop, item) => Fish(actor, drop, item, false), (drop, _, profile) => {
                if (spot.Supports(drop.WorldId) == false) return new(Describe(drop));
                if (drop.Data.Length == 0)
                {
                    profile?.Details.Add(new("垂钓", $"鱼竿 + 鱼饵或蚯蚓 · 在场{Duration(InteractionRules.Fishing.Seconds)}"));
                    profile?.Details.Add(new("下网", $"免饵 · {Duration(InteractionRules.NetSeconds)}后收网"));
                    profile?.Offer("垂钓", "鱼竿", perform: role => role.StartFishing(drop.Id));
                    profile?.Offer("下网", "渔网");
                    return new(Describe(drop));
                }
                Production fish = JsonSerializer.Deserialize<Production>(drop.Data)!;
                if (fish.RemainingSeconds == 0)
                {
                    profile?.Offer("收取鱼获");
                    return new("已有鱼获，直接互动收取", ItemIcon(fish.Item));
                }
                if (fish.Tool == "鱼竿")
                {
                    if (RestAt(drop)?.Actor is string actor) return new($"{actor}正在垂钓");
                    profile?.Offer("继续垂钓", "鱼竿", perform: role => role.StartFishing(drop.Id));
                    return new($"{fish.Actor}的垂钓已暂停，使用鱼竿继续");
                }
                return new($"距收取约{Duration(fish.RemainingSeconds)}", Progress: ProductionProgress(fish, drop));
            }, (actor, drop, item) => Fish(actor, drop, item, true));

            string Describe(WorldDrop drop)
            {
                if (spot.Supports(drop.WorldId) == false) return "请把浮漂放在海岸";
                return $"鱼竿需鱼饵或蚯蚓，在场{Duration(InteractionRules.Fishing.Seconds)} · 渔网免饵，等{Duration(InteractionRules.NetSeconds)}";
            }

            Task<string> Fish(string actor, WorldDrop drop, string? item, bool fromPet)
            {
                if (spot.Supports(drop.WorldId) == false)
                    throw new InvalidOperationException(Describe(drop));
                if (RestAt(drop)?.Actor is string angler)
                {
                    if (actor == angler && item == null) return GetUpAsync(actor, false);
                    throw new InvalidOperationException("钓点正在使用中。");
                }
                if (item == "鱼竿" && (drop.Data.Length == 0 || IsReady(drop) == false))
                    return StartRestAsync(actor, drop, InteractionRules.Fishing, null);
                if (drop.Data.Length != 0) return CollectProduct(actor, drop);
                if (item == null) return Task.FromResult(Describe(drop));
                if (item != "渔网") throw new InvalidOperationException(Describe(drop));

                string caught = spot.Net[Random.Shared.Next(spot.Net.Length)];
                StartProduction(actor, drop, caught, InteractionRules.NetSeconds, fromPet, [], item);
                Audio.Effect(drop.WorldId, "splash");
                return Task.FromResult($"已下网，{Duration(InteractionRules.NetSeconds)}后可收取。");
            }
        }
    }

    WorldDrop CastLine(string actor, WorldDrop drop)
    {
        WorldCharacter person = platform.GetCharacter(actor);
        if (person.StackCount("鱼竿") == 0) throw new InvalidOperationException("需要鱼竿。");
        if (drop.Data.Length != 0)
        {
            Production line = JsonSerializer.Deserialize<Production>(drop.Data)!;
            if (line.Tool != "鱼竿" || line.Actor != actor || line.RemainingSeconds == 0)
                throw new InvalidOperationException("钓点已经占用，请先收取或由原角色继续垂钓。");
            return drop;
        }
        string bait = person.StackCount("鱼饵") > 0 ? "鱼饵" : "蚯蚓";
        if (person.StackCount(bait) == 0) throw new InvalidOperationException("需要鱼饵或蚯蚓。");
        string[] pool = InteractionRules.FishingSpots.Single(spot => spot.Name == drop.Name).Rod;
        return StartProduction(actor, drop, pool[Random.Shared.Next(pool.Length)], InteractionRules.Fishing.Seconds, false, [new(bait, 1)], "鱼竿");
    }

    void CompleteFishing(string actor, WorldDrop drop, int energy)
    {
        Production job = JsonSerializer.Deserialize<Production>(drop.Data)!;
        platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(job with { RemainingSeconds = 0 }),
            needs => needs.Add(new(0, 0, 0, -energy)), [], [], requiredItem: "鱼竿");
        NotifyProductionCompleted(drop, job);
    }

    void WaitForCatch(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
    {
        if (drop.Data.Length == 0 || JsonSerializer.Deserialize<Production>(drop.Data)!.Tool == "鱼竿") return;
        FishingSpot spot = InteractionRules.FishingSpots.First(candidate => candidate.Name == drop.Name);
        if (spot.Supports(drop.WorldId)) AdvanceProduction(drop, drops, seconds);
    }
}
