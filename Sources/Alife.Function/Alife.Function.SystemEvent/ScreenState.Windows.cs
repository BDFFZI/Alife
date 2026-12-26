#if WINDOWS
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Alife.Framework;

namespace Alife.Function.SystemEvent;

public static partial class ScreenState
{
    [InitializeOnLoad]
    public static Task InitializeAsync()
    {
        // 注册时先收到当前会话的显示状态，等待首次通知后再让依赖插件读取。
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        subscription = new((_, _, setting) => {
            SetScreenOn(Marshal.ReadInt32(setting, 20) != 0); // POWERBROADCAST_SETTING.Data，调暗仍算亮屏
            ready.TrySetResult();
            return 0;
        }, 0);
        int error = PowerSettingRegisterNotification(SessionDisplayStatus, 2, subscription, out registration);
        if (error != 0)
            throw new Win32Exception(error);
        return ready.Task;
    }

    [UninitializeOnUnload]
    public static void Uninitialize()
    {
        int error = PowerSettingUnregisterNotification(registration);
        if (error != 0)
            throw new Win32Exception(error);
        ScreenStateChanged = null;
    }

    internal static bool IsUnlocked
    {
        get
        {
            // 当前会话的 WTSInfoEx 同时包含连接状态和锁屏标志。
            if (WTSQuerySessionInformationW(0, -1, 25, out nint info, out _) == false)
                throw new Win32Exception();
            bool unlocked = Marshal.ReadInt32(info, 12) == 0 && Marshal.ReadInt32(info, 16) == 1;
            WTSFreeMemory(info);
            return unlocked;
        }
    }

    delegate uint PowerCallback(nint context, uint type, nint setting);
    readonly record struct PowerSubscription(PowerCallback Callback, nint Context);

    static readonly Guid SessionDisplayStatus = new("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
    static PowerSubscription subscription;
    static nint registration;

    [DllImport("powrprof.dll")]
    static extern int PowerSettingRegisterNotification(in Guid setting, uint flags, in PowerSubscription recipient, out nint handle);
    [DllImport("powrprof.dll")]
    static extern int PowerSettingUnregisterNotification(nint handle);
    [DllImport("wtsapi32.dll", SetLastError = true)]
    static extern bool WTSQuerySessionInformationW(nint server, int session, int infoClass, out nint buffer, out int bytes);
    [DllImport("wtsapi32.dll")]
    static extern void WTSFreeMemory(nint memory);
}
#endif
