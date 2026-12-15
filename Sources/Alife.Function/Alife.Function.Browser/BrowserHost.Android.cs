#if ANDROID
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client;
using System.Drawing;
using Alife.Foundation;
using Alife.Framework;

namespace Alife.Function.Browser;

sealed class AndroidBrowserHost(IAlifeApplication alifeApplication, PluginSystem pluginSystem) : IBrowserHost
{
    public async Task WaitToLoadedAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        siteWindow = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "Alife Browser",
            Url = "about:blank",
        });
        await siteWindow.Launch();
        await siteWindow.HideAsync();

        string pluginId = pluginSystem.PluginContext.GetTypeAttachedPlugin(typeof(AndroidBrowserHost))
            ?? throw new InvalidOperationException("无法确定浏览器工具栏所属插件");
        string toolbarPath = Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath(pluginId), "Resources", "BrowserToolbar", "index.html");
        toolbarWindow = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "Alife Browser Toolbar",
            Url = new Uri(toolbarPath).AbsoluteUri,
            Bounds = ToolbarBounds(),
            TopMost = true,
            Resizable = false,
        });
        toolbarWindow.MessageReceived += OnToolbarMessage;
        await toolbarWindow.Launch();
        await toolbarWindow.HideAsync();

        tray = await alifeApplication.CreateTrayAsync("Alife Browser", ToggleWindowAsync);
    }

    public async Task<NavigateResult> NavigateAsync(string url, CancellationToken cancellationToken)
    {
        await ShowWindowsAsync();
        await NavigateSiteAsync(url);
        await WaitForDocumentReadyAsync(cancellationToken);
        await PushHrefAsync();
        return new NavigateResult { Success = true, StatusCode = 0 };
    }
    public async Task WaitForStableAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        await WaitForDocumentReadyAsync(cancellationToken);
    }
    public async Task<JsExecutionResult> ExecuteScriptAsync(string script, CancellationToken cancellationToken)
    {
        if (siteWindow == null)
            throw new InvalidOperationException("尚未打开网页，请先调用 OpenWebsite。");

        string? raw;
        try
        {
            raw = await siteWindow.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        catch (TimeoutException)
        {
            return new JsExecutionResult { Success = false, Error = "脚本执行超时，页面可能正在导航。" };
        }

        if (raw == null || raw == "null")
            return new JsExecutionResult { Success = false, Error = "脚本执行失败，或页面正在导航。" };
        return new JsExecutionResult { Success = true, Value = Decode(raw) };
    }

    public async ValueTask DisposeAsync()
    {
        if (tray != null)
            await tray.DisposeAsync();
        if (toolbarWindow != null)
            await toolbarWindow.DisposeAsync();
        if (siteWindow != null)
            await siteWindow.DisposeAsync();
    }

    async void OnToolbarMessage(string json)
    {
        try {
            await HandleToolbarMessageAsync(json);
        } catch (Exception exception) {
            AlifeLog.LogError(exception);
        }
    }

    async Task HandleToolbarMessageAsync(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        string action = document.RootElement.TryGetProperty("action", out JsonElement actionProperty)
            ? actionProperty.GetString() ?? "" : "";
        switch (action) {
            case "back":
                await RunSiteScriptAsync("history.back()");
                await RefreshHrefAsync();
                break;
            case "forward":
                await RunSiteScriptAsync("history.forward()");
                await RefreshHrefAsync();
                break;
            case "reload":
                await RunSiteScriptAsync("location.reload()");
                break;
            case "goto":
                string text = document.RootElement.TryGetProperty("url", out JsonElement urlProperty)
                    ? urlProperty.GetString() ?? "" : "";
                string? target = NormalizeUserUrl(text);
                if (target != null) {
                    await NavigateSiteAsync(target);
                    await RefreshHrefAsync();
                }
                break;
            case "close":
                await HideWindowsAsync();
                break;
            case "request_url":
                await PushHrefAsync();
                break;
        }
    }

    async Task ShowWindowsAsync()
    {
        await siteWindow!.ShowAsync();
        await toolbarWindow!.ShowAsync();
        windowVisible = true;
    }
    async Task HideWindowsAsync()
    {
        await toolbarWindow!.HideAsync();
        await siteWindow!.HideAsync();
        windowVisible = false;
    }

    async Task ToggleWindowAsync()
    {
        if (windowVisible)
            await HideWindowsAsync();
        else
            await ShowWindowsAsync();
    }

    async Task NavigateSiteAsync(string url)
    {
        await siteWindow!.ExecuteScriptAsync("location.href = " + JsonSerializer.Serialize(url));
    }
    async Task RunSiteScriptAsync(string script)
    {
        await siteWindow!.ExecuteScriptAsync(script);
    }

    async Task PushHrefAsync()
    {
        if (toolbarWindow == null)
            return;
        string? raw = await siteWindow!.ExecuteScriptAsync("location.href");
        await toolbarWindow.PostMessageAsync(JsonSerializer.Serialize(new { href = Decode(raw ?? "") }));
    }
    async Task RefreshHrefAsync()
    {
        await Task.Delay(400);
        await WaitForDocumentReadyAsync(CancellationToken.None);
        await PushHrefAsync();
    }

    static string? NormalizeUserUrl(string text)
    {
        string url = text.Trim();
        if (url.Length == 0)
            return null;
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
        if (Uri.TryCreate("https://" + url, UriKind.Absolute, out uri))
            return uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;
        return null;
    }

    Rectangle ToolbarBounds()
    {
        float dpi = alifeApplication.GetDpiScale();
        var screen = alifeApplication.GetScreenSize();
        return new Rectangle(0, 0, (int)(screen.Width / dpi), 56);
    }

    async Task WaitForDocumentReadyAsync(CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            string? raw;
            try
            {
                raw = await siteWindow!.ExecuteScriptAsync(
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

    static string Decode(string json)
    {
        return json.StartsWith('"') ? JsonSerializer.Deserialize<string>(json) ?? "" : json;
    }

    IAlifeWindow? siteWindow;
    IAlifeWindow? toolbarWindow;
    IAsyncDisposable? tray;
    bool windowVisible;
}
#endif
