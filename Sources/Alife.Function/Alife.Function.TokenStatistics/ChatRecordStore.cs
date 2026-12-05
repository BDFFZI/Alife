using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace Alife.Function.TokenStatistics;

/// <summary>
/// 对话记录的按月 JSONL 存储。目录：{recordsFolder}\YYYY-MM.jsonl，每行一条 ChatRecord。
/// 按月分文件，便于 90 天过期时整月删除，也便于分页时只读需要的月份。
/// 超过保留期的整月文件在写入前自动清理。
/// </summary>
public sealed class ChatRecordStore
{
    public const int DefaultRetentionDays = 90;

    static readonly JsonSerializerOptions JsonOptions = new() {
        WriteIndented = false,
        PropertyNamingPolicy = null,
    };

    readonly string recordsFolder;
    readonly int retentionDays;

    /// <param name="recordsFolder">本角色的记录目录（如 Storage\Character\真央\TokenStatistics\records）。</param>
    /// <param name="retentionDays">保留天数，默认 90。</param>
    public ChatRecordStore(string recordsFolder, int retentionDays = DefaultRetentionDays)
    {
        this.recordsFolder = recordsFolder;
        this.retentionDays = retentionDays;
    }

    /// <summary>追加一条记录到其所属月份的文件，并清理过期月份。</summary>
    public void Append(ChatRecord record)
    {
        Directory.CreateDirectory(recordsFolder);
        string line = JsonSerializer.Serialize(record, JsonOptions);
        File.AppendAllText(MonthFilePath(record.Time), line + Environment.NewLine);
        PruneExpired(DateTimeOffset.Now);
    }

    /// <summary>读取时间范围内的所有记录（按时间升序）。范围按北京时间的日期边界解释。</summary>
    public IReadOnlyList<ChatRecord> ReadRange(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default,
        IProgress<double>? progress = null)
    {
        List<ChatRecord> result = new();
        List<string> files = [.. MonthFilesBetween(from, to)];
        long totalBytes = files.Sum(file => new FileInfo(file).Length);
        long completedBytes = 0;
        int lastPercent = -1;

        foreach (string file in files)
        {
            long fileBytes = new FileInfo(file).Length;
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader reader = new(stream);
            while (reader.ReadLine() is { } line)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                ChatRecord? record = JsonSerializer.Deserialize<ChatRecord>(line, JsonOptions);
                if (record != null && record.Time >= from && record.Time < to)
                    result.Add(record);

                int percent = totalBytes == 0
                    ? 100
                    : (int)((completedBytes + Math.Min(stream.Position, fileBytes)) * 100 / totalBytes);
                if (percent == lastPercent)
                    continue;
                lastPercent = percent;
                progress?.Report(percent / 100d);
            }

            completedBytes += fileBytes;
            progress?.Report(totalBytes == 0 ? 1 : (double)completedBytes / totalBytes);
        }

        progress?.Report(1);
        return result.OrderBy(record => record.Time).ToList();
    }

    /// <summary>最近一条记录的日期；没有任何记录时返回 null。</summary>
    public DateTime? LatestRecordDate()
    {
        if (Directory.Exists(recordsFolder) == false)
            return null;

        foreach (string file in Directory.GetFiles(recordsFolder, "*.jsonl")
            .OrderByDescending(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal))
        {
            string? lastLine = null;
            using (FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new(stream))
            {
                while (reader.ReadLine() is { } line)
                {
                    if (string.IsNullOrWhiteSpace(line) == false)
                        lastLine = line;
                }
            }

            if (lastLine is null)
                continue;

            ChatRecord? record = JsonSerializer.Deserialize<ChatRecord>(lastLine, JsonOptions);
            if (record is not null)
                return record.Time.Date;
        }

        return null;
    }

    /// <summary>删除早于保留期起点所在月份之前的所有月文件。保留期内的整月保留，不做行级截断。</summary>
    public void PruneExpired(DateTimeOffset now)
    {
        if (Directory.Exists(recordsFolder) == false)
            return;

        DateTimeOffset cutoff = now.AddDays(-retentionDays);
        string cutoffMonthKey = MonthKey(cutoff);

        foreach (string file in Directory.GetFiles(recordsFolder, "*.jsonl"))
        {
            string monthKey = Path.GetFileNameWithoutExtension(file);
            // 文件名为 YYYY-MM，字典序即时间序；严格早于截止月的整月删除
            if (string.CompareOrdinal(monthKey, cutoffMonthKey) < 0)
                File.Delete(file);
        }
    }

    string MonthFilePath(DateTimeOffset time) => Path.Combine(recordsFolder, MonthKey(time) + ".jsonl");

    static string MonthKey(DateTimeOffset time) => time.ToString("yyyy-MM");

    IEnumerable<string> MonthFilesBetween(DateTimeOffset from, DateTimeOffset to)
    {
        if (Directory.Exists(recordsFolder) == false)
            yield break;

        string fromKey = MonthKey(from);
        string toKey = MonthKey(to);
        foreach (string file in Directory.GetFiles(recordsFolder, "*.jsonl").OrderBy(path => path, StringComparer.Ordinal))
        {
            string monthKey = Path.GetFileNameWithoutExtension(file);
            if (string.CompareOrdinal(monthKey, fromKey) >= 0 && string.CompareOrdinal(monthKey, toKey) <= 0)
                yield return file;
        }
    }
}
