using Microsoft.AspNetCore.Components;

namespace Alife.Framework;

public abstract class ChatWindowBase : CharacterMenu, IAsyncDisposable
{
    public virtual ValueTask DisposeAsync()
    {
        IsDisposed = true;
        Statistics.MessageChanged -= OnMessageChanged;
        Statistics.ChatExceptionThrew -= OnChatExceptionThrew;
        return ValueTask.CompletedTask;
    }

    [Inject] protected ChatMessageStatistics Statistics { get; set; } = null!;
    protected ChatMessage[] Messages { get; private set; } = [];
    protected Exception? ChatException { get; set; }
    protected bool IsDisposed { get; private set; }

    bool pending;
    bool rendering;

    protected override void OnInitialized()
    {
        Statistics.MessageChanged += OnMessageChanged;
        Statistics.ChatExceptionThrew += OnChatExceptionThrew;
        ReadMessages();
    }

    void ReadMessages()
    {
        List<ChatMessage> messages = Statistics.GetMessages(Character.Name);
        lock (messages)
            Messages = messages.ToArray();
    }

    void OnChatExceptionThrew(string name, Exception exception)
    {
        if (name == Character.Name)
            _ = InvokeAsync(() => {
                ChatException = exception;
                StateHasChanged();
            });
    }

    void OnMessageChanged(string name)
    {
        if (name == Character.Name)
            _ = InvokeAsync(RenderMessagesAsync);
    }

    async Task RenderMessagesAsync()
    {
        pending = true;
        if (rendering || IsDisposed) return;
        rendering = true;
        try
        {
            while (pending && IsDisposed == false)
            {
                pending = false;
                ReadMessages();
                StateHasChanged();
                await Task.Delay(60);
            }
        }
        finally
        {
            rendering = false;
        }
    }
}
