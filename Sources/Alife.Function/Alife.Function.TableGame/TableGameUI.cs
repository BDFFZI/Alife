using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.TableGame;

/// <summary>
/// 游戏中心控制全屏显示与音乐焦点。回聊天时保留音乐焦点，切换游戏时才转移。
/// </summary>
public abstract class TableGameUI : ComponentBase
{
    [Parameter] public bool Opened { get; set; }
    [Parameter] public bool HasMusicFocus { get; set; } = true;
    [Parameter] public EventCallback CloseRequested { get; set; }

    bool hadMusicFocus = true;

    protected override Task OnParametersSetAsync()
    {
        if (hadMusicFocus == HasMusicFocus)
            return Task.CompletedTask;
        hadMusicFocus = HasMusicFocus;
        return OnMusicFocusChangedAsync();
    }

    protected virtual Task OnMusicFocusChangedAsync() => Task.CompletedTask;

    protected Task RequestCloseAsync()
    {
        return CloseRequested.InvokeAsync();
    }
}
