using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Alife.Foundation;

namespace Alife.Client.Windows;

sealed class WindowsAlifeTray : IAsyncDisposable
{
    public WindowsAlifeTray(Form owner, string title, Func<Task> onClick)
    {
        this.owner = owner;
        this.onClick = onClick;
        notifyIcon = new NotifyIcon {
            Text = title,
            Icon = owner.Icon,
            Visible = true,
        };
        notifyIcon.MouseClick += OnMouseClick;
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
            return;
        disposed = true;

        await owner.InvokeAsync(() => {
            notifyIcon.Visible = false;
            notifyIcon.Dispose();
        });
    }

    async void OnMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;

        try {
            await onClick();
        } catch (Exception exception) {
            AlifeLog.LogError(exception);
        }
    }

    readonly Form owner;
    readonly NotifyIcon notifyIcon;
    readonly Func<Task> onClick;
    bool disposed;
}
