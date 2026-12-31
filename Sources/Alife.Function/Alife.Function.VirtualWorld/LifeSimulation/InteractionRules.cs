using System;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record Harvest(int Seconds, int Minimum, int Maximum)
{
    internal int Roll() => Random.Shared.Next(Minimum, Maximum + 1);
}

// 玩法和结算示例见同目录 README.md。恢复值顺序为饱食、水分、清洁、精力。
internal static partial class InteractionRules
{
    internal const int DaySeconds = 24 * 60 * 60;
    internal const string Manure = "粪便";
    internal const int CareWarningSeconds = 2 * 3600;

    internal static void RequireHeavyWork(WorldNeeds needs)
    {
        if (needs.Satiety == 0) throw new InvalidOperationException("饱食为0，请先吃东西。");
        if (needs.Hydration == 0) throw new InvalidOperationException("水分为0，请先喝水。");
        if (needs.Energy < 1) throw new InvalidOperationException("精力不足，请先休息。");
    }

    internal static WorldNeeds SpendEnergy(WorldNeeds needs, int energy)
    {
        if (needs.Energy < energy) throw new InvalidOperationException("精力不足，请先休息。");
        return needs with { Energy = needs.Energy - energy };
    }

    internal static Func<WorldNeeds, WorldNeeds>? HeavyWorkCost(int energy) => energy == 0 ? null : needs => {
        RequireHeavyWork(needs);
        return SpendEnergy(needs, energy);
    };
}
