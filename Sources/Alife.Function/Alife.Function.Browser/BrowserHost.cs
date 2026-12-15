using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;

namespace Alife.Function.Browser;

class JsExecutionResult
{
    public required bool Success { get; init; }
    public string Value { get; init; } = "";
    public string Error { get; init; } = "";
}

interface IBrowserHost : IAsyncDisposable
{
    Task WaitToLoadedAsync(TimeSpan timeout, CancellationToken cancellationToken);
    Task<NavigateResult> NavigateAsync(string url, CancellationToken cancellationToken);
    Task WaitForStableAsync(CancellationToken cancellationToken);
    Task<JsExecutionResult> ExecuteScriptAsync(string script, CancellationToken cancellationToken);
}

static class BrowserHostFactory
{
    public static IBrowserHost Create(IAlifeApplication alifeApplication, PluginSystem pluginSystem)
    {
#if WINDOWS
        return new WindowsBrowserHost(alifeApplication);
#elif ANDROID
        return new AndroidBrowserHost(alifeApplication, pluginSystem);
#endif
    }
}
