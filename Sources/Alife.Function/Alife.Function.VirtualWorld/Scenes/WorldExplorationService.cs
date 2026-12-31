using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("你前往指定世界，不切换用户视角。桌宠仅与用户同世界时可见，跨世界不影响聊天。落点 x,y 可选（0~1），同世界操作会自动走近。")]
    public async Task WorldTravel(string worldId, double x = .5, double y = .5)
    {
        WorldPlatform platform = WorldPlatform.Current;
        await platform.NavigateAsync(Character.Name, worldId, x, y);
        interactor.Poke(ReportPresence(platform));
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查用户视角、桌宠显隐和你所在场景的实体编号。省略 tag 查全部，指定单个标签精确筛选。details=true 含状态和坐标。")]
    public void WorldStatus(string tag = "", bool details = false)
    {
        WorldPlatform platform = WorldPlatform.Current;
        string world = platform.GetCharacter(Character.Name).WorldId;
        WorldDrop[] drops = platform.Drops.Where(d => d.WorldId == world).ToArray();
        IEnumerable<string> objects = drops.Where(d => platform.MatchesTag(d.Name, tag))
            .Select(d => details
                ? FormattableString.Invariant($"{WorldPlatform.ShortId(d.Id)} {platform.Describe(d)} ({d.X:0.######},{d.Y:0.######})")
                : $"{WorldPlatform.ShortId(d.Id)} {d.Name}{(d.Quantity == 1 ? "" : $"×{d.Quantity}")}");
        string worlds = string.Join("、", platform.Worlds.Select(w => $"{w.Key}={w.Value}"));
        string result = platform.DescribeMatches(tag, string.Join("；", objects), drops.Select(d => d.Name));
        interactor.Poke($"{ReportPresence(platform)}\n世界 {worlds}\n场景（共{drops.Length}个实体） 编号 物品\n{result}");
    }
}
