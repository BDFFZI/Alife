using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Android.App;
using Android.Content;

namespace Alife.Client.Android;

sealed class AndroidAlifeTray : IAsyncDisposable
{
    public AndroidAlifeTray(string title, Func<Task> onClick)
    {
        Context context = global::Android.App.Application.Context;
        NotificationManager notifications = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        if (channelCreated == false) {
            notifications.CreateNotificationChannel(
                new NotificationChannel(ChannelId, "Alife 托盘", NotificationImportance.Low));
            channelCreated = true;
        }

        notificationId = Interlocked.Increment(ref nextNotificationId);
        string action = $"{context.PackageName}.tray.{notificationId}";
        receiver = new TrayReceiver(onClick);
        IntentFilter filter = new(action);
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            context.RegisterReceiver(receiver, filter, ReceiverFlags.NotExported);
        else
            context.RegisterReceiver(receiver, filter);

        Intent intent = new(action);
        intent.SetPackage(context.PackageName);
        PendingIntent pendingIntent = PendingIntent.GetBroadcast(context, notificationId, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
        Notification notification = new Notification.Builder(context, ChannelId)
            .SetContentTitle(title)
            .SetContentText("点击显示或隐藏窗口")
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(pendingIntent)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .Build();
        notifications.Notify(notificationId, notification);
    }

    public ValueTask DisposeAsync()
    {
        if (disposed)
            return ValueTask.CompletedTask;
        disposed = true;

        Context context = global::Android.App.Application.Context;
        NotificationManager notifications = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        notifications.Cancel(notificationId);
        context.UnregisterReceiver(receiver);
        return ValueTask.CompletedTask;
    }

    const string ChannelId = "alife-tray";
    static int nextNotificationId = 1000;
    static bool channelCreated;
    readonly int notificationId;
    readonly BroadcastReceiver receiver;
    bool disposed;

    sealed class TrayReceiver(Func<Task> onClick) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent) => _ = InvokeAsync();

        async Task InvokeAsync()
        {
            try {
                await onClick();
            } catch (Exception exception) {
                AlifeLog.LogError(exception);
            }
        }
    }
}
