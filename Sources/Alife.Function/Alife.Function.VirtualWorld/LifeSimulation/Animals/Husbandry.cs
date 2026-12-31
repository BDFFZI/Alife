using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    static readonly Dictionary<string, string[]> ChickenFrames = new[] { "walk", "feed", "comfort" }
        .ToDictionary(action => action, action => Enumerable.Range(0, 4).Select(i => $"../Icons/chicken-{action}-{i}.png").ToArray());

    void RegisterAnimals()
    {
        RegisterItem("饲料", new(GetIcon("feed"), Collectible: true, Usable: true), "养殖", "饲料");
        foreach (AnimalSpecies species in InteractionRules.Livestock.Values)
        {
            sourceSounds.Add(species.Name, new(species.Asset == "chicken" ? "hen" : species.Asset, SoundTrack.Animal));
            usableItems.Add(species.FavoriteFood);
            RegisterItem(species.Name, new(GetIcon(species.Asset + "-adult"), "animal", species.Width, species.Height,
                InitialData: JsonSerializer.Serialize(new AnimalState(InteractionRules.DaySeconds)), RenderIcon: AnimalIcon, Advance: AdvanceAnimal), "动物", "养殖");
            RegisterItem(species.Product, new(GetIcon(species.ProductIcon), Collectible: true, Restores: species.Restores), "养殖", "畜产品");
            RegisterItem(species.FineProduct, new(GetIcon(species.ProductIcon), Collectible: true, Restores: species.FineRestores), "养殖", "畜产品", "优质");
            RegisterInteraction(species.Name, "动物照料", InteractAnimal, DescribeAnimal);
        }
    }

    internal AnimalState ReadAnimal(WorldDrop drop) => JsonSerializer.Deserialize<AnimalState>(drop.Data.Length == 0 ? items[drop.Name].InitialData : drop.Data)!;

    string AnimalIcon(WorldDrop drop)
    {
        AnimalState state = ReadAnimal(drop);
        if (state.Dead) return "🪦";
        if (drop.Name == "鸡" && state.Age >= 2) return GetIcon("chicken-walk-0");
        return GetIcon(InteractionRules.Livestock[drop.Name].Asset + (state.Age >= 2 ? "-adult" : "-young"));
    }

    EntityStatus DescribeAnimal(WorldDrop drop, IReadOnlyList<WorldDrop> drops, EntityProfile? profile)
    {
        AnimalState state = ReadAnimal(drop);
        if (state.Dead) return new("已死亡");
        AnimalSpecies species = InteractionRules.Livestock[drop.Name];
        AnimalEnvironment surroundings = InspectHabitat(drop, drops, species);
        int neighbors = surroundings.Neighbors;
        string density = neighbors switch { 0 => "独处", <= 2 => "舒适", _ => "拥挤" };
        bool soon = state.RemainingSeconds <= InteractionRules.CareWarningSeconds;
        string? need = surroundings.Warning;
        if ((state.Fullness < 43 || soon && state.Fullness < 80) && FindFood(drop, drops) == null)
            need = ItemIcon(species.FavoriteFood);
        else if (need == null && state.Cared == false)
        {
            if (state.Mood < 50) need = "../Icons/need-mood.png";
            else if (soon) need = "../Icons/need-care.png";
        }
        if (need == null && (soon || state.Mood < 50)) need = surroundings.Missing;
        string age = state.Age >= 2 ? "成年" : "幼年";
        string care = state.Cared ? "今日已照料" : "今日待照料";
        string food = $"{species.FavoriteFood}或饲料";
        string remaining = $"距结算约{Duration(state.RemainingSeconds)}";
        if (profile != null)
        {
            profile.Stats.Add(new("饱食", state.Fullness));
            profile.Stats.Add(new("心情", state.Mood));
            profile.Stats.Add(new("健康", state.Health));
            profile.Details.Add(new("成长", $"{age} · {care} · {remaining}"));
            profile.Details.Add(new("食物", food));
            profile.Details.Add(new("产物", $"{species.Product}、{species.FineProduct}"));
            profile.Details.Add(new("栖息", $"{species.Habitat} · {species.Shelter} · 周围{neighbors}只，{density}"));
            profile.Details.Add(new("环境", surroundings.Description));
            if (drop.Quantity == 1)
            {
                if (state.Cared == false)
                {
                    profile.Offer("安抚");
                    profile.PlayerActions?.Add(new("comfort", "安抚", "../Icons/need-care.png", () => {
                        SavePlayerCare(drop, AnimalCare.Comfort(state));
                        PlayAnimal(drop, state, "comfort");
                    }));
                }
                foreach (string name in profile.Available)
                    if (AnimalCare.CanEat(species, name)) profile.Offer("喂食", name, confirm: state.Fullness >= 80);
            }
        }
        return new($"{age} · 饱食 {state.Fullness} · 心情 {state.Mood} · 健康 {state.Health}"
            + $" · {care} · 周围{neighbors}只，{density} · 每日自食{food} · {remaining}"
            + $"\n喜爱{species.Habitat} · 住{species.Shelter} · {surroundings.Description}", need);
    }

    Task<string> InteractAnimal(string actor, WorldDrop drop, string? item)
    {
        if (drop.Quantity != 1) throw new InvalidOperationException("请单独放出一只动物后再照料。");
        AnimalState state = ReadAnimal(drop);
        AnimalSpecies species = InteractionRules.Livestock[drop.Name];
        if (item == null)
        {
            AnimalState cared = AnimalCare.Comfort(state);
            if (cared != state || drop.Data.Length == 0)
            {
                platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(cared), [], []);
                PlayAnimal(drop, state, "comfort");
                return Task.FromResult("已安抚" + species.Name + "。");
            }
            return Task.FromResult("这个周期已照料过了。");
        }
        AnimalState fed = AnimalCare.Feed(state, species, item) with { Cared = true };
        platform.UpdateDrop(actor, drop, JsonSerializer.Serialize(fed), [new(item, 1)], []);
        PlayAnimal(drop, state, state.Fullness >= 80 ? "refuse" : "feed");
        return Task.FromResult(state.Fullness >= 80 ? "动物已很饱，强行喂食降低了心情。" : $"已喂食{species.Name}。");
    }

    static WorldDrop? FindFood(WorldDrop animal, IReadOnlyList<WorldDrop> drops)
    {
        AnimalSpecies species = InteractionRules.Livestock[animal.Name];
        return drops.Where(food => food.WorldId == animal.WorldId && food.Data.Length == 0 && AnimalCare.CanEat(species, food.Name))
            .MinBy(food => Math.Pow(food.X - animal.X, 2) + Math.Pow(food.Y - animal.Y, 2));
    }

    void AdvanceAnimal(WorldDrop drop, IReadOnlyList<WorldDrop> drops, int seconds)
    {
        AnimalSpecies species = InteractionRules.Livestock[drop.Name];
        AnimalState before = ReadAnimal(drop);
        if (before.Dead) return;
        bool due = before.RemainingSeconds <= seconds;
        // 其他动物可能刚吃掉了同一堆里的一份。
        WorldDrop? food = due && before.Fullness < 80 ? FindFood(drop, platform.Drops) : null;
        AnimalState fed = food == null ? before : AnimalCare.Feed(before, species, food.Name);
        AnimalEnvironment surroundings = due ? InspectHabitat(drop, drops, species) : default;
        (AnimalState next, AnimalYield yield) = AnimalCare.Advance(fed, species, seconds, surroundings.Neighbors, surroundings.Loss);
        List<WorldSpawn> loot = [];
        if (yield.Products > 0) loot.Add(new(species.Product, yield.Products));
        if (yield.FineProducts > 0) loot.Add(new(species.FineProduct, yield.FineProducts));
        if (yield.Manure > 0) loot.Add(new(InteractionRules.Manure, yield.Manure));
        WorldEdit update = new(drop, JsonSerializer.Serialize(next));
        WorldEdit[] edits = food == null ? [update] : [update, new(food, QuantityDelta: -1)];
        if (platform.TryEditWorld(edits, loot.ToArray()) == false) return;
        if (food != null) PlayAnimal(drop, next, "feed");
        else if (loot.Count > 0) Play(drop, "harvest");
    }

    internal void Wander(IReadOnlyList<WorldDrop> drops, bool allWorlds)
    {
        string scene = platform.Scene;
        List<WorldDrop> traps = drops.Where(trap => trap.Name == Trap && IsCoveredTrap(trap, drops) == false).ToList();
        foreach (WorldDrop drop in drops)
        {
            if ((drop.WorldId != scene || EffectPlayed == null) && allWorlds == false
                || drop.Quantity != 1 || items.GetValueOrDefault(drop.Name)?.Kind != "animal") continue;
            bool wild = InteractionRules.WildlifeFood.ContainsKey(drop.Name);
            if (wild && drop.Data.Length != 0) continue;
            AnimalState? animal = wild ? null : ReadAnimal(drop);
            if (animal?.Dead == true) continue;
            WorldDrop? food = animal is { Fullness: < 80, RemainingSeconds: <= 600 } ? FindFood(drop, drops) : null;
            if (food == null && wild == false && Random.Shared.Next(3) == 0) continue;
            if (food != null && Math.Abs(food.X - drop.X) < .05 && Math.Abs(food.Y - drop.Y) < .05) continue;
            double x = Step(drop.X, food?.X);
            double y = Step(drop.Y, food?.Y);
            if (wild && traps.Count > 0 && ApproachTrap(drop, traps, ref x, ref y)) continue;
            if (platform.TryEditWorld([new(drop, Position: (x, y))]))
                PlayAnimal(drop, animal, "walk", x > drop.X);
        }

        static double Step(double from, double? to) => to.HasValue
            ? from + Math.Clamp(to.Value - from, -.06, .06)
            : Math.Clamp(from + (Random.Shared.NextDouble() - .5) * .12, .06, .94);
    }

    void PlayAnimal(WorldDrop drop, AnimalState? animal, string action, bool flip = false)
    {
        string[]? frames = drop.Name == "鸡" && animal?.Age >= 2 ? ChickenFrames.GetValueOrDefault(action) : null;
        Play(drop, action, frames, flip, action switch { "feed" => "nibble", "comfort" => "stroke", _ => null });
    }
}
