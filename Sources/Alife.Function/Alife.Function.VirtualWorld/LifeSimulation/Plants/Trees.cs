using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    sealed record TreeState(int Cuts = 0, int FruitSeconds = 0);

    const int TreeStageSeconds = InteractionRules.DaySeconds;
    const int TreeLight = 15;
    const string Axe = "斧头";
    readonly Dictionary<string, string> saplings = new(StringComparer.Ordinal);

    void RegisterTrees()
    {
        RegisterItem(Axe, new(GetIcon("axe"), Usable: true), "工具", "采集");
        RegisterItem("树桩", new(GetIcon("stump"), Width: 68, Height: 48), "植物", "木材");
        RegisterInteraction("树桩", "挖除树桩", (actor, drop, item) => DigUp(actor, drop, item, 0), (drop, _, profile) => {
            profile?.Offer("挖除", Shovel, perform: role => role.Dig(drop.Id, role.DestroyCancellationToken));
            return new("用铲子挖除树桩，回收木材");
        }, (actor, drop, item) => DigUp(actor, drop, item, 1));
        foreach (TreeSpecies tree in InteractionRules.Trees) RegisterTree(tree);

        Task<string> DigUp(string actor, WorldDrop drop, string? item, int energy)
        {
            if (item != Shovel) throw new InvalidOperationException("需要铲子才能挖除树桩。");
            platform.UpdateDrop(actor, drop, "", InteractionRules.HeavyWorkCost(energy), [], [], "木材", requiredItem: Shovel);
            Play(drop, "mine", sound: "soil");
            return Task.FromResult("已挖除树桩，留下木材。");
        }
    }

    void RegisterTree(TreeSpecies tree)
    {
        saplings.Add(tree.Name, tree.Sapling);
        sourceSounds.Add(tree.Name, new("leaves", Interval: 40));
        string initial = JsonSerializer.Serialize(TreeStageSeconds);
        RegisterItem(tree.Seed, new(GetIcon(tree.SeedAsset), Collectible: true, InitialData: initial, Advance: Grow, Describe: DescribeGrowth), "种植", "种子");
        RegisterItem(tree.Sapling, new(GetIcon(tree.Asset + "-sapling"), "tree", 82, 80, InitialData: initial, Advance: Grow, Describe: DescribeGrowth), "种植", "树苗", "植物");
        RegisterItem(tree.Name, new(GetIcon(tree.Asset), "tree", tree.Width, tree.Height, Advance: tree.Fruit == null ? null : Ripen), "树木", "植物");
        Harvest timber = tree.Timber ?? InteractionRules.Timber;
        RegisterWork(tree.Name, new("砍伐", Axe, timber.Seconds, new(nameof(LifeSimulationService.ChopTree), .78f),
            "chop", drop => Read(drop).Cuts * timber.Seconds / 3, Finish), Interact, Describe);

        string DescribeGrowth(WorldDrop drop, IReadOnlyList<WorldDrop> drops, EntityProfile? profile)
        {
            bool seed = drop.Name == tree.Seed;
            if (drop.Data.Length == 0 || drop.Quantity != 1)
            {
                string state = seed ? "未播种" : "未栽种";
                string planting = $"收进背包后单独放置，可长成{tree.Name}";
                profile?.Details.Add(new("阶段", state));
                profile?.Details.Add(new("种植", planting));
                return $"{state}，{planting}";
            }
            int remaining = JsonSerializer.Deserialize<int>(drop.Data);
            int light = EnvironmentAt(drop, drops).Light;
            string next = seed ? tree.Sapling : tree.Name;
            string progress = $"{(TreeStageSeconds - remaining) * 100 / TreeStageSeconds}% · 还需{Duration(remaining)}";
            string condition = light < TreeLight ? $"光照不足，生长暂停（需 ≥ {TreeLight}）" : $"光照 ≥ {TreeLight}";
            profile?.Stats.Add(new("光照", light));
            profile?.Details.Add(new("阶段", $"{(seed ? "种子" : "树苗")} → {next}"));
            profile?.Details.Add(new("进度", progress));
            profile?.Details.Add(new("条件", condition));
            return $"{(light < TreeLight ? condition : "自然生长")}，无需照料 · {progress}长成{next}";
        }

        void Grow(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
        {
            // 砍树掉落的种子尚未种下；从背包放置时才开始计时。
            if (drop.Data.Length == 0 || EnvironmentAt(drop, drops).Light < TreeLight) return;
            int remaining = JsonSerializer.Deserialize<int>(drop.Data) - seconds;
            if (remaining > 0)
            {
                platform.TryEditWorld([new(drop, JsonSerializer.Serialize(remaining))]);
                return;
            }
            WorldEdit growth = drop.Name == tree.Seed && remaining + TreeStageSeconds > 0
                ? new(drop, JsonSerializer.Serialize(remaining + TreeStageSeconds), Name: tree.Sapling)
                : new(drop, "", Name: tree.Name);
            if (platform.TryEditWorld([growth])) Play(drop, "grow");
        }

        void Ripen(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
        {
            TreeState state = Read(drop);
            if (state.FruitSeconds == 0 || EnvironmentAt(drop, drops).Light < TreeLight) return;
            TreeState next = state with { FruitSeconds = Math.Max(0, state.FruitSeconds - seconds) };
            platform.TryEditWorld([new(drop, JsonSerializer.Serialize(next))]);
        }

        string Describe(WorldDrop drop, EntityProfile? profile = null)
        {
            TreeState state = Read(drop);
            string text = state.Cuts == 0 ? "用斧头砍伐" : $"用斧头砍伐 · {state.Cuts * 100 / 3}%";
            if (profile != null)
            {
                if (state.Cuts > 0) profile.Details.Add(new("砍伐", $"{state.Cuts * 100 / 3}%"));
                profile.Details.Add(new("工具", Axe));
                profile.Details.Add(new("产物", $"木材 × {timber.Minimum}–{timber.Maximum}、树枝、{tree.Seed}"));
                if (tree.Fruit != null)
                {
                    profile.Details.Add(new("果实", state.FruitSeconds == 0 ? $"{tree.Fruit}可采摘" : $"距结果约{Duration(state.FruitSeconds)}"));
                    if (state.FruitSeconds == 0) profile.Offer("采摘", Basket);
                }
                profile.Offer("砍伐", Axe, confirm: state.Cuts == 2, perform: role => role.ChopTree(drop.Id, role.DestroyCancellationToken));
            }
            if (tree.Fruit == null) return text;
            return text + (state.FruitSeconds == 0 ? $" · 用采集篮采摘{tree.Fruit}" : $" · 距结果约{Duration(state.FruitSeconds)}");
        }

        string Interact(string actor, WorldDrop drop, string? item)
        {
            TreeState state = Read(drop);
            if (item == null) return Describe(drop);
            if (item == Basket && tree.Fruit != null)
            {
                if (state.FruitSeconds > 0) throw new InvalidOperationException($"{tree.Fruit}还没成熟。");
                platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(state with { FruitSeconds = InteractionRules.DaySeconds }), [], [],
                    spawnedItems: [new(tree.Fruit, 1)], requiredItem: Basket);
                Play(drop, "harvest", sound: "pluck");
                return $"已采下{tree.Fruit}。";
            }
            if (item != Axe) throw new InvalidOperationException(Describe(drop));
            int cuts = state.Cuts + 1;
            if (cuts == 3) return Finish(actor, drop, 0);
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(state with { Cuts = cuts }), [], [], requiredItem: Axe);
            Play(drop, "mine", sound: "chop");
            return $"砍伐进度 {cuts * 100 / 3}%。";
        }

        string Finish(string actor, WorldDrop drop, int energy)
        {
            int quantity = timber.Roll();
            platform.UpdateDrop(actor, drop, "", InteractionRules.HeavyWorkCost(energy), [], [], "树桩",
                spawnedItems: [new("木材", quantity), new("树枝", 1), new(tree.Seed, 1)], requiredItem: Axe);
            Play(drop, "mine", sound: "chop");
            return $"{tree.Name}已倒，地上有木材×{quantity}、树枝×1、{tree.Seed}×1。";
        }

        static TreeState Read(WorldDrop drop) => drop.Data.Length == 0 ? new() : JsonSerializer.Deserialize<TreeState>(drop.Data)!;
    }
}
