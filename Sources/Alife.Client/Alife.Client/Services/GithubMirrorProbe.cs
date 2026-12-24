using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Alife.Client;

sealed class GithubMirrorProbe : IDisposable
{
    public enum ResultState
    {
        Passed,
        Failed,
        TimedOut,
        Canceled,
    }

    public sealed record Result(ResultState State, long? Milliseconds, string? Error);

    public const string GithubOrigin = "https://github.com";
    public const string RawOrigin = "https://raw.githubusercontent.com";
    public const string ApiOrigin = "https://api.github.com";
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(7);
    public static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(20);

    const int SampleSize = 64 * 1024;
    const int MaximumControlResponseSize = 256 * 1024;
    const string WindowsAssetName = "Alife.Client.Windows.exe";
    const string AndroidAssetName = "Alife.Client.Android.apk";
    const string ReadmeUrl = RawOrigin + "/BDFFZI/Alife/refs/heads/master/README.md";
    const string MarketZipUrl = GithubOrigin + "/BDFFZI/Alife.PluginMarket/archive/refs/heads/main.zip";

    readonly HttpClient client;
    readonly TimeSpan requestTimeout;
    readonly TimeSpan totalTimeout;

    public GithubMirrorProbe() : this(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
    }

    internal GithubMirrorProbe(HttpMessageHandler handler, TimeSpan? requestTimeout = null, TimeSpan? totalTimeout = null)
    {
        client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        this.requestTimeout = requestTimeout ?? RequestTimeout;
        this.totalTimeout = totalTimeout ?? TotalTimeout;
    }

    public static string GetUrl(string domain, string upstreamUrl) => $"https://{domain}/{upstreamUrl}";

    public async Task<Result> RunAsync(string domain, CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(totalTimeout);
        CancellationToken token = deadline.Token;
        string assetUrl = "";
        long assetSize = 0;

        Task<Result> raw = CheckAsync("Raw", async checkToken =>
        {
            using HttpResponseMessage response = await GetAsync(domain, ReadmeUrl, checkToken);
            await response.Content.LoadIntoBufferAsync(MaximumControlResponseSize, checkToken);
            string content = await response.Content.ReadAsStringAsync(checkToken);
            if (content.Contains("\n# Alife ", StringComparison.Ordinal) == false)
                throw new InvalidDataException();
        }, token, cancellationToken);

        Task<Result> market = CheckAsync("插件市场", async checkToken =>
        {
            using HttpResponseMessage response = await GetAsync(domain, MarketZipUrl, checkToken, sampleResponse: true);
            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                ContentRangeHeaderValue? range = response.Content.Headers.ContentRange;
                if (range?.Unit != "bytes" || range.From != 0 || range.To != SampleSize - 1 ||
                    range.Length is not long length || length < SampleSize)
                    throw new InvalidDataException();
            }
            await using Stream stream = await response.Content.ReadAsStreamAsync(checkToken);
            byte[] sample = new byte[SampleSize];
            await stream.ReadExactlyAsync(sample, checkToken);
            if (sample.AsSpan().StartsWith("PK\x03\x04"u8) == false)
                throw new InvalidDataException();
        }, token, cancellationToken);

