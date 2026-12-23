using System.Linq;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.MessageFormatting;

public sealed class MessageFormattingAttribute : MessageRendererAttribute
{
    public override string Name => "消息美化";

    public override MarkupString? Format(ChatMessage message, ChatActivity? activity)
    {
        XmlFunctionCaller? caller = message.IsUser ? null : activity?.Container.Instances.OfType<XmlFunctionCaller>().FirstOrDefault();
        string? html = ChatMarkup.Format(message, caller?.PlainAreas);
        return html == null ? null : new MarkupString(html);
    }

    public override IMessageDocument ReadDocument(string text) => new ChatHistoryDocument(text);
}
