using System;
using System.Threading.Tasks;

namespace Alife.Client.Android;

/// <summary>合并同一时刻的悬浮窗权限请求，并记录用户在本次前台会话中的拒绝。</summary>
sealed class OverlayPermissionFlow(Func<bool> isGranted, Action openSettings, TimeSpan timeout)
{
    public Task<bool> Request(bool explicitlyRequested)
    {
        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (isGranted())
                return Task.FromResult(true);
            if (pending != null)
                return pending.Task;
            if (declined && explicitlyRequested == false)
                return Task.FromResult(false);
            pending = completion;
        }

        try
        {
            openSettings();
        }
        catch (Exception exception)
        {
            lock (gate)
            {
                if (ReferenceEquals(pending, completion))
                    pending = null;
            }
            completion.TrySetException(exception);
            return completion.Task;
        }

        if (timeout != Timeout.InfiniteTimeSpan)
            _ = TimeoutAsync(completion, timeout);
        return completion.Task;
    }

    public bool? OnResumed()
    {
        TaskCompletionSource<bool>? completion;
        bool granted;
        lock (gate)
        {
            completion = pending;
            if (completion == null)
                return null;
            pending = null;
            granted = isGranted();
            if (granted == false)
                declined = true;
        }
        completion.TrySetResult(granted);
        return granted;
    }

    public void OnPaused()
    {
        lock (gate)
            declined = false;
    }

    async Task TimeoutAsync(TaskCompletionSource<bool> completion, TimeSpan delay)
    {
        await Task.Delay(delay).ConfigureAwait(false);
        lock (gate)
        {
            if (ReferenceEquals(pending, completion) == false)
                return;
            pending = null;
            declined = true;
        }
        completion.TrySetResult(false);
    }

    readonly object gate = new();
    TaskCompletionSource<bool>? pending;
    bool declined;
}
