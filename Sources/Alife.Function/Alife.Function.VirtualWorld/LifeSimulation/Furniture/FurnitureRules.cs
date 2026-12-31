using System;
using System.Collections.Generic;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record FurnitureActivity(string Action, int Seconds, WorldNeeds Gain, bool IsTimed, params string[] Motions)
    : ActivityRule(Action, Seconds, IsTimed)
{
    internal string Interrupted { get; init; } = $"已提前结束{Action}，未结算。";

    internal WorldNeeds GainFor(long elapsed, WorldNeeds needs)
    {
        if (IsTimed) return Gain;
        int energy = Gain.Energy;
        if (needs.Satiety <= 10 || needs.Hydration <= 10) energy /= 2;
        if (needs.Cleanliness <= 10) energy--;
        int periods = (int)Math.Min(100, elapsed / Seconds);
        return new(Gain.Satiety * periods, Gain.Hydration * periods, Gain.Cleanliness * periods, Math.Max(1, energy) * periods);
    }
}

internal static partial class InteractionRules
{
    internal static readonly FurnitureActivity Sit = new("坐下", 900, new(0, 0, 0, 1), false, "坐下", "坐姿", "sit")
        { Interrupted = "休息已中断，已起身。" };
    internal static readonly FurnitureActivity Sleep = new("睡觉", 900, new(0, 0, 0, 4), false, "睡觉", "睡眠", "躺下", "sleep")
        { Interrupted = "睡眠已中断，你已醒来。" };
    internal static readonly IReadOnlyDictionary<string, FurnitureActivity> Washing = new Dictionary<string, FurnitureActivity> {
        ["浴缸"] = new("泡澡", 900, new(0, 0, 45, 2), true, "泡澡", "洗澡", "bath", "坐下", "sit"),
        ["洗手池"] = new("洗漱", 120, new(0, 0, 8, 0), true, "洗漱", "洗手", "洗脸", "wash")
    };

    internal static readonly (string Name, string Asset, string Category)[] Terrain = [
        ("草地", "grass", "养殖"), ("沙地", "sand-ground", "庭院"), ("石板路", "stone-path", "庭院"),
        ("木地板", "wood-floor", "地板"), ("花砖地板", "tile-floor", "地板"), ("拼接地毯", "carpet", "地毯")
    ];
}
