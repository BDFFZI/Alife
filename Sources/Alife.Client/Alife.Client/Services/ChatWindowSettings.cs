namespace Alife.Framework;

public sealed class ChatWindowSettings
{
    public const string StorageKey = "Settings/ChatSettings";

    public string UserTag { get; set; } = "[源(ChatWindow)]";
    public bool ShowReasoning { get; set; } = true;
}
