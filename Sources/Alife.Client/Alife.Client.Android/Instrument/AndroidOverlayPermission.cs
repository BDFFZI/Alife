using System;
using System.Threading.Tasks;
using Android.Content;
using Android.Provider;
using Android.Widget;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace Alife.Client.Android;

/// <summary>按需请求系统悬浮窗权限，并在用户从系统设置返回后复检。</summary>
static class AndroidOverlayPermission
{
    public const string DeniedMessage =
        "未授予悬浮窗权限，桌宠和角色对话窗口暂时无法显示。请在系统设置的「显示在其他应用的上层」中允许 Alife 后重新激活角色。";
    const string DeniedNotice = "未授予悬浮窗权限，桌宠和对话窗口暂不可用。可在系统设置中开启后重试。";
    const int RequestTimeoutSeconds = 120;

    public static bool IsGranted => Settings.CanDrawOverlays(MainApplication.Instance!);

    public static Task<bool> RequestAsync(bool explicitlyRequested = false) =>
        AndroidWindowManager.RunOnUi(() => {
            EnsureSubscribed();
            return flow.Request(explicitlyRequested);
        }).Unwrap();

    static void EnsureSubscribed()
    {
        if (subscribed)
            return;
        subscribed = true;
        MauiPlatform.ActivityStateChanged += OnActivityStateChanged;
    }

    static void OnActivityStateChanged(object? sender, Microsoft.Maui.ApplicationModel.ActivityStateChangedEventArgs args)
    {
        if (args.Activity is not MainActivity)
            return;
        if (args.State == Microsoft.Maui.ApplicationModel.ActivityState.Paused)
        {
            flow.OnPaused();
            return;
        }
        if (args.State != Microsoft.Maui.ApplicationModel.ActivityState.Resumed)
            return;
        if (flow.OnResumed() == false)
            Toast.MakeText(MainApplication.Instance!, DeniedNotice, ToastLength.Long)?.Show();
    }

    static void OpenSettings()
    {
        Intent request = new(Settings.ActionManageOverlayPermission,
            global::Android.Net.Uri.Parse($"package:{MainApplication.Instance!.PackageName}"));
        MainActivity? activity = MainActivity.Current;
        if (activity is { IsDestroyed: false, IsFinishing: false })
        {
            activity.StartActivity(request);
            return;
        }
        request.AddFlags(ActivityFlags.NewTask);
        MainApplication.Instance.StartActivity(request);
    }

    static readonly OverlayPermissionFlow flow = new(
        () => Settings.CanDrawOverlays(MainApplication.Instance!),
        OpenSettings,
        TimeSpan.FromSeconds(RequestTimeoutSeconds));
    static bool subscribed;
}
