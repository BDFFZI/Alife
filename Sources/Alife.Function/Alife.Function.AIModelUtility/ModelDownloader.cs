using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;

namespace Alife.Function.AIModelUtility;

/// <summary>Download ModelScope assets into a shared cache.</summary>
public static class ModelDownloader
{
    public static string ModelScopeModelPath { get; } = Path.Combine(AlifePath.RuntimeFolderPath, "Models");

    static readonly SemaphoreSlim DownloadGate = new(1, 1);
    static readonly HttpClient DownloadClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    static ModelDownloader()
    {
        DownloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("Alife-ModelDownloader/1.0");
    }

    public static string EnsureModelExisting(IAlifeApplication alifeApplication, string modelId, string? targetFile = null)
        => Task.Run(() => EnsureModelExistingAsync(alifeApplication, modelId, targetFile)).GetAwaiter().GetResult();

    // alifeApplication 保留用于兼容已有插件调用，下载不再依赖 Python。
    public static Task<string> EnsureModelExistingAsync(IAlifeApplication alifeApplication, string modelId,
        string? targetFile = null, CancellationToken cancellationToken = default)
        => EnsureModelExistingAsync(alifeApplication, modelId, targetFile, null, cancellationToken);

    public static async Task<string> EnsureModelExistingAsync(IAlifeApplication alifeApplication, string modelId,
        string? targetFile, IProgress<(string Step, float? Fraction)>? progress, CancellationToken cancellationToken)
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
                await DownloadAsync(modelId, localPath, targetFile, progress, cancellationToken);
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
        IProgress<(string Step, float? Fraction)>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(($"正在获取模型文件列表 · {modelId}", null));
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
            string url = $"https://www.modelscope.cn/api/v1/models/{modelId}/repo?Revision=master&FilePath={Uri.EscapeDataString(path)}";
            string fileName = Path.GetFileName(path);
            progress?.Report(($"正在下载 {fileName}", null));
            await AlifeUtility.DownloadFileAsync(url, destination, size,
                AlifeUtility.CreateDownloadReporter(fileName, progress,
                    message => AlifeLog.LogInformation($"模型 {modelId} · {message}")),
                Timeout.InfiniteTimeSpan, cancellationToken);
        }
        AlifeLog.LogInformation($"模型 {modelId} 下载完成。");
    }
}
