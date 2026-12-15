#if WINDOWS
using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Microsoft.Web.WebView2.Core;

namespace Alife.Function.Browser;

sealed class WindowsBrowserHost : IBrowserHost
{
    public WindowsBrowserHost(IAlifeApplication alifeApplication) => worker = new(alifeApplication);

    public async Task WaitToLoadedAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        while (worker.IsLaunched == false)
            await Task.Delay(100, cts.Token);
    }

    public async Task<NavigateResult> NavigateAsync(string url, CancellationToken cancellationToken)
    {
        await worker.ClearPopupWindows();//跳转操作总是使用主窗口
        return await worker.ExecuteTaskAsync(async webView => {
            TaskCompletionSource<NavigateResult> completion = new();
            webView.CoreWebView2.NavigationCompleted += OnCompleted;
            webView.CoreWebView2.Navigate(url);

            Task completed = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
            webView.CoreWebView2.NavigationCompleted -= OnCompleted;
            if (completed != completion.Task)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return new NavigateResult { Success = true, StatusCode = 0 };
            }
            return await completion.Task;

            void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                webView.CoreWebView2.NavigationCompleted -= OnCompleted;
                completion.TrySetResult(new NavigateResult { Success = e.IsSuccess, StatusCode = (int)e.WebErrorStatus });
            }
        });
    }
    public async Task WaitForStableAsync(CancellationToken cancellationToken)
    {
        while (worker.IsNavigating)
            await Task.Delay(300, cancellationToken);
    }
    public Task<JsExecutionResult> ExecuteScriptAsync(string script, CancellationToken cancellationToken)
    {
        Task<JsExecutionResult> task = worker.ExecuteTaskAsync(async webView => {
            CoreWebView2ExecuteScriptResult result = await webView.CoreWebView2.ExecuteScriptWithResultAsync(script);
            if (result.Succeeded)
            {
                result.TryGetResultAsString(out string value, out int isSuccess);
                return new JsExecutionResult { Success = true, Value = isSuccess == 1 ? value : result.ResultAsJson };
            }

            CoreWebView2ScriptException exception = result.Exception;
            return new JsExecutionResult {
                Success = false,
                Error = $"Name: {exception.Name}\nMessage: {exception.Message}\nDetail: {exception.ToJson}\nLocation: Line {exception.LineNumber}, Column {exception.ColumnNumber}",
            };
        });
        return cancellationToken.CanBeCanceled ? task.WaitAsync(cancellationToken) : task;
    }
    public ValueTask DisposeAsync() => worker.DisposeAsync();

    readonly BrowserWorker worker;
}
#endif
