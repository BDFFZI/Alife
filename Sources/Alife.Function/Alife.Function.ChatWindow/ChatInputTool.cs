using System;
using System.Threading.Tasks;
using Alife.Framework;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.ChatWindow;

/// <summary>
/// 对话输入框工具的基类。宿主只提供当前对话、按行追加和行内追加的入口，按钮长什么样、点开后做什么由工具自己决定。
/// </summary>
public abstract class ChatInputTool : ComponentBase
{
    [Parameter] public ChatActivity? ChatActivity { get; set; }
    [Parameter, EditorRequired] public Func<string, Task> AppendText { get; set; } = null!;
    [Parameter] public Func<string, Task> AppendInlineText { get; set; } = null!;
}
