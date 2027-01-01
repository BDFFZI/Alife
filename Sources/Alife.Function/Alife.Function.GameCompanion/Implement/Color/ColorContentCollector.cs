using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.GameCompanion;

/// <summary>
/// 颜色内容采样器：检测区域内如有像素匹配任一颜色代称（误差范围内），
/// <see cref="Value"/> 返回最接近匹配的颜色名称；无匹配时返回 null。
/// <see cref="DebugValue"/> 返回十六进制色值。值变化时标记更新时间供防抖。
/// </summary>
[Collector(typeof(ColorContentConfig), "颜色内容",
    Ui = """
        <div class="t-specific-row"><label>检测形状</label><select data-shape="Region"></select></div>
        <div class="t-specific-row"><label>检测区域</label><span data-region="Region"></span></div>
        <div class="t-specific-row"><label>颜色值</label><div data-colors="ColorOptions"></div></div>
        """)]
public sealed class ColorContentCollector(ColorContentConfig config) : CollectorBase
{
    string? value;
    string? debugValue;

    public override CollectConfigBase Config => config;
    public override string? Value => value;
    public override string? DebugValue => debugValue;

    public override Task Update(GameContext ctx, CancellationToken ct)
    {
        string? match = ColorMatchHelper.FindMatch(ctx.Frame, config, out string? hex);
        if (config.Region.IsPoint || match != value)
            debugValue = hex;
        value = match;
        return Task.CompletedTask;
    }
}
