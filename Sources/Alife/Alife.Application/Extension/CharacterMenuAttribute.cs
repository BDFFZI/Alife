using Microsoft.AspNetCore.Components;

namespace Alife.Framework;

/// <summary>
/// 声明一个角色工作区的菜单项；标记的组件类本身就是菜单内容，须继承 <see cref="CharacterMenu"/> 以接收宿主喂的参数。
/// </summary>
[System.ComponentModel.DisplayName("角色菜单")]
public sealed class CharacterMenuAttribute(
    string name,
    string iconType,
    int order = 0)
    : ExtensionAttribute
{
    public override string Name { get; } = name;

    /// <summary>AntDesign 图标字符串名（kebab-case，如 "comment"）。</summary>
    public string IconType { get; } = iconType;

    /// <summary>菜单顺序：越大越靠上，默认 0 落在最下面。</summary>
    public int Order { get; } = order;
}

/// <summary>
/// 角色工作区菜单内容组件的基类。
/// 角色工作区页面用同一组参数渲染所有菜单组件。
/// 需要标记为菜单项时配合 <see cref="CharacterMenuAttribute"/> 使用。
/// </summary>
public abstract class CharacterMenu : ComponentBase
{
    [Parameter, EditorRequired] public Character Character { get; set; } = null!;
    [Parameter] public ChatActivity? ChatActivity { get; set; }
}
