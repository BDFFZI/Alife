using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;

namespace Alife.Framework;

/// <summary>
/// 声明一个对话输入框的工具栏按钮；标记的组件类自己就是按钮，图标、提示和点击行为都写在组件里。
/// 聊天窗口只按 <see cref="Order"/> 排序、按开关过滤，然后用 DynamicComponent 渲染。
/// </summary>
[System.ComponentModel.DisplayName("对话工具")]
public sealed class ChatInputToolAttribute : ExtensionAttribute
{
    /// <summary>工具顺序：越大越靠近发送按钮，默认 0 排在最左边。</summary>
    public int Order { get; set; }
}

/// <summary>
/// 对话输入框工具的基类。聊天窗口只提供当前对话、按行追加和行内追加的入口，按钮长什么样、点开后做什么由工具自己决定。
/// </summary>
public abstract class ChatInputTool : ComponentBase
{
    [Parameter] public ChatActivity? ChatActivity { get; set; }
    [Parameter, EditorRequired] public Func<string, Task> AppendText { get; set; } = null!;
    [Parameter] public Func<string, Task> AppendInlineText { get; set; } = null!;
}
