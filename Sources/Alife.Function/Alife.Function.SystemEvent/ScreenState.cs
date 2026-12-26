using System;
using Alife.Foundation;

namespace Alife.Function.SystemEvent;

public static partial class ScreenState
{
    public static event Action<bool>? ScreenStateChanged;

    public static bool IsScreenOn => screenOn;

    static volatile bool screenOn;

    static void SetScreenOn(bool value)
    {
        if (screenOn == value)
            return;

        screenOn = value;
        foreach (Action<bool> handler in Delegate.EnumerateInvocationList(ScreenStateChanged))
            AlifeUtility.SafeInvoke(() => handler(value));
    }
}
