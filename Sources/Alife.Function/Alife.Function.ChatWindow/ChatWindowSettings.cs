namespace Alife.Function.ChatWindow;

internal sealed class ChatWindowSettings
{
    public const string StorageKey = "Settings/ChatSettings";

    public string UserTag { get; set; } = "[源(ChatWindow)]";
    public bool ShowReasoning { get; set; } = true;
}
