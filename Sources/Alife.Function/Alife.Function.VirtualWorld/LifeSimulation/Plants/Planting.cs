using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;
using static Alife.Function.LifeSimulation.InteractionRules;

namespace Alife.Function.LifeSimulation;

internal sealed record PotVisual(string Vessel, bool Planted, int Water, int Trim);

internal sealed partial class SimulationWorld
{
    internal PotVisual? VisualPot(WorldDrop drop)
    {
        if (vessels.TryGetValue(drop.Name, out string? vessel) == false) return null;
        PotState pot = ReadPot(drop);
        int trim = 0;
        if (pot.Seed != null && pot.Dead == false)
        {
            Crop crop = Crops[pot.Seed];
            // 去掉原图底部留白或土堆，让根部落在盆口。
            if (crop.Asset is "wheat" or "carrot" or "strawberry") trim = 3;
            else if (crop.Cultivation == Garden) trim = pot.Stage switch { 0 => 12, 1 => 8, _ => 5 };
        }
        return new(vessel == HydroPot ? "hydro" : "soil", pot.Seed != null, pot.Water, trim);
    }

    internal const string WateringCan = "水壶";
    readonly Dictionary<string, string> vessels = new(StringComparer.Ordinal);

    static string PlantName(string pot, Crop crop) => $"种有{crop.Product}的{pot}";

    void RegisterPlants()
    {
        RegisterItem(WateringCan, new(GetIcon("watering-can"), Usable: true), "工具", "种植");
        foreach ((string name, string asset) in Fertilizers)
            RegisterItem(name, new(GetIcon(asset), Collectible: true, Usable: true), "种植", "肥料");
        foreach (Crop crop in Crops.Values)
            RegisterItem(crop.Seed, new(GetIcon(crop.Asset + "-seed"), Collectible: true, Usable: true),
                crop.Cultivation == Fungi ? ["种植", "种子", "菌种"] : ["种植", "种子"]);
        RegisterVessel(Pot, GetIcon("pot"), new());
        RegisterVessel(HydroPot, GetIcon("hydro-pot"), new(Water: 65, Fertility: 40));

        void RegisterVessel(string vessel, string icon, PotState empty)
        {
            RegisterPot(vessel, icon, empty);
            foreach (Crop crop in Crops.Values)
            {
                if (crop.Cultivation.Supports(vessel) == false) continue;
                RegisterPot(PlantName(vessel, crop), GetIcon(crop.Asset + "-stage1"), PlantGrowth.Sow(empty, crop.Seed, vessel));
            }

            void RegisterPot(string name, string image, PotState initial)
            {
                vessels.Add(name, vessel);
                RegisterItem(name, new(image, "plant", 58, 46, InitialData: JsonSerializer.Serialize(initial), RenderIcon: PotIcon, Advance: AdvancePlant), "种植", "花盆");
                RegisterInteraction(name, "盆栽种植", InteractPot, DescribePot);
            }
        }
    }

    internal PotState ReadPot(WorldDrop drop)
    {
        string data = drop.Data.Length == 0 ? items[drop.Name].InitialData : drop.Data;
        PotState pot = JsonSerializer.Deserialize<PotState>(data)!;
        if (data.Contains("\"Nitrogen\"", StringComparison.Ordinal) == false) return pot;
        // 旧花盆在第一次写回时合并三项养分，保留原来的生长进度。
        using JsonDocument saved = JsonDocument.Parse(data);
        JsonElement soil = saved.RootElement;
        int total = soil.GetProperty("Nitrogen").GetInt32() + soil.GetProperty("Phosphorus").GetInt32() + soil.GetProperty("Potassium").GetInt32();
        return pot with { Fertility = total / 3 };
    }

    internal PointF WateringPoint(WorldDrop drop)
    {
        RectangleF bounds = DesktopBounds(drop);
        return new(bounds.Left + bounds.Width / 2, bounds.Top + 8);
    }

