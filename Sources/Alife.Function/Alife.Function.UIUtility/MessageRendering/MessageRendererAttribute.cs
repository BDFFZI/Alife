using Microsoft.AspNetCore.Components;

namespace Alife.Framework;

/// <summary>标记文档组件，同时为对话看板和非 Blazor 窗口提供相同的消息排版。</summary>
[System.ComponentModel.DisplayName("消息排版")]
public abstract class MessageRendererAttribute : ExtensionAttribute
{
    public const string RendererId = "MessageRenderer";

    protected MessageRendererAttribute() => Id = RendererId;

    /// <summary>返回可直接展示的安全 HTML，正文无须排版时返回 null。</summary>
    public abstract MarkupString? Format(ChatMessage message, ChatActivity? activity);
    public abstract IMessageDocument ReadDocument(string text);
}

public interface IMessageDocument
{
    string? Title { get; }
}

public abstract class MessageDocumentView : ComponentBase
{
    [Parameter, EditorRequired] public IMessageDocument Document { get; set; } = null!;
    [Parameter, EditorRequired] public string Query { get; set; } = "";
}
