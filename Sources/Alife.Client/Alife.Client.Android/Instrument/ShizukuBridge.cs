using System.Text;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Moe.Shizuku.Server;
using ShizukuApi = Rikka.Shizuku.Shizuku;

namespace Alife.Client.Android;

/// <summary>Shizuku shell 执行结果。</summary>
sealed record ShizukuShellResult(int ExitCode, string Output);

/// <summary>
/// 将 Shizuku 的 shell 能力封装为客户端内部服务，供 Android 插件调用。
/// 绑定接收由 AndroidManifest.xml 中声明的 rikka.shizuku.ShizukuProvider 完成。
/// </summary>
static class ShizukuBridge
{
    /// <summary>Shizuku 安装的 Python 运行时根目录（shell 可执行）。</summary>
    public const string PythonRoot = "/data/local/tmp/Alife/Python";
    public const string PythonUsr = PythonRoot + "/usr";

    const int PermissionRequestCode = 0x5A17;

    /// <summary>Shizuku 服务是否已连接。</summary>
    public static bool IsAvailable
    {
        get
        {
            try
            {
                return ShizukuApi.PingBinder();
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Shizuku 服务身份：2000 为 ADB shell，0 为 root。</summary>
    public static int Uid
    {
        get
        {
            try
            {
                return IsAvailable ? ShizukuApi.Uid : -1;
            }
            catch
            {
                return -1;
            }
        }
    }

    /// <summary>当前应用是否已获得 Shizuku 授权。</summary>
    public static bool HasPermission
    {
        get
        {
            try
            {
                return IsAvailable && ShizukuApi.CheckSelfPermission() == (int)Permission.Granted;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>等待 Shizuku 绑定到达（应用启动后 Provider 异步投递）。</summary>
    public static async Task<bool> WaitForBinderAsync(TimeSpan timeout)
    {
        if (IsAvailable)
            return true;

        TaskCompletionSource<bool> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BinderListener listener = new(() => received.TrySetResult(true));
        try
        {
            ShizukuApi.AddBinderReceivedListenerSticky(listener);
            Task completed = await Task.WhenAny(received.Task, Task.Delay(timeout));
            return completed == received.Task;
        }
        finally
        {
            ShizukuApi.RemoveBinderReceivedListener(listener);
        }
    }

    /// <summary>请求 Shizuku 授权；已授权时立即返回 true。</summary>
    public static async Task<bool> RequestPermissionAsync()
    {
        if (HasPermission)
            return true;
        if (IsAvailable == false)
            return false;
        TaskCompletionSource<bool>? existingTask = permissionTask;
        if (existingTask != null)
            return await existingTask.Task;

        TaskCompletionSource<bool> task = new(TaskCreationOptions.RunContinuationsAsynchronously);
        permissionTask = task;
        permissionListener = new PermissionListener();
        ShizukuApi.AddRequestPermissionResultListener(permissionListener);
        MainThread.BeginInvokeOnMainThread(() => ShizukuApi.RequestPermission(PermissionRequestCode));

        // Shizuku 有时不回调授权结果；权限已实际授予时也应继续启动。
        DateTime deadline = DateTime.UtcNow.AddMinutes(2);
        while (task.Task.IsCompleted == false && DateTime.UtcNow < deadline)
        {
            if (HasPermission)
            {
                CompletePermissionRequest(true);
                break;
            }
            await Task.WhenAny(task.Task, Task.Delay(200));
        }
        if (task.Task.IsCompleted == false)
            CompletePermissionRequest(false);
        return await task.Task;
    }

    /// <summary>以 Shizuku 的 shell 身份执行命令，并返回合并后的输出。</summary>
    public static async Task<ShizukuShellResult> ExecuteAsync(string command, CancellationToken cancellationToken = default)
    {
        if (IsAvailable == false)
            throw new InvalidOperationException("Shizuku 未连接。");
        if (HasPermission == false)
            throw new InvalidOperationException("Shizuku 未授权。");

        IBinder binder = ShizukuApi.Binder ?? throw new InvalidOperationException("Shizuku 绑定不可用。");
        IShizukuService service = IShizukuService.Stub.AsInterface(binder)
            ?? throw new InvalidOperationException("无法获取 Shizuku 服务。");
        IRemoteProcess process = service.NewProcess(["/system/bin/sh", "-c", command.Replace("\r\n", "\n")], null, null)
            ?? throw new InvalidOperationException("无法创建远程进程。");

        using var cancellation = cancellationToken.Register(() => process.Destroy());
        try
        {
            ParcelFileDescriptor? output = process.InputStream;
            if (output == null)
                return new ShizukuShellResult(-1, "");

            using ParcelFileDescriptor.AutoCloseInputStream fileInput = new(output);
            using Stream stream = new InputStreamInvoker(fileInput);
            using var errorInput = new ParcelFileDescriptor.AutoCloseInputStream(process.ErrorStream!);
            using var errorStream = new InputStreamInvoker(errorInput);
            using var errorReader = new StreamReader(errorStream, Encoding.UTF8);
            Task<string> errors = errorReader.ReadToEndAsync(cancellationToken);
            using MemoryStream buffer = new();
            byte[] chunk = new byte[8192];
            while (true)
            {
                int read = await stream.ReadAsync(chunk, cancellationToken);
                if (read <= 0)
                    break;
                buffer.Write(chunk, 0, read);
            }

            int exitCode = await Task.Run(process.WaitFor, cancellationToken);
            return new ShizukuShellResult(exitCode, Encoding.UTF8.GetString(buffer.ToArray()) + await errors);
        }
        finally
        {
            process.Destroy();
        }
    }

    internal static IRemoteProcess StartProcess(string command)
    {
        if (IsAvailable == false)
            throw new InvalidOperationException("Shizuku 未连接。");
        if (HasPermission == false)
            throw new InvalidOperationException("Shizuku 未授权。");

        IBinder binder = ShizukuApi.Binder ?? throw new InvalidOperationException("Shizuku 绑定不可用。");
        IShizukuService service = IShizukuService.Stub.AsInterface(binder)
            ?? throw new InvalidOperationException("无法获取 Shizuku 服务");
        return service.NewProcess(["/system/bin/sh", "-c", command.Replace("\r\n", "\n")], null, null)
            ?? throw new InvalidOperationException("无法启动远程进程。");
    }

    /// <summary>Consume a long-lived shell stream without buffering it until process exit.</summary>
    internal static async Task ReadLinesAsync(string command, Action<string> onLine, CancellationToken cancellationToken)
    {
        if (!HasPermission) throw new InvalidOperationException("Shizuku 未连接或未授权。");
        var service = IShizukuService.Stub.AsInterface(ShizukuApi.Binder!)!;
        var process = service.NewProcess(["/system/bin/sh", "-c", command.Replace("\r\n", "\n")], null, null)
            ?? throw new InvalidOperationException("无法创建触摸监视进程。");
        using var cancellation = cancellationToken.Register(() => process.Destroy());
        try {
            using var input = new ParcelFileDescriptor.AutoCloseInputStream(process.InputStream!);
            using var stream = new InputStreamInvoker(input);
            using var reader = new StreamReader(stream);
            while (!cancellationToken.IsCancellationRequested && await reader.ReadLineAsync(cancellationToken) is { } line)
                onLine(line);
        } finally { process.Destroy(); }
    }

    static TaskCompletionSource<bool>? permissionTask;
    static PermissionListener? permissionListener;

    static void CompletePermissionRequest(bool granted)
    {
        if (permissionListener != null)
            ShizukuApi.RemoveRequestPermissionResultListener(permissionListener);
        permissionListener = null;

        TaskCompletionSource<bool>? task = permissionTask;
        permissionTask = null;
        task?.TrySetResult(granted);
    }

    sealed class PermissionListener : Java.Lang.Object, ShizukuApi.IOnRequestPermissionResultListener
    {
        public void OnRequestPermissionResult(int requestCode, int grantResult)
        {
            if (requestCode != PermissionRequestCode)
                return;
            CompletePermissionRequest(grantResult == (int)Permission.Granted);
        }
    }

    sealed class BinderListener(Action onReceived) : Java.Lang.Object, ShizukuApi.IOnBinderReceivedListener
    {
        public void OnBinderReceived() => onReceived();
    }
}
