#if ANDROID
namespace Alife.Function.Auditory;

public partial class AuditoryService
{
    private partial bool StartPushToTalkMonitor() => false;

    private partial void StopPushToTalkMonitor()
    {
    }
}
#endif
