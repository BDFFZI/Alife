#if WINDOWS
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.Auditory;

public partial class AuditoryService
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    System.Threading.Timer? pushToTalkTimer;
    int pushToTalkUpdating;
    volatile bool pushToTalkHeld;

    private partial bool StartPushToTalkMonitor()
    {
        if (string.IsNullOrWhiteSpace(Configuration.PushToTalkKey) ||
            Enum.TryParse(Configuration.PushToTalkKey, true, out ConsoleKey _) == false)
            return false;

        pushToTalkTimer ??= new System.Threading.Timer(_ => _ = UpdatePushToTalkAsync(), null, 0, 50);
        return true;
    }

    private partial void StopPushToTalkMonitor()
    {
        pushToTalkTimer?.Dispose();
        pushToTalkTimer = null;
        if (pushToTalkHeld)
        {
            pushToTalkHeld = false;
            _ = EndTemporaryMicAsync();
        }
    }

    async Task UpdatePushToTalkAsync()
    {
        if (Interlocked.Exchange(ref pushToTalkUpdating, 1) == 1)
            return;

        try
        {
            bool held = false;
            string? keyName = Configuration.PushToTalkKey;
            if (string.IsNullOrWhiteSpace(keyName) == false &&
                Enum.TryParse(keyName, true, out ConsoleKey key))
                held = (GetAsyncKeyState((int)key) & 0x8000) != 0;

            if (held == pushToTalkHeld)
                return;

            pushToTalkHeld = held;
            if (held)
                await BeginTemporaryMicAsync();
            else
                await EndTemporaryMicAsync();
        }
        catch (Exception ex)
        {
            AlifeLog.LogError(ex);
            pushToTalkHeld = false;
            await EndTemporaryMicAsync();
        }
        finally
        {
            Interlocked.Exchange(ref pushToTalkUpdating, 0);
        }
    }
}
#endif
