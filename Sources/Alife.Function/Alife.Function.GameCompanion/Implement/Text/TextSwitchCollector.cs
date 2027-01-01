using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.GameCompanion;

/// <summary>
/// 文本开关采样器：OCR 识别指定区域，当识别内容满足匹配要求时输出 "true"，否则输出 "false"。
/// <see cref="Value"/> 恒为 "true"（匹配）或 "false"（不匹配）的布尔状态；
/// 状态翻转时标记更新时间供防抖，框架据状态变化推送。
/// </summary>
[Collector(typeof(TextSwitchConfig), "文本开关",
    Ui = """
        <div class="t-specific-row"><label>OCR 区域</label><span data-region="Region"></span></div>
        <div class="t-specific-row"><label>匹配要求</label><input data-regex="RegexFilter" placeholder="匹配时输出 true，如 开始" /></div>
        """)]
public sealed class TextSwitchCollector(TextSwitchConfig config) : CollectorBase
{
    bool matched;
    string lastRawOcr = "";

    public override CollectConfigBase Config => config;
    public override string? Value => matched ? "true" : "false";
    public override string? DebugValue => lastRawOcr.Length == 0 ? null : lastRawOcr;

    public override async Task Update(GameContext ctx, CancellationToken ct)
    {
        string? normalized = ctx.Frame == null ? null : await ctx.Frame.RecognizeAsync(ctx.Ocr, config.Region, ct);
        if (normalized == null)
        {
            lastRawOcr = "";
            matched = false;
            return;
        }

        lastRawOcr = normalized;

        bool nowMatched = false;
        if (!string.IsNullOrWhiteSpace(config.RegexFilter))
        {
            try
            {
                nowMatched = System.Text.RegularExpressions.Regex.Match(normalized, config.RegexFilter).Success;
            }
            catch (System.ArgumentException) { }
        }
        else if (normalized.Length > 0)
        {
            nowMatched = true;
        }

        matched = nowMatched;
    }
}
