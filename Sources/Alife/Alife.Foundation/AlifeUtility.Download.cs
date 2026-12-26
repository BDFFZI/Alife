using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Alife.Foundation;

public partial class AlifeUtility
{
    public static Action<long, long> CreateDownloadReporter(string name, IProgress<(string Step, float? Fraction)>? progress,
        Action<string>? log = null)
    {
        long lastLogTime = Environment.TickCount64;
        long lastLogBytes = -1;
        return Report;

        void Report(long received, long total)
        {
            if (lastLogBytes < 0 || received < lastLogBytes) lastLogBytes = received;
            long now = Environment.TickCount64;
            long elapsed = now - lastLogTime;
            Action<string>? writeLog = elapsed >= 5000 ? log : null;
            if (progress == null && writeLog == null) return;

            long size = total > 0 ? total : received;
            (double scale, string unit) = size >= 1048576 ? (1048576d, "MiB") : (1024d, "KiB");
            string amount = total > 0
                ? $"{received / scale:F1} / {total / scale:F1} {unit}"
                : $"{received / scale:F1} {unit}";
            float? fraction = total > 0 ? (float)received / total : null;
            progress?.Report(($"正在下载{name} · {amount}", fraction));
            if (writeLog == null) return;

            double speed = (received - lastLogBytes) / 1048576d * 1000 / elapsed;
            writeLog($"{name}已下载 {amount}（{speed:F1} MiB/s）");
            lastLogTime = now;
            lastLogBytes = received;
        }
    }

