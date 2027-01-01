using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.GameCompanion;

/// <summary>
/// 颜色开关采样器：检测区域内如有像素匹配任一颜色代称（误差范围内），
/// <see cref="Value"/> 匹配时输出 "true"，否则输出 "false"。
/// 状态变化时标记更新时间供防抖。
/// </summary>
[Collector(typeof(ColorSwitchConfig), "颜色开关",
    Ui = """
        <div class="t-specific-row"><label>检测形状</label><select data-shape="Region"></select></div>
        <div class="t-specific-row"><label>检测区域</label><span data-region="Region"></span></div>
        <div class="t-specific-row"><label>目标颜色</label><div data-colors="ColorOptions"></div></div>
        """)]
public sealed class ColorSwitchCollector(ColorSwitchConfig config) : CollectorBase
{
    bool matched;
    string? debugColor;

    public override CollectConfigBase Config => config;
    public override string? Value => matched ? "true" : "false";
    public override string? DebugValue => config.Region.IsPoint ? debugColor : Value;

    public override Task Update(GameContext ctx, CancellationToken ct)
    {
        matched = ColorMatchHelper.FindMatch(ctx.Frame, config, out debugColor) != null;
        return Task.CompletedTask;
    }
}
