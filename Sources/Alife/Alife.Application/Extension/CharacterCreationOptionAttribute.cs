using Microsoft.AspNetCore.Components;

namespace Alife.Framework;

[System.ComponentModel.DisplayName("角色创建")]
public sealed class CharacterCreationOptionAttribute(string name, string iconType, int order = 0) : ExtensionAttribute
{
    public override string Name { get; } = name;
    public string IconType { get; } = iconType;
    public int Order { get; } = order;
}

/// <summary>宿主确定角色名和默认模块后调用 Configure，再保存头像和角色。</summary>
public sealed record CharacterCreationRequest(string Name, Action<Character>? Configure = null, byte[]? Avatar = null);

/// <summary>选中后由组件显示自己的弹窗。提交请求前，宿主不会创建角色。</summary>
public abstract class CharacterCreationOption : ComponentBase
{
    [Parameter, EditorRequired] public EventCallback<CharacterCreationRequest?> OnClose { get; set; }

    protected bool Saving { get; private set; }

    protected Task CancelAsync() => Saving ? Task.CompletedTask : OnClose.InvokeAsync(null);

    protected async Task CreateAsync(CharacterCreationRequest request)
    {
        if (Saving || string.IsNullOrWhiteSpace(request.Name)) return;
        Saving = true;
        try { await OnClose.InvokeAsync(request); }
        finally { Saving = false; }
    }
}
