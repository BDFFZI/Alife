#if ANDROID
using System;
using System.Reflection;
using Alife.Framework;
using Android.App;
using Android.Content;
using Android.Hardware.Display;
using Android.OS;
using Android.Views;

namespace Alife.Function.SystemEvent;

public static partial class ScreenState
{
    [InitializeOnLoad]
    public static void Initialize()
    {
        // 动态插件不能向已安装的 APK 添加 Java 类，复用 Mono.Android 打包的 DisplayListener 桥接类。
        Type type = typeof(DisplayManager).GetNestedType("IDisplayListenerImplementor", BindingFlags.NonPublic)!;
        listener = (DisplayManager.IDisplayListener)Activator.CreateInstance(type, Displays)!;
        type.GetField("OnDisplayChangedHandler")!.SetValue(listener, new EventHandler<DisplayManager.DisplayChangedEventArgs>((_, e) => {
            if (e.DisplayId == Display.DefaultDisplay)
                Refresh();
        }));
        using Handler handler = new(Looper.MainLooper!);
        Displays.RegisterDisplayListener(listener, handler);
        Refresh();

        static void Refresh() => SetScreenOn(Displays.GetDisplay(Display.DefaultDisplay)?.State == DisplayState.On);
    }

    [UninitializeOnUnload]
    public static void Uninitialize()
    {
        Displays.UnregisterDisplayListener(listener);
        listener.Dispose();
        ScreenStateChanged = null;
    }

    internal static bool IsUnlocked => Keyguard.IsKeyguardLocked == false;

    static readonly DisplayManager Displays = (DisplayManager)Application.Context.GetSystemService(Context.DisplayService)!;
    static readonly KeyguardManager Keyguard = (KeyguardManager)Application.Context.GetSystemService(Context.KeyguardService)!;
    static DisplayManager.IDisplayListener listener = null!;
}
#endif
