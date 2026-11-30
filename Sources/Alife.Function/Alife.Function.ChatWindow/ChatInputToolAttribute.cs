using Alife.Framework;

namespace Alife.Function.ChatWindow;

/// <summary>
/// 声明一个对话输入框的工具栏按钮；标记的组件类自己就是按钮，图标、提示和点击行为都写在组件里。
/// 宿主只按 <see cref="Order"/> 排序、按开关过滤，然后用 DynamicComponent 渲染。
/// </summary>
public sealed class ChatInputToolAttribute : UIAttribute
{
    /// <summary>工具顺序：越大越靠近发送按钮，默认 0 排在最左边。</summary>
    public int Order { get; set; }
}
