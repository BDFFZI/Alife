namespace Alife.Function.LifeSimulation;

internal sealed record FishingSpot(string Name, string[] Rod, string[] Net, string? WorldId = null)
{
    internal bool Supports(string worldId) => WorldId == null || WorldId == worldId;
}

internal static partial class InteractionRules
{
    internal static readonly FurnitureActivity Fishing = new("垂钓", 30 * 60, new(0, 0, 0, 0), true, "钓鱼", "fishing", "坐下", "sit")
        { RequiredTool = "鱼竿", EnergyCost = 1, AdvancesOffline = false, Interrupted = "垂钓已暂停，可用鱼竿继续。" };
    internal const int NetSeconds = 60 * 60;

    // 钓点、鱼竿鱼获、渔网鱼获、限定场景
    internal static readonly FishingSpot[] FishingSpots = [
        new("鱼塘", ["鲤鱼", "鲫鱼", "草鱼", "鲶鱼", "虹鳟鱼", "金鱼"], ["虾", "鲫鱼"]),
        new("海钓浮漂", ["三文鱼", "金枪鱼", "鳕鱼", "比目鱼", "海鲈鱼", "沙丁鱼", "热带鱼"],
            ["虾", "龙虾", "章鱼", "鱿鱼", "海马"], Coast.SceneId)
    ];
}
