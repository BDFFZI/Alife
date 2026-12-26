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
using Android.Content;
using Android.Runtime;
using Android.Views;

namespace Alife.Function.Browser;

sealed class AndroidBrowserHost(IAlifeApplication alifeApplication, PluginSystem pluginSystem) : IBrowserHost
{
    public async Task WaitToLoadedAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        screen = alifeApplication.GetScreenSize();
        (Rectangle toolbar, Rectangle site) = GetWindowBounds();
        siteWindow = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "Alife Browser",
            UserAgent = BrowserHostFactory.DesktopUserAgent,
            Url = "about:blank",
            Bounds = site,
        });
        await siteWindow.Launch();
        await siteWindow.HideAsync();

        string pluginId = pluginSystem.PluginContext.GetTypeAttachedPlugin(typeof(AndroidBrowserHost))
            ?? throw new InvalidOperationException("无法确定浏览器工具栏所属插件");
        string toolbarPath = Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath(pluginId), "Resources", "BrowserToolbar", "index.html");
        toolbarWindow = await alifeApplication.CreateWindowAsync(new AlifeWindowOptions {
            Title = "Alife Browser Toolbar",
            Url = new Uri(toolbarPath).AbsoluteUri,
            Bounds = toolbar,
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
        await NavigateSiteAsync(url);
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

    Size screen;

    (Rectangle Toolbar, Rectangle Site) GetWindowBounds()
    {
        Context context = Android.App.Application.Context;
        int statusBarHeight;
        if (OperatingSystem.IsAndroidVersionAtLeast(30)) {
            IWindowManager manager = context.GetSystemService(Context.WindowService)!.JavaCast<IWindowManager>();
            statusBarHeight = manager.MaximumWindowMetrics.WindowInsets
                .GetInsetsIgnoringVisibility(WindowInsets.Type.StatusBars() | WindowInsets.Type.DisplayCutout()).Top;
        } else {
            Android.Content.Res.Resources resources = context.Resources!;
            statusBarHeight = resources.GetDimensionPixelSize(resources.GetIdentifier("status_bar_height", "dimen", "android"));
        }
        float dpi = alifeApplication.GetDpiScale();
        int width = (int)(screen.Width / dpi);
        Rectangle toolbar = new(0, (int)Math.Ceiling(statusBarHeight / dpi), width, 56);
        int siteWidth = Math.Min(480, width);
        int siteHeight = Math.Min(640, (int)(screen.Height / dpi) - toolbar.Bottom);
        return (toolbar, new Rectangle((width - siteWidth) / 2, toolbar.Bottom, siteWidth, siteHeight));
    }

    async Task UpdateScreenSizeAsync()
    {
        Size current = alifeApplication.GetScreenSize();
        if (current == screen) return;
        screen = current;
        (Rectangle toolbar, Rectangle site) = GetWindowBounds();
        await toolbarWindow!.SetBoundsAsync(toolbar);
        await siteWindow!.SetBoundsAsync(site);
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
                break;
            case "forward":
                await RunSiteScriptAsync("history.forward()");
                break;
            case "reload":
                await RunSiteScriptAsync("location.reload()");
                break;
            case "goto":
                string text = document.RootElement.TryGetProperty("url", out JsonElement urlProperty)
                    ? urlProperty.GetString() ?? "" : "";
                string? target = NormalizeUserUrl(text);
                if (target != null)
                    await NavigateSiteAsync(target);
                break;
            case "close":
                await HideWindowsAsync();
                break;
            case "request_url" when windowVisible:
                await UpdateScreenSizeAsync();
                await PushHrefAsync();
                break;
        }
    }

    async Task ShowWindowsAsync()
    {
        await UpdateScreenSizeAsync();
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
        string? raw = await siteWindow!.ExecuteScriptAsync("location.href");
        if (raw != null && raw != "null")
            await toolbarWindow!.PostMessageAsync("{\"href\":" + raw + "}");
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
