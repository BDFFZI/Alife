using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.Auditory;

namespace Alife.Function.ChatWindow;

internal readonly record struct ChatListening(bool Available, bool Microphone, bool SystemAudio)
{
    // 浮窗由 OnUpdate 刷新，此时角色已经持有 ContainerLock。
    public static ChatListening Read(ChatActivity activity) => new(Resolve(activity));

    public static async Task<ChatListening> ReadAsync(ChatActivity activity) => new(await ResolveAsync(activity));

    public static async Task<ChatListening> ToggleAsync(ChatActivity activity, bool microphone)
    {
        // 两个窗口共用角色的开关锁，等待系统授权时不占用角色更新锁。
        SemaphoreSlim gate = Gates.GetValue(activity, static _ => new(1, 1));
        await gate.WaitAsync();
        try
        {
            AuditoryService? service = await ResolveAsync(activity);
            if (service == null)
                return default;

            if (microphone == false)
                await service.SetAudioListening(!service.IsListeningActive);
            else if (service.IsRunning)
                service.StopMicrophoneRecognition();
            else
                await service.StartMicrophoneRecognition();
            return new ChatListening(service);
        }
        finally
        {
            gate.Release();
        }
    }

    static readonly ConditionalWeakTable<ChatActivity, SemaphoreSlim> Gates = new();

    ChatListening(AuditoryService? service)
        : this(service != null, service?.IsRunning == true, service?.IsListeningActive == true) { }

    static async Task<AuditoryService?> ResolveAsync(ChatActivity activity)
    {
        await activity.ContainerLock.WaitAsync();
        try
        {
            return Resolve(activity);
        }
        finally
        {
            activity.ContainerLock.Release();
        }
    }

    static AuditoryService? Resolve(ChatActivity activity)
    {
        foreach (object instance in activity.Container.Instances)
            if (instance is AuditoryService { IsStarted: true } service)
                return service;
        return null;
    }
}
