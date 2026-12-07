using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;

namespace Alife.Function.AIModelUtility;

/// <summary>Download ModelScope assets into a shared cache.</summary>
public static class ModelDownloader
{
    const int MaxParallelSegments = 4;
    const long SegmentBytes = 16 * 1024 * 1024;
    const int MaxRetries = 5;

    public static string ModelScopeModelPath { get; } = Path.Combine(AlifePath.RuntimeFolderPath, "Models");

    static readonly SemaphoreSlim DownloadGate = new(1, 1);
    static readonly HttpClient DownloadClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(15);

    static ModelDownloader()
    {
        DownloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("Alife-ModelDownloader/1.0");
    }

    public static string EnsureModelExisting(IAlifeApplication alifeApplication, string modelId, string? targetFile = null)
        => Task.Run(() => EnsureModelExistingAsync(alifeApplication, modelId, targetFile)).GetAwaiter().GetResult();

    // alifeApplication 保留用于兼容已有插件调用，下载不再依赖 Python。
    public static async Task<string> EnsureModelExistingAsync(IAlifeApplication alifeApplication, string modelId,
        string? targetFile = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(modelId) || modelId.Split('/').Length != 2 ||
            modelId.Contains("..") || modelId.IndexOfAny(['\\', ':']) >= 0)
            throw new ArgumentException("模型 ID 必须为 owner/name。", nameof(modelId));
        string localPath = Path.GetFullPath(Path.Combine(ModelScopeModelPath, modelId.Replace(".", "___")));
        string checkFile = Path.GetFullPath(Path.Combine(localPath, targetFile ?? "README.md"));
        if (!checkFile.StartsWith(localPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("模型文件必须位于模型目录内。", nameof(targetFile));
        await DownloadGate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(checkFile))
            {
                Directory.CreateDirectory(localPath);
                await DownloadAsync(modelId, localPath, targetFile, cancellationToken);
            }
            if (!File.Exists(checkFile))
                throw new FileNotFoundException("模型下载不完整，缺少所需文件。", checkFile);
            return targetFile != null ? checkFile : localPath;
        }
        finally
        {
            DownloadGate.Release();
        }
    }

    static async Task DownloadAsync(string modelId, string localPath, string? targetFile,
        CancellationToken cancellationToken)
    {
        string listUrl = AlifeMirror.TransformUrl(
            $"https://www.modelscope.cn/api/v1/models/{modelId}/repo/files?Revision=master&Recursive=true");
        using JsonDocument document = JsonDocument.Parse(await DownloadClient.GetStringAsync(listUrl, cancellationToken));
        List<(string Path, long Size)> files = [];
        foreach (JsonElement file in document.RootElement.GetProperty("Data").GetProperty("Files").EnumerateArray())
        {
            if (file.GetProperty("Type").GetString() != "blob")
                continue;
            string path = file.GetProperty("Path").GetString()!;
            if (targetFile != null && path != targetFile)
                continue;
            files.Add((path, file.GetProperty("Size").GetInt64()));
        }
        if (files.Count == 0)
            throw new FileNotFoundException($"模型 {modelId} 中找不到文件 {targetFile ?? "任何文件"}。");

        foreach ((string path, long size) in files)
        {
            string destination = Path.GetFullPath(Path.Combine(localPath, path.Replace('/', Path.DirectorySeparatorChar)));
            if (!destination.StartsWith(localPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException($"模型文件路径非法：{path}");
            if (File.Exists(destination) && new FileInfo(destination).Length == size)
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await DownloadFileAsync(modelId, path, size, destination, cancellationToken);
        }
        AlifeLog.LogInformation($"模型 {modelId} 下载完成。");
    }

    static async Task DownloadFileAsync(string modelId, string path, long size, string destination,
        CancellationToken cancellationToken)
    {
        string url = AlifeMirror.TransformUrl(
            $"https://www.modelscope.cn/api/v1/models/{modelId}/repo?Revision=master&FilePath={Uri.EscapeDataString(path)}");
        string temporaryPath = destination + ".part";
        long prefixLength = File.Exists(temporaryPath) ? new FileInfo(temporaryPath).Length : 0;
        if (prefixLength > size)
        {
            File.Delete(temporaryPath);
            prefixLength = 0;
        }
        if (size > 0 && prefixLength == size)
        {
            File.Move(temporaryPath, destination, true);
            return;
        }

        AlifeLog.LogInformation($"正在下载模型 {modelId} 的 {path}（{ToMegabytes(size):F1} MB）...");
        long downloaded = prefixLength;
        long lastDownloaded = prefixLength;
        long nextReport = prefixLength + 1024 * 1024;
        int lastPercent = -1;
        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan lastReportTime = TimeSpan.Zero;
        Lock progressLock = new();

        void ReportProgress(int bytes)
        {
            lock (progressLock)
            {
                downloaded += bytes;
                TimeSpan elapsed = stopwatch.Elapsed;
                if (downloaded < nextReport && elapsed - lastReportTime < TimeSpan.FromSeconds(1) &&
                    (size <= 0 || downloaded < size))
                    return;
                LogProgress(modelId, path, downloaded, lastDownloaded, size, elapsed - lastReportTime,
                    ref lastPercent);
                lastDownloaded = downloaded;
                lastReportTime = elapsed;
                nextReport = downloaded + 1024 * 1024;
            }
        }

        long remaining = size - prefixLength;
        if (size <= 0 || remaining <= SegmentBytes)
        {
            await DownloadRangeAsync(url, temporaryPath, 0, size, false, ReportProgress, cancellationToken);
        }
        else
        {
            int segmentCount = remaining > 4 * SegmentBytes ? MaxParallelSegments : 2;
            long segmentLength = (remaining + segmentCount - 1) / segmentCount;
            string[] segmentPaths = new string[segmentCount];
            Task[] tasks = new Task[segmentCount];
            for (int index = 0; index < segmentCount; index++)
            {
                long start = prefixLength + index * segmentLength;
                long end = Math.Min(size, start + segmentLength);
                string segmentPath = $"{temporaryPath}.{index}";
                segmentPaths[index] = segmentPath;
                if (File.Exists(segmentPath))
                    downloaded += Math.Min(new FileInfo(segmentPath).Length, end - start);
                tasks[index] =
                    DownloadRangeAsync(url, segmentPath, start, end, true, ReportProgress, cancellationToken);
            }
            await Task.WhenAll(tasks);

            await using (FileStream output =
                         new(temporaryPath, FileMode.Append, FileAccess.Write, FileShare.None, 81920, true))
            {
                foreach (string segmentPath in segmentPaths)
                {
                    await using (FileStream input = File.OpenRead(segmentPath))
                        await input.CopyToAsync(output, cancellationToken);
                    File.Delete(segmentPath);
                }
            }
        }

        if (File.Exists(temporaryPath) == false)
            File.Create(temporaryPath).Dispose();
        long length = new FileInfo(temporaryPath).Length;
        if (size > 0 && length != size)
            throw new InvalidDataException($"模型文件 {path} 下载不完整：{length}/{size} 字节。");
        if (lastPercent < 100)
            LogProgress(modelId, path, downloaded, lastDownloaded, size, stopwatch.Elapsed - lastReportTime,
                ref lastPercent);
        File.Move(temporaryPath, destination, true);
    }

    static async Task DownloadRangeAsync(string url, string filePath, long start, long end, bool rangeRequired,
        Action<int> report, CancellationToken cancellationToken)
    {
        int attempts = 0;
        while (true)
        {
            long downloaded = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
            long expected = end < 0 ? -1 : end - start;
            if (expected >= 0 && downloaded >= expected)
                return;
            if (expected >= 0 && downloaded > expected)
            {
                File.Delete(filePath);
                downloaded = 0;
            }

            using CancellationTokenSource timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ReadTimeout);
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, url);
                if (downloaded > 0 || rangeRequired)
                    request.Headers.Range = new RangeHeaderValue(start + downloaded, end < 0 ? null : end - 1);
                using HttpResponseMessage response = await DownloadClient.SendAsync(request,
                    HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                if (request.Headers.Range != null && response.StatusCode != HttpStatusCode.PartialContent)
                {
                    File.Delete(filePath);
                    if (++attempts > MaxRetries)
                        throw new IOException("服务器不支持分段下载。");
                    continue;
                }

                await using Stream input = await response.Content.ReadAsStreamAsync(timeout.Token);
                await using FileStream output =
                    new(filePath, FileMode.Append, FileAccess.Write, FileShare.None, 81920, true);
                byte[] buffer = new byte[81920];
                while (true)
                {
                    timeout.CancelAfter(ReadTimeout);
                    int bytesRead = await input.ReadAsync(buffer, timeout.Token);
                    if (bytesRead == 0)
                        break;
                    await output.WriteAsync(buffer.AsMemory(0, bytesRead), timeout.Token);
                    downloaded += bytesRead;
                    report(bytesRead);
                    if (expected >= 0 && downloaded >= expected)
                        break;
                }
                if (expected < 0 || downloaded >= expected)
                    return;
                if (++attempts > MaxRetries)
                    throw new IOException("下载连接提前结束。");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception) when (++attempts <= MaxRetries)
            {
                // 网络中断或读取超时后从当前文件长度继续。
            }
        }
    }

    static void LogProgress(string modelId, string path, long downloaded, long lastDownloaded, long totalBytes,
        TimeSpan interval, ref int lastPercent)
    {
        double speedMb = interval.TotalSeconds > 0
            ? ToMegabytes(downloaded - lastDownloaded) / interval.TotalSeconds
            : 0;
        if (totalBytes <= 0)
        {
            AlifeLog.LogInformation(
                $"模型 {modelId} 的 {path} 已下载 {ToMegabytes(downloaded):F1} MB（{speedMb:F1} MB/s）...");
            return;
        }

        int percent = (int)Math.Min(100, downloaded * 100.0 / totalBytes);
        if (percent == lastPercent && downloaded < totalBytes)
            return;
        lastPercent = percent;
        AlifeLog.LogInformation(
            $"模型 {modelId} 的 {path} 下载 {percent}%（{ToMegabytes(downloaded):F1}/{ToMegabytes(totalBytes):F1} MB，{speedMb:F1} MB/s）");
    }

    static double ToMegabytes(long bytes) => bytes / (1024d * 1024d);
}