        bool isAndroid = OperatingSystem.IsAndroid();
        string assetName = isAndroid ? AndroidAssetName : WindowsAssetName;
        Result api = await CheckAsync("更新 API", async checkToken =>
        {
            using HttpResponseMessage response = await GetAsync(domain, $"{ClientUpgrade.ReleasesApiUrl}/latest", checkToken);
            await response.Content.LoadIntoBufferAsync(MaximumControlResponseSize, checkToken);
            await using Stream stream = await response.Content.ReadAsStreamAsync(checkToken);
            using JsonDocument json = await JsonDocument.ParseAsync(stream, cancellationToken: checkToken);
            JsonElement release = json.RootElement;
            string? tag = release.GetProperty("tag_name").GetString();
            if (Version.TryParse(tag?.TrimStart('v'), out Version? version) == false)
                throw new InvalidDataException();

            string expectedUrl = $"{ClientUpgrade.ReleasesDownloadUrl}/v{version}/{assetName}";
            foreach (JsonElement asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("browser_download_url").GetString() == expectedUrl &&
                    asset.GetProperty("size").TryGetInt64(out long size) && size >= SampleSize)
                {
                    assetUrl = expectedUrl;
                    assetSize = size;
                    return;
                }
            }
            throw new InvalidDataException();
        }, token, cancellationToken);

        Result? installer = null;
        if (api.State == ResultState.Passed)
        {
            installer = await CheckAsync("安装包", async checkToken =>
            {
                using HttpResponseMessage response = await GetAsync(domain, assetUrl, checkToken, sampleResponse: true);
                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    ContentRangeHeaderValue? range = response.Content.Headers.ContentRange;
                    if (range?.Unit != "bytes" || range.From != 0 || range.To != SampleSize - 1 || range.Length != assetSize)
                        throw new InvalidDataException();
                }
                else if (response.Content.Headers.ContentLength is long length && length != assetSize)
                    throw new InvalidDataException();

                await using Stream stream = await response.Content.ReadAsStreamAsync(checkToken);
                byte[] sample = new byte[SampleSize];
                await stream.ReadExactlyAsync(sample, checkToken);
                if (isAndroid ? sample.AsSpan().StartsWith("PK\x03\x04"u8) == false : sample.AsSpan().StartsWith("MZ"u8) == false)
                    throw new InvalidDataException();
            }, token, cancellationToken);
        }

        Result marketResult = await market;
        Result rawResult = await raw;
        Result[] checks = installer == null
            ? [api, marketResult, rawResult]
            : [api, marketResult, installer, rawResult];
        if (checks.All(result => result.State == ResultState.Passed))
            return new Result(ResultState.Passed, checks.Sum(result => result.Milliseconds ?? 0), null);

        ResultState state = checks.Any(result => result.State == ResultState.Canceled) ? ResultState.Canceled
            : checks.Any(result => result.State == ResultState.TimedOut) ? ResultState.TimedOut
            : ResultState.Failed;
        string errors = string.Join("；", checks.Select(result => result.Error).OfType<string>());
        if (errors.Length == 0)
            errors = state == ResultState.Canceled ? "检测已取消" : "检测失败";
        return new Result(state, null, errors);
    }

    public void Dispose() => client.Dispose();

    async Task<HttpResponseMessage> GetAsync(string domain, string upstreamUrl, CancellationToken token, bool sampleResponse = false)
    {
        Uri target = new(GetUrl(domain, upstreamUrl));
        for (int redirects = 0; ; redirects++)
        {
            token.ThrowIfCancellationRequested();
            using HttpRequestMessage request = new(HttpMethod.Get, target);
            request.Headers.UserAgent.ParseAdd("Alife-MirrorCheck/1.0");
            if (sampleResponse)
                request.Headers.Range = new RangeHeaderValue(0, SampleSize - 1);

            HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            HttpStatusCode status = response.StatusCode;
            if (status == HttpStatusCode.OK || (sampleResponse && status == HttpStatusCode.PartialContent))
                return response;

            Uri? location = response.Headers.Location;
            response.Dispose();
            if (status is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                throw new HttpRequestException(null, null, status);
            if (redirects == 3)
                throw new HttpRequestException("重定向过多");
            if (location is null || Uri.TryCreate(target, location, out Uri? next) == false ||
                next.Scheme != Uri.UriSchemeHttps || next.IsDefaultPort == false ||
                string.Equals(next.IdnHost, domain, StringComparison.OrdinalIgnoreCase) == false)
                throw new HttpRequestException("重定向离开镜像");
            target = next;
        }
    }

    async Task<Result> CheckAsync(string name, Func<CancellationToken, Task> check,
        CancellationToken totalToken, CancellationToken callerToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(totalToken);
        timeout.CancelAfter(requestTimeout);
        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            timeout.Token.ThrowIfCancellationRequested();
            await check(timeout.Token);
            return new Result(ResultState.Passed, stopwatch.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (callerToken.IsCancellationRequested)
        {
            return new Result(ResultState.Canceled, null, null);
        }
        catch (OperationCanceledException) when (timeout.Token.IsCancellationRequested)
        {
            return new Result(ResultState.TimedOut, null, $"{name}超时");
        }
        catch (Exception) when (callerToken.IsCancellationRequested)
        {
            return new Result(ResultState.Canceled, null, null);
        }
        catch (Exception) when (timeout.Token.IsCancellationRequested)
        {
            return new Result(ResultState.TimedOut, null, $"{name}超时");
        }
        catch (HttpRequestException exception)
        {
            string reason = exception.StatusCode is HttpStatusCode status ? $"HTTP {(int)status}"
                : exception.HttpRequestError == HttpRequestError.Unknown ? exception.Message : "连接或读取失败";
            return new Result(ResultState.Failed, null, $"{name} {reason}");
        }
        catch (IOException)
        {
            return new Result(ResultState.Failed, null, $"{name}数据不完整");
        }
        catch (ObjectDisposedException)
        {
            return new Result(ResultState.Failed, null, $"{name}检测异常");
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or InvalidOperationException
            or KeyNotFoundException or FormatException)
        {
            return new Result(ResultState.Failed, null, $"{name}内容校验失败");
        }
        catch (Exception)
        {
            return new Result(ResultState.Failed, null, $"{name}检测异常");
        }
    }
}