    internal string WaterPot(string actor, WorldDrop drop, PotState state, bool showEffect)
    {
        platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(PlantGrowth.Water(state, 25)), [], [], requiredItem: WateringCan);
        Audio.Effect(drop.WorldId, "water");
        if (showEffect) Play(drop, "water");
        return "已浇水。";
    }

    string PotIcon(WorldDrop drop)
    {
        PotState pot = ReadPot(drop);
        if (pot.Dead) return GetIcon("dry-grass");
        if (pot.Seed == null) return items[vessels[drop.Name]].Icon;
        return GetIcon(PlantGrowth.GetCrop(pot.Seed).Asset + "-stage" + Math.Clamp(pot.Stage + 1, 1, 3));
    }

    EntityStatus DescribePot(WorldDrop drop, IReadOnlyList<WorldDrop> drops, EntityProfile? profile = null)
    {
        PotState pot = ReadPot(drop);
        string? need = null;
        WorldEnvironment environment = EnvironmentAt(drop, drops);
        if (profile != null)
        {
            profile.Stats.Add(new("水分", pot.Water));
            profile.Stats.Add(new("肥力", pot.Fertility));
            if (pot.Seed != null) profile.Stats.Add(new("品质", pot.Quality, 12));
            profile.Stats.Add(new("光照", environment.Light));
            profile.Stats.Add(new("湿度", environment.Humidity));
            if (drop.Quantity == 1)
            {
                if (pot.Seed == null)
                {
                    foreach (string name in profile.Available)
                        if (Crops.TryGetValue(name, out Crop? crop) && crop.Cultivation.Supports(vessels[drop.Name]))
                            profile.Offer("播种", name);
                }
                else if (pot.Mature) profile.Offer("收获", Basket);
                else if (pot.Dead == false && pot.Tended == false)
                {
                    profile.Offer("照料");
                    profile.PlayerActions?.Add(new("tend", "照料", "../Icons/need-care.png", () => {
                        SavePlayerCare(drop, PlantGrowth.Tend(pot));
                        Play(drop, "comfort", sound: "stroke");
                    }));
                }
                if (pot.Mature == false && pot.Dead == false)
                {
                    profile.Offer("浇水", WateringCan, perform: role => role.WaterPlant(drop.Id));
                    if (pot.Water < 100)
                        profile.PlayerActions?.Add(new("water", "浇水", ItemIcon(WateringCan), () => {
                            SavePlayerCare(drop, PlantGrowth.Water(pot, 25));
                            Play(drop, "water", sound: "water");
                        }));
                    if (pot.Fertility < 100)
                        foreach (string fertilizer in Fertilizers.Keys) profile.Offer("施肥", fertilizer);
                }
                if (pot.Seed != null) profile.Offer("铲除", Shovel, confirm: pot.Dead == false);
            }
        }
        string progress = pot.Seed == null ? "空盆" : pot.Dead ? "枯萎" : pot.Mature ? "成熟" : DescribeGrowth();
        if (pot.Seed == null || pot.Dead || pot.Mature) profile?.Details.Add(new("阶段", progress));

        string DescribeGrowth()
        {
            Crop crop = PlantGrowth.GetCrop(pot.Seed!);
            double rate = crop.Cultivation.GrowthRate(environment.Light, environment.Humidity);
            string time = rate == 0 ? "光照不足，生长暂停" : $"距成熟约{Duration(pot.UntilMature(crop) / rate)}";
            string preference = crop.Cultivation == Fungi ? " · 喜阴湿" : "";
            string care = pot.Tended ? "本轮已照料" : "本轮待照料";
            int neighbors = CountPlants(drop, drops);
            (bool dry, bool wet, bool severe) = PlantGrowth.Moisture(crop, pot.Water, environment.Humidity, vessels[drop.Name] == HydroPot);
            if (rate == 0) need = ItemIcon("矿灯");
            else if (dry) need = "../Icons/need-water.png";
            else if (wet && severe) need = "../Icons/need-wet.png";
            else if (pot.Fertility < 20) need = ItemIcon("堆肥");
            else if (neighbors >= 3) need = "../Icons/need-space.png";
            else if (pot.Tended == false && pot.CareRemaining is > 0 and <= CareWarningSeconds) need = "../Icons/need-care.png";
            string density = PlantGrowth.DensityBonus(neighbors) switch { 0 => "独植", > 0 => "舒适", _ => "拥挤" };
            string interval = rate == 0 ? "" : $" · 本轮剩余{Duration(pot.CareRemaining == 0 ? crop.CareSeconds : pot.CareRemaining)}";
            if (profile != null)
            {
                profile.Details.Add(new("阶段", $"第{pot.Stage + 1}阶段 · {time}"));
                profile.Details.Add(new("照料", $"每日{crop.CarePerDay}次 · {care}{interval}"));
                profile.Details.Add(new("水分", dry ? "偏干" : wet ? "偏湿" : "适宜"));
                profile.Details.Add(new("环境", $"周围{neighbors}株，{density}{preference}"));
            }
            return $"第{pot.Stage + 1}阶段 · {time}{preference} · 每日{crop.CarePerDay}次 · {care}{interval} · 周围{neighbors}株，{density}";
        }

        return new($"{progress} · 水分 {pot.Water} · 肥力 {pot.Fertility}"
            + $" · 光照 {environment.Light} 湿度 {environment.Humidity}"
            + (pot.Seed == null ? "" : $" · 品质 {pot.Quality}/12"), need);
    }

    Task<string> InteractPot(string actor, WorldDrop drop, string? item)
    {
        if (drop.Quantity != 1) throw new InvalidOperationException("请单独摆放一个花盆后再操作。");
        PotState state = ReadPot(drop);
        string vessel = vessels[drop.Name];
        if (item != null && Crops.TryGetValue(item, out Crop? crop))
        {
            PotState planted = PlantGrowth.Sow(state, crop.Seed, vessel);
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(planted), [new(crop.Seed, 1)], [], PlantName(vessel, crop));
            Play(drop, "plant", sound: "soil");
            return Task.FromResult($"已种下{crop.Product}。");
        }
        if (item == WateringCan) return Task.FromResult(WaterPot(actor, drop, state, true));
        if (item != null && Fertilizers.ContainsKey(item))
        {
            if (state.Fertility >= 100) return Task.FromResult("肥力已满，无需施肥。");
            PotState enriched = PlantGrowth.Fertilize(state);
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(enriched), [new(item, 1)], []);
            Play(drop, "fertilize", sound: "soil");
            return Task.FromResult($"已用{item}施肥，肥力 {enriched.Fertility}。");
        }
        if (item == Shovel)
        {
            if (state.Seed == null) return Task.FromResult("空盆不需要铲除作物。");
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(PlantGrowth.Empty(state)), [], [], vessel, requiredItem: Shovel);
            Play(drop, "mine", sound: "soil");
            return Task.FromResult("已清除作物，花盆仍可继续种植。");
        }
        if (item == Basket)
        {
            (string name, int quantity, bool seed) = PlantGrowth.Harvest(state);
            List<WorldSpawn> loot = [new(name, quantity)];
            if (seed) loot.Add(new(state.Seed!, 1));
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(PlantGrowth.Empty(state)), [], [], vessel,
                spawnedItems: loot.ToArray(), requiredItem: Basket);
            Play(drop, "harvest", sound: "pluck");
            return Task.FromResult($"已收获{name}×{quantity}，产物落在花盆旁。");
        }
        if (item != null) throw new InvalidOperationException("这件道具不能用于花盆。");
        PotState tended = PlantGrowth.Tend(state);
        if (tended != state)
        {
            platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(tended), [], []);
            Play(drop, "comfort", sound: "stroke");
            return Task.FromResult("已照料作物。");
        }
        return Task.FromResult(DescribePot(drop, platform.Drops).Hint);
    }

    int CountPlants(WorldDrop drop, IReadOnlyList<WorldDrop> drops) =>
        drops.Count(other => other.Id != drop.Id && other.Quantity == 1 && Nearby(drop, other)
            && vessels.ContainsKey(other.Name) && ReadPot(other) is { Dead: false, Seed: not null });

    void AdvancePlant(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
    {
        PotState before = ReadPot(drop);
        if (before.Seed == null || before.Dead || before.Mature) return;
        WorldEnvironment environment = EnvironmentAt(drop, drops);
        int neighbors = before.CareRemaining <= seconds ? CountPlants(drop, drops) : 0;
        PotState next = PlantGrowth.Advance(before, seconds, environment.Light, environment.Humidity, neighbors, vessels[drop.Name] == HydroPot);
        if (next != before && platform.TryEditWorld([new(drop, JsonSerializer.Serialize(next))]) && next.Stage > before.Stage)
            Play(drop, "grow");
    }
}
