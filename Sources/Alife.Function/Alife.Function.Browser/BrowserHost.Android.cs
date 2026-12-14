#if ANDROID
using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;

namespace Alife.Function.Browser;

sealed class AndroidBrowserHost(IAlifeApplication alifeApplication) : IBrowserHost
{
    public Task WaitToLoadedAsync(TimeSpan timeout, CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task<NavigateResult> NavigateAsync(string url, CancellationToken cancellationToken)
    {
        IAlifeWindow created = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "Alife Browser",
            Url = url,
        });
        try
        {
            await created.Launch();
        }
        catch
        {
            await created.DisposeAsync();
            throw;
        }

        IAlifeWindow? previous = window;
        window = created;
        if (previous != null)
            await previous.DisposeAsync();
        await created.SetActivationNotificationAsync("Alife Browser", "点击返回浏览器协作");
        await WaitForDocumentReadyAsync(cancellationToken);
        return new NavigateResult { Success = true, StatusCode = 0 };
    }
    public async Task WaitForStableAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        await WaitForDocumentReadyAsync(cancellationToken);
    }
    public async Task<JsExecutionResult> ExecuteScriptAsync(string script, CancellationToken cancellationToken)
    {
        if (window == null)
            throw new InvalidOperationException("尚未打开网页，请先调用 OpenWebsite。");

        string? raw;
        try
        {
            raw = await window.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        catch (TimeoutException)
        {
            return new JsExecutionResult { Success = false, Error = "脚本执行超时，页面可能正在导航。" };
        }

        if (raw == null || raw == "null")
            return new JsExecutionResult { Success = false, Error = "脚本执行失败，或页面正在导航。" };
        return new JsExecutionResult { Success = true, Value = Decode(raw) };
    }

    public async ValueTask DisposeAsync() => await DisposeWindowAsync();

    async Task WaitForDocumentReadyAsync(CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            string? raw;
            try
            {
                raw = await window!.ExecuteScriptAsync(
                    "location.href !== 'about:blank' && document.readyState === 'complete'")
                    .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }
            catch (TimeoutException)
            {
                raw = null;
            }

            if (raw == "true")
                return;
            await Task.Delay(200, cancellationToken);
        }
    }

    async Task DisposeWindowAsync()
    {
        IAlifeWindow? current = window;
        window = null;
        if (current != null)
            await current.DisposeAsync();
    }

    static string Decode(string json)
    {
        return json.StartsWith('"') ? JsonSerializer.Deserialize<string>(json) ?? "" : json;
    }

    IAlifeWindow? window;
}
#endif
