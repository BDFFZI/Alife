using System;
using System.Collections.Generic;
using System.Linq;
using Alife.Function.VirtualWorld;
using static Alife.Function.LifeSimulation.InteractionRules;

namespace Alife.Function.LifeSimulation;

internal sealed record Mechanism(string Name, string Source);

internal sealed record ItemRule(string Name, WorldItemInfo Info, ActivityRule? Activity)
{
    internal List<Mechanism> Bindings { get; } = [];
    internal List<EntityProfile.Detail> Details { get; } = [];

    internal string Timing => (Activity!.IsTimed ? "限时 " : "每") + SimulationWorld.Duration(Activity.Seconds)
        + (Activity.AdvancesOffline ? " · 离线继续" : " · 离线暂停");

    internal string Effect => Activity is FurnitureActivity furniture && furniture.EnergyCost == 0
        ? EntityProfile.Effects(furniture.Gain) : $"精力 −{Activity!.EnergyCost}";

    internal void Add(string label, string value) => Details.Add(new(label, value));

    internal bool Matches(string term) => Name.Contains(term, StringComparison.OrdinalIgnoreCase)
        || Info.Tags.Any(tag => tag.Contains(term, StringComparison.OrdinalIgnoreCase))
        || Bindings.Any(entry => entry.Name.Contains(term) || entry.Source.Contains(term, StringComparison.OrdinalIgnoreCase))
        || Details.Any(detail => detail.Value.Contains(term, StringComparison.OrdinalIgnoreCase));
}

