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

    private partial void StartPushToTalkMonitor()
    {
        pushToTalkTimer ??= new System.Threading.Timer(_ => _ = UpdatePushToTalkAsync(), null, 0, 50);
    }

    private partial void StopPushToTalkMonitor()
    {
        pushToTalkTimer?.Dispose();
        pushToTalkTimer = null;
        if (pushToTalkHeld)
        {
            pushToTalkHeld = false;
            StopMicrophoneRecognition();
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
                await StartMicrophoneRecognition();
            else
                StopMicrophoneRecognition();
        }
        catch (Exception ex)
        {
            AlifeLog.LogError(ex);
            pushToTalkHeld = false;
            StopMicrophoneRecognition();
        }
        finally
        {
            Interlocked.Exchange(ref pushToTalkUpdating, 0);
        }
    }
}
#endif
