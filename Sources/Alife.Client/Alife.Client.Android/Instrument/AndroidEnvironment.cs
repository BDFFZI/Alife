using Android.Content;
using Android.Provider;
using Alife.Foundation;
using AlertDialog = Android.App.AlertDialog;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace Alife.Client.Android;

static class AndroidEnvironment
{
    public static bool IsStorageReady { get; private set; }
    public static bool IsShizukuReady { get; private set; }
    public static bool IsPythonReady { get; private set; }
    public static bool IsOverlayReady { get; private set; }

    public static IReadOnlyList<EnvironmentItem> GetEnvironmentItems(IAlifeFoundation foundation)
    {
        SyncEnvironment(foundation);
        return [
            new("storage", "所有文件访问", IsStorageReady, true),
            new("shizuku", "Shizuku", IsShizukuReady, true),
            new("python", "Python 3.14 + pip", IsPythonReady, true),
            new("overlay", "悬浮窗权限", IsOverlayReady, false),
        ];
    }

    public static async Task InstallEnvironmentAsync(IAlifeFoundation foundation, string id, IProgress<string>? progress = null)
    {
        switch (id)
        {
            case "storage":
                await InstallStorageAsync(foundation);
                break;
            case "shizuku":
                await InstallShizukuAsync();
                break;
            case "python":
                await InstallPythonAsync(foundation, progress);
                break;
            case "overlay":
                await AndroidOverlayPermission.RequestAsync(explicitlyRequested: true);
                break;
            default:
                throw new ArgumentException("未知的环境项。", nameof(id));
        }
        SyncEnvironment(foundation);
    }

    public static void SyncEnvironment(IAlifeFoundation foundation)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
#pragma warning disable CA1416
            IsStorageReady = global::Android.OS.Environment.IsExternalStorageManager;
#pragma warning restore CA1416
        }
        else
        {
            IsStorageReady = true;
        }

        IsShizukuReady = ShizukuBridge.IsAvailable && ShizukuBridge.HasPermission;
        IsPythonReady = IsShizukuReady && ShizukuPythonInstaller.IsInstalled(foundation);
        IsOverlayReady = AndroidOverlayPermission.IsGranted;
    }

    public static async Task EnsureShizukuAsync()
    {
        while (true)
        {
            await ShizukuBridge.WaitForBinderAsync(TimeSpan.FromSeconds(2));
            if (ShizukuBridge.IsAvailable && await ShizukuBridge.RequestPermissionAsync())
                return;

            Intent? launch = GetShizukuIntent();
            (string title, string message) = ShizukuBridge.IsAvailable
                ? ("Shizuku 未授权", "请在 Shizuku 的「已授权应用」中允许 Alife 使用 Shizuku，然后返回。")
                : launch == null
                    ? ("未安装 Shizuku", "Alife 需要 Shizuku 才能运行。请先安装 Shizuku 并启动服务，然后返回。")
                    : ("Shizuku 未运行", "请打开 Shizuku 并启动服务，然后返回 Alife 继续。");
            await MainThread.InvokeOnMainThreadAsync(() => ShowShizukuPromptAsync(title, message, launch));
        }
    }

    static Intent? GetShizukuIntent() =>
        MainApplication.Instance!.PackageManager!.GetLaunchIntentForPackage("moe.shizuku.privileged.api");

    static async Task ShowShizukuPromptAsync(string title, string message, Intent? launch)
    {
        MainActivity activity = (MainActivity)await MauiPlatform.WaitForActivityAsync();
        TaskCompletionSource retry = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using AlertDialog.Builder builder = new(activity);
        builder.SetTitle(title);
        builder.SetMessage(message);
        builder.SetCancelable(false);
        builder.SetNegativeButton("退出", (_, _) => {
            activity.StopService(new Intent(activity, typeof(KeepAliveService)));
            activity.FinishAndRemoveTask();
            Environment.Exit(0);
        });
        builder.SetNeutralButton("重新检测", (_, _) => retry.TrySetResult());
        if (launch != null)
            builder.SetPositiveButton("打开 Shizuku", (_, _) => activity.StartActivity(launch));

        using AlertDialog dialog = builder.Create()!;
        MauiPlatform.ActivityStateChanged += OnActivityStateChanged;
        try
        {
            if (activity.IsFinishing == false && activity.IsDestroyed == false)
                dialog.Show();
            await retry.Task;
        }
        finally
        {
            MauiPlatform.ActivityStateChanged -= OnActivityStateChanged;
            dialog.Dismiss();
        }

        void OnActivityStateChanged(object? sender, ActivityStateChangedEventArgs args)
        {
            if (args.Activity == activity && args.State is ActivityState.Paused or ActivityState.Destroyed)
                dialog.Dismiss();
            if (args.Activity is MainActivity && args.State == ActivityState.Resumed && dialog.IsShowing == false)
                retry.TrySetResult();
        }
    }

    static async Task InstallStorageAsync(IAlifeFoundation foundation)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30) == false)
            return;

        if (ShizukuBridge.IsAvailable && ShizukuBridge.HasPermission)
        {
            try
            {
                string packageName = MainApplication.Instance?.PackageName ?? "com.alife.client";
                await ShizukuBridge.ExecuteAsync($"appops set {packageName} MANAGE_EXTERNAL_STORAGE allow");
            }
            catch (Exception e)
            {
                AlifeLog.LogWarning("通过 Shizuku 授予所有文件访问权限失败：" + e.Message);
            }
        }

#pragma warning disable CA1416
        bool granted = global::Android.OS.Environment.IsExternalStorageManager;
#pragma warning restore CA1416
        if (granted)
        {
            if (foundation is AndroidAlifeFoundation androidFoundation)
                await androidFoundation.TryUseDocumentsStorageAsync();
            return;
        }

#pragma warning disable CA1416
        Intent intent = new(
            Settings.ActionManageAppAllFilesAccessPermission,
            global::Android.Net.Uri.Parse("package:" + (MainApplication.Instance?.PackageName ?? "com.alife.client")));
#pragma warning restore CA1416
        intent.AddFlags(ActivityFlags.NewTask);
        MainApplication.Instance?.StartActivity(intent);

        throw new InvalidOperationException("请在系统设置中授予所有文件访问权限，然后返回重试。");
    }

    static async Task InstallShizukuAsync()
    {
        if (ShizukuBridge.IsAvailable == false)
        {
            Intent? launch = GetShizukuIntent();
            if (launch == null)
                throw new InvalidOperationException("请先安装 Shizuku。");

            launch.AddFlags(ActivityFlags.NewTask);
            MainApplication.Instance!.StartActivity(launch);
            await ShizukuBridge.WaitForBinderAsync(TimeSpan.FromSeconds(15));
        }

        if (ShizukuBridge.IsAvailable == false)
            throw new InvalidOperationException("Shizuku 未运行，请在 Shizuku 中启动服务。");
        if (ShizukuBridge.HasPermission == false)
            await ShizukuBridge.RequestPermissionAsync();
        if (ShizukuBridge.HasPermission == false)
            throw new InvalidOperationException("未获得 Shizuku 授权。");
    }

    static async Task InstallPythonAsync(IAlifeFoundation foundation, IProgress<string>? progress)
    {
        if (ShizukuBridge.IsAvailable == false || ShizukuBridge.HasPermission == false)
            throw new InvalidOperationException("请先完成 Shizuku 连接与授权。");

        if (foundation is AndroidAlifeFoundation androidFoundation)
            await androidFoundation.TryUseDocumentsStorageAsync();

        await ShizukuPythonInstaller.InstallAsync(foundation, progress, CancellationToken.None);
    }
}