internal sealed partial class SimulationWorld
{
    // 只投影已注册的定义，不生成临时实体，也不调用可能改变世界的交互。
    internal Dictionary<string, ItemRule> DescribeRules()
    {
        Dictionary<string, ItemRule> rules = new();
        foreach (string name in platform.ItemNames)
        {
            ActivityRule? activity = activities.GetValueOrDefault(name);
            ItemRule rule = new(name, platform.GetItemInfo(name), activity);
            rules.Add(name, rule);
            if (items.TryGetValue(name, out SimulationItem? item) == false) continue;
            rule.Add("占地", $"{item.Width} × {item.Height} px");
            if (interactions.TryGetValue(name, out Interaction? interaction)) rule.Bindings.Add(interaction.Binding);
            if (activity != null)
            {
                rule.Bindings.Add(new(activity.IsTimed ? "限时活动" : "持续状态", nameof(RoleActivity)));
                rule.Add(activity.Action, rule.Timing);
                if (activity.RequiredTool != null) rule.Add("工具", activity.RequiredTool);
                if (activity.EnergyCost > 0)
                    rule.Add("精力消耗", $"一半时 {activity.EnergyAt(activity.Seconds / 2)} · 完成时累计 {activity.EnergyCost}");
                if (activity.IsTimed) rule.Add("每次助力", Duration(AssistSeconds(activity.Seconds)));
                if (activity is FurnitureActivity furniture)
                {
                    if (furniture.EnergyCost == 0) rule.Add(activity.IsTimed ? "完成效果" : "每轮基础", rule.Effect);
                    if (activity.IsTimed == false)
                    {
                        rule.Add("饱食为 10", EntityProfile.Effects(furniture.GainFor(activity.Seconds, new(10, 100, 100, 0))));
                        rule.Add("水分为 10", EntityProfile.Effects(furniture.GainFor(activity.Seconds, new(100, 10, 100, 0))));
                        rule.Add("清洁为 10", EntityProfile.Effects(furniture.GainFor(activity.Seconds, new(100, 100, 10, 0))));
                    }
                    if (FurniturePose.Layouts.TryGetValue(name, out FurniturePose? pose)) rule.Add("家具姿势", pose.Action);
                    rule.Add("备选动作", string.Join(" / ", furniture.Motions));
                }
                if (activity is WorkSite work) rule.Add("动作", work.Motion.Key);
            }
            if (item.Restores != null)
            {
                rule.Bindings.Add(new("食用恢复", nameof(Consume)));
                rule.Add("每份恢复", EntityProfile.Effects(item.Restores));
            }
            if (item.Advance != null) rule.Bindings.Add(new("自然时间推进", nameof(Advance)));
            if (Recipes.Contains(name) || activity == Fishing) rule.Bindings.Add(new("离场生产", nameof(AdvanceProduction)));
            if (lights.Contains(name))
            {
                rule.Bindings.Add(new("环境照明", nameof(EnvironmentAt)));
                rule.Add("附近光照", $"至少 {LampLight}");
            }
            if (Fertilizers.ContainsKey(name)) rule.Add("施肥", $"肥力 +{FertilityGain}");
            if (IsCollectible(name)) rule.Bindings.Add(new("直接拾取", nameof(IsCollectible)));
            if (CanUse(name)) rule.Bindings.Add(new("互动用物", nameof(CanUse)));
        }

        foreach (Crop crop in Crops.Values)
        {
            string[] pots = vessels.Values.Distinct().Where(crop.Cultivation.Supports).ToArray();
            string rates = string.Join(" · ", scenes.Select(scene =>
                $"{scene.Name} {crop.Cultivation.GrowthRate(scene.Environment.Light, scene.Environment.Humidity):0%}"));
            foreach (string name in pots.Select(pot => PlantName(pot, crop)).Prepend(crop.Seed))
            {
                ItemRule rule = rules[name];
                rule.Add("栽培", $"{crop.Seed} → {crop.Product} × {crop.Yield}（基础）");
                rule.Add("适用容器", string.Join("、", pots));
                rule.Add("生长周期", $"{crop.Days} 天 · 每天照料 {crop.CarePerDay} 次");
                rule.Add("目标水分", crop.IdealWater.ToString());
                rule.Add("生长倍率", rates);
                rule.Add("每轮肥力", $"−{FertilityCost}");
                rule.Add("邻居对评分", Density(PlantGrowth.DensityBonus));
            }
        }
        foreach (string pot in vessels.Values.Distinct())
            rules[pot].Add("可种植", string.Join("、", Crops.Values.Where(c => c.Cultivation.Supports(pot)).Select(c => c.Seed)));
        foreach (AnimalSpecies animal in Livestock.Values)
        {
            ItemRule rule = rules[animal.Name];
            rule.Add("可喂食", string.Join("、", rules.Keys.Where(food => AnimalCare.CanEat(animal, food))));
            rule.Add("喜食", animal.FavoriteFood);
            rule.Add("偏好环境", $"{animal.Habitat} · {animal.Shelter}");
            rule.Add("天敌", animal.Predator);
            rule.Add("产物", $"{animal.Product}、{animal.FineProduct}");
            rule.Add("邻居对心情", Density(count => AnimalCare.DensityBonus(animal, count)));
        }
        foreach ((string name, string[] foods) in WildlifeFood)
        {
            rules[name].Add("诱饵", string.Join("、", foods));
            rules[Trap].Add(name, string.Join("、", foods));
        }
        foreach (TreeSpecies tree in Trees)
        {
            Harvest timber = tree.Timber ?? Timber;
            foreach (string name in new[] { tree.Seed, tree.Sapling, tree.Name })
                rules[name].Add("生长", $"{tree.Seed} → {tree.Sapling} → {tree.Name} · 每阶段{Duration(TreeStageSeconds)} · 光照 ≥ {TreeLight}");
            ItemRule rule = rules[tree.Name];
            rule.Add("木材", $"{timber.Minimum}–{timber.Maximum} 份 · 附树枝、{tree.Seed}");
            if (tree.Fruit != null) rule.Add("结果", $"{tree.Fruit} · {Duration(DaySeconds)}");
        }
        foreach ((string name, ResourceNode node) in nodes)
        {
            ItemRule rule = rules[name];
            if (node.Harvest == null) rule.Add("工具", node.Tool);
            rule.Add("随机产物", string.Join("、", node.Products));
            if (node.Harvest is Harvest yield) rule.Add("数量", $"{yield.Minimum}–{yield.Maximum}");
            rule.Add("采完留下", node.Remains);
        }
        foreach (FishingSpot spot in FishingSpots)
        {
            ItemRule rule = rules[spot.Name];
            if (spot.WorldId != null) rule.Add("限定场景", platform.Worlds[spot.WorldId]);
            rule.Add("竿钓", string.Join("、", spot.Rod));
            rule.Add($"下网 {Duration(NetSeconds)}", string.Join("、", spot.Net));
        }
        foreach (NaturalScene scene in scenes)
            foreach (string name in scene.Resources.Select(RefillItem).Distinct()) rules[name].Add("自然补充", scene.Name);
        return rules;

        static string Density(Func<int, int> bonus) =>
            string.Join(" · ", new[] { 0, 2, 4, 5 }.Select(count => $"{count} 个 {bonus(count):+0;-0;0}"));
    }
}
