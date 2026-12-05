using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Alife.Function.TokenStatistics;

/// <summary>
/// 统计查询服务：基于对话记录存储（JSONL）做范围查询、分桶汇总、分页与排行。
/// 所有数字都由记录现算，不另存汇总，避免两份数据不一致。
/// 不依赖角色是否激活（见 <see cref="TokenStatisticsLocator"/>）。
/// </summary>
/// <param name="recordStore">记录存储。</param>
/// <param name="calendar">节假日日历（决定峰谷）。</param>
/// <param name="priceProfile">价格配置；为空时用内置 deepseek-flash 默认值。</param>
public sealed class TokenStatisticsService(
    ChatRecordStore recordStore,
    IHolidayCalendar calendar,
    PriceProfile? priceProfile = null)
{
    /// <summary>本服务使用的价格配置（面板上可改，改完重建服务即可生效）。</summary>
    public PriceProfile PriceProfile { get; } = priceProfile ?? PriceCalculator.CreateDefaultProfile();

    /// <summary>一个时间桶（柱状图的一根柱子）。</summary>
    public sealed record Bucket(
        DateTimeOffset Start,
        DateTimeOffset End,
        string Label,
        string FullLabel,
        int ChatCount,
        int InputTotal,
        int InputCached,
        int OutputTotal,
        double Cost,
        double InputMissCost,
        double InputHitCost,
        double OutputCost);

    /// <summary>一个统计范围内的汇总（费用按 缓存命中 / 输入未命中 / 输出 三段拆分）。</summary>
    public sealed record RangeSummary(
        int ChatCount,
        int InputTotal,
        int InputCached,
        int OutputTotal,
        double MissCost,
        double HitCost,
        double OutputCost)
    {
        /// <summary>输入侧费用（未命中 + 命中）。</summary>
        public double InputCost => MissCost + HitCost;

        public double Cost => MissCost + HitCost + OutputCost;
        public double HitRate => InputTotal > 0 ? (double)InputCached / InputTotal : 0;
        public double AverageCost => ChatCount > 0 ? Cost / ChatCount : 0;

        /// <summary>未命中 token 数。</summary>
        public int InputMissTokens => Math.Max(0, InputTotal - InputCached);
    }
    /// <summary>一条对话记录 + 标签/函数的字节占比 + 三段费用。</summary>
    public sealed record RecordView(
        ChatRecord Record,
        IReadOnlyList<WeightedName> TagWeights,
        IReadOnlyList<WeightedName> FuncWeights,
        double InputCost,
        double OutputCost,
        double MissCost,
        double HitCost,
        double HitRate,
        IReadOnlyList<string> TagNames,
        IReadOnlyList<string> FuncNames)
    {
        /// <summary>按「缓存 + 输入 + 输出」三段重算的总费用（随价格配置变化，不采用记录里存的值）。</summary>
        public double Cost => MissCost + HitCost + OutputCost;

        /// <summary>这条记录的输入侧是否含该标签。</summary>
        public bool HasTag(string name)
            => TagWeights.Any(weight => string.Equals(weight.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>这条记录的输出侧是否含该函数。</summary>
        public bool HasFunc(string name)
            => FuncWeights.Any(weight => string.Equals(weight.Name, name, StringComparison.OrdinalIgnoreCase));
    }
    /// <summary>排行中的一行：所属侧（输入或输出）的 token 与费用，按字节占比分摊。</summary>
    public sealed record RankRow(
        string Name,
        int ChatCount,
        long CachedTokens,
        long InputMissTokens,
        long OutputTokens,
        double HitCost,
        double MissCost,
        double OutputCost)
    {
        /// <summary>该行总花费（标签行为输入侧，函数行为输出侧）。</summary>
        public double Cost => HitCost + MissCost + OutputCost;

        /// <summary>输入合计（缓存命中 + 未命中）。</summary>
        public long InputTokens => CachedTokens + InputMissTokens;
    }


    /// <summary>某个标签/函数在这条消息里的字节数和占比（占比 = 自身字节 ÷ 该侧总字节）。</summary>
    public sealed record WeightedName(string Name, double Weight, int Bytes);

    /// <summary>某一天的命中率表现（给"优化目标"找依据用）。</summary>
    public sealed record HitRateTarget(double Rate, DateTime Day, int SampleCount);

    /// <summary>后台加载进度：阶段文案 + 0~1 的完成比例。</summary>
    public sealed record LoadProgress(string Stage, double Fraction);

    /// <summary>一次完整加载的结果；Views 覆盖当前区间与同长度对比区间。</summary>
    public sealed record LoadResult(
        IReadOnlyList<RecordView> Views,
        IReadOnlyList<string> KnownNames,
        IReadOnlyList<string> ParameterizedBaseNames,
        HitRateTarget? HitRateTarget);

    /// <summary>没有可用标签/函数时的归类名，代表"这段内容就是纯文本"。</summary>
    public const string NoDominantName = "生文本";

    /// <summary>思考内容的归类名：AI 侧独立一段，与函数一起按 UTF-8 字节占比分摊输出侧。</summary>
    public const string ThinkingName = "思考";

    /// <summary>
    /// 取范围内记录（时间升序），算出每个标签/函数在这条记录里的**字节占比**与三段费用。
    /// 不再挑"主导"：一条消息里出现的每个标签/函数都按自己的字节占比分摊这条记录的 token 与费用。
    /// 标签/函数的字节数一律在读取时由原文重新解析，因此老记录也会套用新的字节口径。
    /// </summary>
    public IReadOnlyList<RecordView> QueryRecords(DateTimeOffset from, DateTimeOffset to, TagFilter filter)
    {
        IReadOnlyList<ChatRecord> records = recordStore.ReadRange(from, to);
        List<RecordView> views = new(records.Count);
        foreach (ChatRecord record in records)
        {
            IReadOnlyList<MarkupHit> tags = MarkupParser.ParseUserTags(record.UserMessage);
            IReadOnlyList<MarkupHit> funcs = MarkupParser.ParseAiFunctions(record.AiMessage);
            views.Add(CreateView(record, tags, funcs, filter));
        }
        return views;
    }

    /// <summary>
    /// 一次读取当前区间、对比区间与命中率回看区间；viewFrom 是当前区间与对比区间的共同起点。
    /// 所有区间共用同一批记录和标签解析结果，避免为筛选面板、基线、目标值重复读盘。
    /// </summary>
    public LoadResult LoadReport(
        DateTimeOffset from,
        DateTimeOffset to,
        DateTimeOffset viewFrom,
        DateTimeOffset targetFrom,
        TagFilter filter,
        int targetMinSamples,
        CancellationToken cancellationToken,
        IProgress<LoadProgress>? progress = null)
    {
        DateTimeOffset readFrom = viewFrom < targetFrom ? viewFrom : targetFrom;
        IProgress<double>? readProgress = progress is null
            ? null
            : new Progress<double>(fraction => progress.Report(new LoadProgress("读取记录", fraction * 0.55)));
        IReadOnlyList<ChatRecord> records = recordStore.ReadRange(readFrom, to, cancellationToken, readProgress);

        List<RecordView> views = new(records.Count);
        List<ChatRecord> targetRecords = new();
        HashSet<string> knownNames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> parameterizedNames = new(StringComparer.OrdinalIgnoreCase);
        bool hasThinking = false;

        progress?.Report(new LoadProgress("解析标签与函数", 0.55));
        for (int i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ChatRecord record = records[i];
            if (record.Time >= viewFrom && record.Time < to)
            {
                IReadOnlyList<MarkupHit> tags = MarkupParser.ParseUserTags(record.UserMessage);
                IReadOnlyList<MarkupHit> funcs = MarkupParser.ParseAiFunctions(record.AiMessage);
                views.Add(CreateView(record, tags, funcs, filter));

                if (record.Time >= from)
                {
                    AddNames(tags, filter, knownNames, parameterizedNames);
                    AddNames(funcs, filter, knownNames, parameterizedNames);
                    if (string.IsNullOrWhiteSpace(record.AiThinking) == false)
                        hasThinking = true;
                }
            }

            if (record.Time >= targetFrom && record.Time < from)
                targetRecords.Add(record);

            if (i % 64 == 0 || i + 1 == records.Count)
            {
                double fraction = records.Count == 0 ? 0.95 : 0.55 + 0.4 * (i + 1) / records.Count;
                progress?.Report(new LoadProgress("解析标签与函数", fraction));
            }
        }

        if (hasThinking)
            knownNames.Add(ThinkingName);

        progress?.Report(new LoadProgress("汇总命中率", 0.97));
        HitRateTarget? hitRateTarget = FindBestDailyHitRate(targetRecords, targetMinSamples);
        progress?.Report(new LoadProgress("完成", 1));

        return new LoadResult(
            views,
            [.. knownNames.OrderBy(name => name, StringComparer.Ordinal)],
            [.. parameterizedNames.OrderBy(name => name, StringComparer.Ordinal)],
            hitRateTarget);
    }

    /// <summary>
    /// 把单条消息里的若干"出现"合并成 名字 → 字节占比。
    /// 被过滤的名字不参与分摊；如果一个名字都没剩下，就把整段内容记为「生文本」，保证分摊总量守恒。
    /// </summary>
    /// <summary>
    /// AI 侧的分摊：把「思考」当成独立一段，与回复里的函数一起按 UTF-8 字节占比归一；
    /// 函数覆盖不到的回复正文记为「生文本」，保证输出侧分摊守恒。
    /// 注意：「思考」是回复之外的独立内容，算"剩余正文"时不能拿它去抵扣回复长度。
    /// </summary>
    static IReadOnlyList<WeightedName> BuildAiWeights(
        IReadOnlyList<MarkupHit> funcs, TagFilter filter, string aiMessage, string? aiThinking)
    {
        Dictionary<string, int> bytesByName = new(StringComparer.OrdinalIgnoreCase);

        foreach (MarkupHit hit in funcs)
        {
            string name = filter.Normalize(hit.Name);
            if (filter.IsExcluded(name))
                continue;
            bytesByName[name] = bytesByName.TryGetValue(name, out int existing)
                ? existing + hit.Bytes
                : hit.Bytes;
        }

        int messageBytes = MarkupParser.Utf8Bytes(aiMessage);
        int covered = funcs.Sum(hit => hit.Bytes);
        if (messageBytes > covered && filter.IsExcluded(NoDominantName) == false)
        {
            int rest = messageBytes - covered;
            bytesByName[NoDominantName] = bytesByName.TryGetValue(NoDominantName, out int existing) ? existing + rest : rest;
        }

        if (string.IsNullOrWhiteSpace(aiThinking) == false && filter.IsExcluded(ThinkingName) == false)
            bytesByName[ThinkingName] = MarkupParser.Utf8Bytes(aiThinking);

        if (bytesByName.Count == 0)
            return [];

        int total = bytesByName.Values.Sum();
        if (total <= 0)
            return [];

        return [.. bytesByName
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new WeightedName(pair.Key, (double)pair.Value / total, pair.Value))];
    }

    static IReadOnlyList<WeightedName> BuildWeights(IReadOnlyList<MarkupHit> hits, TagFilter filter, int messageBytes)
    {
        Dictionary<string, int> bytesByName = new(StringComparer.OrdinalIgnoreCase);
        foreach (MarkupHit hit in hits)
        {
            string name = filter.Normalize(hit.Name);
            if (filter.IsExcluded(name))
                continue;
            bytesByName[name] = bytesByName.TryGetValue(name, out int existing)
                ? existing + hit.Bytes
                : hit.Bytes;
        }

        if (bytesByName.Count == 0)
            return messageBytes > 0 ? [new WeightedName(NoDominantName, 1, messageBytes)] : [];

        // 标签片段之外还有正文（例如消息以正文开头）时，剩余字节记到「生文本」，
        // 让该维度覆盖整条消息；这样跨维度合并占比才能保证合计 100%。
        int covered = hits.Sum(hit => hit.Bytes);   // 标签覆盖的字节（含被排除的），排除只是不计入名字，不当成正文
        if (messageBytes > covered && filter.IsExcluded(NoDominantName) == false)
        {
            int rest = messageBytes - covered;
            bytesByName[NoDominantName] = bytesByName.TryGetValue(NoDominantName, out int existing) ? existing + rest : rest;
        }

        int total = bytesByName.Values.Sum();
        if (total <= 0)
            return messageBytes > 0 ? [new WeightedName(NoDominantName, 1, messageBytes)] : [];

        return [.. bytesByName
            .OrderByDescending(pair => pair.Value)
            .Select(pair => new WeightedName(pair.Key, (double)pair.Value / total, pair.Value))];
    }

    /// <summary>
    /// 历史最佳命中率目标：在给定观察窗口内按"天"聚合，取样本足够的那些日子里命中率最高的一天。
    /// 用来给"缓存优化空间"一个**有出处的目标值**，而不是拍一个固定百分比。
    /// </summary>
    public HitRateTarget? BestDailyHitRate(DateTimeOffset from, DateTimeOffset to, int minSamples)
    {
        IReadOnlyList<ChatRecord> records = recordStore.ReadRange(from, to);
        return FindBestDailyHitRate(records, minSamples);
    }

    static HitRateTarget? FindBestDailyHitRate(IReadOnlyList<ChatRecord> records, int minSamples)
    {
        if (records.Count == 0)
            return null;

        HitRateTarget? best = null;
        foreach (IGrouping<DateTime, ChatRecord> day in records.GroupBy(record => record.Time.Date))
        {
            if (day.Count() < minSamples)
                continue;

            long input = day.Sum(record => (long)record.InputTotal);
            long cached = day.Sum(record => (long)record.InputCached);
            if (input <= 0)
                continue;

            double rate = (double)cached / input;
            if (best is null || rate > best.Rate)
                best = new HitRateTarget(rate, day.Key, day.Count());
        }

        return best;
    }

    RecordView CreateView(
        ChatRecord record,
        IReadOnlyList<MarkupHit> tags,
        IReadOnlyList<MarkupHit> funcs,
        TagFilter filter)
    {
        UnitPrices prices = PriceProfile.PricesAt(record.Time.DateTime, calendar);
        int missTokens = Math.Max(0, record.InputTotal - record.InputCached);
        double missCost = missTokens / 1_000_000d * prices.InputMissPerM;
        double hitCost = record.InputCached / 1_000_000d * prices.InputHitPerM;
        double outputCost = record.OutputTotal / 1_000_000d * prices.OutputPerM;

        return new RecordView(
            record,
            BuildWeights(tags, filter, MarkupParser.Utf8Bytes(record.UserMessage)),
            BuildAiWeights(funcs, filter, record.AiMessage, record.AiThinking),
            hitCost + missCost,
            outputCost,
            missCost,
            hitCost,
            record.InputTotal > 0 ? (double)record.InputCached / record.InputTotal : 0,
            [.. tags.Select(hit => hit.Name).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. funcs.Select(hit => hit.Name).Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    static void AddNames(
        IReadOnlyList<MarkupHit> hits,
        TagFilter filter,
        HashSet<string> knownNames,
        HashSet<string> parameterizedNames)
    {
        foreach (MarkupHit hit in hits)
        {
            knownNames.Add(filter.Normalize(hit.Name));
            if (hit.Name.IndexOfAny(['(', '（']) >= 0)
                parameterizedNames.Add(TagFilter.BaseNameOf(hit.Name));
        }
    }

    /// <summary>范围汇总。</summary>
    public RangeSummary Summarize(DateTimeOffset from, DateTimeOffset to)
    {
        IReadOnlyList<ChatRecord> records = recordStore.ReadRange(from, to);
        PriceProfile profile = PriceProfile;

        double missCost = 0;
        double hitCost = 0;
        double outputCost = 0;
        foreach (ChatRecord record in records)
        {
            UnitPrices prices = profile.PricesAt(record.Time.DateTime, calendar);
            int miss = Math.Max(0, record.InputTotal - record.InputCached);
            missCost += miss / 1_000_000d * prices.InputMissPerM;
            hitCost += record.InputCached / 1_000_000d * prices.InputHitPerM;
            outputCost += record.OutputTotal / 1_000_000d * prices.OutputPerM;
        }

        return new RangeSummary(
            records.Count,
            records.Sum(record => record.InputTotal),
            records.Sum(record => record.InputCached),
            records.Sum(record => record.OutputTotal),
            missCost,
            hitCost,
            outputCost);
    }

    /// <summary>
    /// 按时间分桶（柱状图）。桶宽由调用方决定：天→按小时，周/月→按天。
    /// 没有记录的桶也输出，保证横轴连续。
    /// </summary>
    public IReadOnlyList<Bucket> Bucketize(DateTimeOffset from, DateTimeOffset to, TimeSpan bucketWidth, BucketLabelMode labelMode)
    {
        IReadOnlyList<ChatRecord> records = recordStore.ReadRange(from, to);
        List<Bucket> buckets = new();

        for (DateTimeOffset start = from; start < to; start += bucketWidth)
        {
            DateTimeOffset end = start + bucketWidth;
            List<ChatRecord> slice = records.Where(record => record.Time >= start && record.Time < end).ToList();

            // 把费用按"未命中输入 / 命中输入 / 输出"拆开，供柱状图切换到价格口径
            PriceProfile profile = PriceProfile;
            double missCost = 0;
            double hitCost = 0;
            double outCost = 0;
            foreach (ChatRecord record in slice)
            {
                UnitPrices prices = profile.PricesAt(record.Time.DateTime, calendar);
                int miss = Math.Max(0, record.InputTotal - record.InputCached);
                missCost += miss / 1_000_000d * prices.InputMissPerM;
                hitCost += record.InputCached / 1_000_000d * prices.InputHitPerM;
                outCost += record.OutputTotal / 1_000_000d * prices.OutputPerM;
            }

            buckets.Add(new Bucket(
                start,
                end,
                FormatLabel(start, labelMode),
                start.ToString("MM-dd HH:mm") + " ~ " + end.ToString("MM-dd HH:mm"),
                slice.Count,
                slice.Sum(record => record.InputTotal),
                slice.Sum(record => record.InputCached),
                slice.Sum(record => record.OutputTotal),
                missCost + hitCost + outCost,
                missCost,
                hitCost,
                outCost));
        }
        return buckets;
    }

    /// <summary>
    /// 按给定的记录集合分桶：下钻（标签/函数筛选）或拖动记录区间后，图表只看这部分数据。
    /// 费用直接用记录视图里已算好的三段，避免重复计价。
    /// </summary>
    public IReadOnlyList<Bucket> Bucketize(
        IReadOnlyList<RecordView> views,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeSpan bucketWidth,
        BucketLabelMode labelMode)
    {
        List<Bucket> buckets = new();
        if (bucketWidth <= TimeSpan.Zero || to <= from)
            return buckets;

        for (DateTimeOffset start = from; start < to; start += bucketWidth)
        {
            DateTimeOffset end = start + bucketWidth;
            List<RecordView> slice = [.. views.Where(view => view.Record.Time >= start && view.Record.Time < end)];

            buckets.Add(new Bucket(
                start,
                end,
                FormatLabel(start, labelMode),
                start.ToString("MM-dd HH:mm") + " ~ " + end.ToString("MM-dd HH:mm"),
                slice.Count,
                slice.Sum(view => view.Record.InputTotal),
                slice.Sum(view => view.Record.InputCached),
                slice.Sum(view => view.Record.OutputTotal),
                slice.Sum(view => view.Cost),
                slice.Sum(view => view.MissCost),
                slice.Sum(view => view.HitCost),
                slice.Sum(view => view.OutputCost)));
        }
        return buckets;
    }

    /// <summary>按标签聚合排行：只分摊输入侧 token / 费用。</summary>
    public IReadOnlyList<RankRow> RankByTags(IReadOnlyList<RecordView> views)
        => Rank(views, view => view.TagWeights, inputSide: true);

    /// <summary>按函数聚合排行：只分摊输出侧 token / 费用。</summary>
    public IReadOnlyList<RankRow> RankByFunctions(IReadOnlyList<RecordView> views)
        => Rank(views, view => view.FuncWeights, inputSide: false);

    IReadOnlyList<RankRow> Rank(
        IReadOnlyList<RecordView> views,
        Func<RecordView, IReadOnlyList<WeightedName>> selector,
        bool inputSide)
    {
        Dictionary<string, Accumulator> map = new(StringComparer.OrdinalIgnoreCase);

        foreach (RecordView view in views)
        {
            IReadOnlyList<WeightedName> weights = selector(view);
            if (weights.Count == 0)
                continue;

            int missTokens = Math.Max(0, view.Record.InputTotal - view.Record.InputCached);

            foreach (WeightedName weight in weights)
            {
                if (map.TryGetValue(weight.Name, out Accumulator? acc) == false)
                {
                    acc = new Accumulator();
                    map[weight.Name] = acc;
                }

                // 出现次数：这条对话里出现过就算一次（同名多次只算一次）
                acc.ChatCount++;

                // 标签只解释输入侧、函数只解释输出侧；两表相加才是整笔花费，
                // 同一段记忆的读取（记忆存档）与写入（Memorize）不会在两边各摊一次全额。
                if (inputSide)
                {
                    acc.CachedTokens += view.Record.InputCached * weight.Weight;
                    acc.MissTokens += missTokens * weight.Weight;
                    acc.HitCost += view.HitCost * weight.Weight;
                    acc.MissCost += view.MissCost * weight.Weight;
                }
                else
                {
                    acc.OutputTokens += view.Record.OutputTotal * weight.Weight;
                    acc.OutputCost += view.OutputCost * weight.Weight;
                }
            }
        }

        return [.. map
            .Select(pair => new RankRow(
                pair.Key,
                pair.Value.ChatCount,
                (long)Math.Round(pair.Value.CachedTokens),
                (long)Math.Round(pair.Value.MissTokens),
                (long)Math.Round(pair.Value.OutputTokens),
                pair.Value.HitCost,
                pair.Value.MissCost,
                pair.Value.OutputCost))
            .OrderByDescending(row => row.Cost)
            .ThenByDescending(row => row.ChatCount)];
    }

    /// <summary>分摊累加器（用 double 累加，最后再取整）。</summary>
    sealed class Accumulator
    {
        public int ChatCount;
        public double CachedTokens;
        public double MissTokens;
        public double OutputTokens;
        public double HitCost;
        public double MissCost;
        public double OutputCost;
    }

    static string FormatLabel(DateTimeOffset start, BucketLabelMode mode) => mode switch
    {
        BucketLabelMode.Hour => start.ToString("HH时"),
        BucketLabelMode.Day => start.ToString("MM-dd"),
        _ => start.ToString("MM-dd HH:mm"),
    };
}

/// <summary>柱状图横轴标签的粒度。</summary>
public enum BucketLabelMode
{
    Hour,
    Day,
    Minute,
}