    /// <summary>进度回调接收已写入字节数和总长度，未知总长度为 -1。支持范围请求并可验证版本时复用分段。</summary>
    public static Task DownloadFileAsync(string url, string savePath, Action<long, long>? progress = null,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        => DownloadFileAsync(url, savePath, -1, progress, timeout, cancellationToken);

    /// <param name="expectedSize">上游清单提供的文件长度，未知时为 -1。</param>
    public static async Task DownloadFileAsync(string url, string savePath, long expectedSize,
        Action<long, long>? progress = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        const int maxSegments = 4;
        TimeSpan idleTimeout = TimeSpan.FromSeconds(15);
        cancellationToken.ThrowIfCancellationRequested();
        // 分段下载关闭未读完的响应流时，Android 仍可能读取网络，整个下载过程都要离开 UI 线程。
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        url = AlifeMirror.TransformUrl(url);
        string directory = Path.GetDirectoryName(Path.GetFullPath(savePath))!;
        Directory.CreateDirectory(directory);
        using HttpClient client = new() { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        if (url.Contains("multimedia.nt.qq.com.cn") || url.Contains("qpic.cn"))
            client.DefaultRequestHeaders.Referrer = new Uri("https://q.qq.com/");

        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(100));
        CancellationToken token = deadline.Token;
        string targetKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFileName(savePath))))[..24];
        string prefix = Path.Combine(directory, $".alife-{targetKey}");
        using FileStream lease = new(prefix + ".lock", FileMode.CreateNew, FileAccess.Write, FileShare.None,
            1, FileOptions.DeleteOnClose);
        bool allowRanges = true;
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(token);
                connect.CancelAfter(idleTimeout);
                using HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, connect.Token);
                response.EnsureSuccessStatusCode();
                if (response.StatusCode == HttpStatusCode.PartialContent)
                    throw new InvalidDataException("未请求分段却收到了部分文件。");
                long size = response.Content.Headers.ContentLength ?? expectedSize;
                if (expectedSize >= 0 && size != expectedSize)
                    throw new InvalidDataException($"文件大小与清单不符：{size}/{expectedSize} 字节。");

                RangeConditionHeaderValue? validator = response.Headers.ETag is { IsWeak: false } tag
                    ? new(tag) : response.Content.Headers.LastModified is DateTimeOffset modified ? new(modified) : null;
                if (allowRanges == false || size <= 0 || response.Headers.AcceptRanges.Contains("bytes") == false)
                    validator = null;

                await SaveAsync(response, size, validator);
                return;
            }
            catch (HttpRequestException error) when (allowRanges &&
                error.StatusCode is HttpStatusCode.OK or HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                // 服务器忽略 Range 或文件已更换，丢弃本轮分段，重新请求完整文件。
                allowRanges = false;
            }
            catch (Exception error) when (attempt < 5 && token.IsCancellationRequested == false &&
                error is HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError }
                    or HttpIOException or IOException { InnerException: SocketException } or OperationCanceledException)
            {
                await Task.Delay(200 * (attempt + 1), token);
            }
        }

        async Task SaveAsync(HttpResponseMessage response, long size, RangeConditionHeaderValue? validator)
        {
            const long segmentBytes = 16 * 1024 * 1024;
            int count = validator == null || size <= segmentBytes ? 1 : size > 4 * segmentBytes ? maxSegments : 2;
            long span = (size + count - 1) / count;
            // 同一路径可能先后下载不同版本。只有来源和文件标识一致才复用分段。
            string identity = $"{url}\n{size}\n{validator}";
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
            string marker = prefix + ".version";
            if (File.Exists(marker) && (validator == null || File.ReadAllText(marker) != key))
            {
                for (int i = 0; i < maxSegments; i++) File.Delete($"{prefix}.{i}.part");
                File.Delete(marker);
            }
            if (validator != null && File.Exists(marker) == false) File.WriteAllText(marker, key);
            string temporary = prefix + ".tmp";
            Lock sync = new();
            long received = 0;
            long lastReported = -1;
            long nextReport = 0;
            (string Path, long Start, long End)[] parts = new (string, long, long)[count];
            for (int i = 0; i < count; i++)
            {
                string path = validator == null ? temporary : $"{prefix}.{i}.part";
                long start = i * span;
                long end = Math.Min(start + span, size);
                if (validator != null && File.Exists(path))
                {
                    long cached = new FileInfo(path).Length;
                    if (cached <= end - start) start += cached;
                    else File.Delete(path);
                }
                received += start - i * span;
                parts[i] = (path, start, end);
            }

            using CancellationTokenSource group = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                if (received > 0) Report(0);
                if (parts[0].Start > 0) response.Dispose();
                Task[] transfers = new Task[count];
                for (int i = 0; i < count; i++)
                {
                    (string path, long start, long end) = parts[i];
                    transfers[i] = TransferAsync(path, start, end);
                }
                await Task.WhenAll(transfers);
                if (size >= 0 && received != size)
                    throw new InvalidDataException($"文件下载不完整：{received}/{size} 字节。");

                if (count > 1)
                {
                    await using FileStream output = File.Create(temporary);
                    foreach ((string path, _, _) in parts)
                    {
                        await using FileStream input = File.OpenRead(path);
                        await input.CopyToAsync(output, token);
                    }
                }
                token.ThrowIfCancellationRequested();
                File.Move(count == 1 ? parts[0].Path : temporary, savePath, true);
                if (count > 1)
                    foreach ((string path, _, _) in parts) File.Delete(path);
                if (validator != null) File.Delete(marker);
                if (received != lastReported) progress?.Invoke(received, size);
            }
            finally
            {
                File.Delete(temporary);
            }

            void Report(int bytes)
            {
                lock (sync)
                {
                    received += bytes;
                    long now = Environment.TickCount64;
                    if (progress == null || now < nextReport || received == size) return;
                    nextReport = now + 100;
                    progress(received, size);
                    lastReported = received;
                }
            }

            async Task TransferAsync(string path, long start, long end)
            {
                if (start == end && end > 0) return;
                using CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(group.Token);
                using HttpRequestMessage request = new(HttpMethod.Get, url);
                request.Headers.IfRange = start > 0 ? validator : null;
                if (start > 0) request.Headers.Range = new RangeHeaderValue(start, end - 1);
                idle.CancelAfter(idleTimeout);
                using HttpResponseMessage source = start == 0 ? response :
                    await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idle.Token);
                if (start > 0)
                {
                    if (source.StatusCode is HttpStatusCode.OK or HttpStatusCode.RequestedRangeNotSatisfiable)
                    {
                        group.Cancel();
                        throw new HttpRequestException("服务器未返回所请求的分段。", null, source.StatusCode);
                    }
                    source.EnsureSuccessStatusCode();
                    ContentRangeHeaderValue? range = source.Content.Headers.ContentRange;
                    if (source.StatusCode != HttpStatusCode.PartialContent || range?.From != start ||
                        range.To != end - 1 || range.Length != size)
                        throw new InvalidDataException("服务器返回的文件分段范围不匹配。");
                }

                await using Stream input = await source.Content.ReadAsStreamAsync(idle.Token);
                await using FileStream output = new(path, validator == null ? FileMode.Create : FileMode.Append,
                    FileAccess.Write, FileShare.None, 81920, true);
                byte[] buffer = new byte[81920];
                long remaining = end - start;
                while (true)
                {
                    idle.CancelAfter(idleTimeout);
                    int length = start == 0 && count > 1 ? (int)Math.Min(remaining, buffer.Length) : buffer.Length;
                    if (length == 0) break;
                    int bytes = await input.ReadAsync(buffer.AsMemory(0, length), idle.Token);
                    if (bytes == 0) break;
                    if (end >= 0 && bytes > remaining) throw new InvalidDataException("下载数据超过预期长度。");
                    await output.WriteAsync(buffer.AsMemory(0, bytes), group.Token);
                    remaining -= bytes;
                    Report(bytes);
                }
                if (end >= 0 && remaining > 0)
                    throw new HttpIOException(HttpRequestError.ResponseEnded, "下载连接提前结束。");
            }
        }
    }

    public static async Task DownloadZipFileAsync(string url, string rootPath, TimeSpan? timeout = null,
        Action<long, long>? progress = null)
    {
        if (Directory.Exists(rootPath) == false)
            Directory.CreateDirectory(rootPath);

        string zipPath = Path.Combine(rootPath, "temp.zip");
        await DownloadFileAsync(url, zipPath, progress, timeout);

        await ZipFile.ExtractToDirectoryAsync(zipPath, rootPath, overwriteFiles: true);
        File.Delete(zipPath);
    }
}
