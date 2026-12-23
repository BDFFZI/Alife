using System.Text.Json;

namespace Alife.Function.DeskPet;

/// <summary>
/// 悬停淡出模块：鼠标穿透（锁定）开启时，若光标移动到角色身上，则把角色淡为半透明，
/// 便于看穿角色遮挡的画面；光标移开角色后立即恢复不透明。
/// 本模块只消费穿透模块的命中状态，
/// 不做任何命中判定、轮询或脚本执行；命中规则见 <see cref="PetWindow"/> 与 pet.js 的 <c>isOverModelAt</c>。
/// 判定复用 Live2D 命中区域（与双击互动同一套 <c>HitAreas</c>）：
/// 模型未在 model3.json 中声明 HitAreas 时该功能不会生效。
/// </summary>
public class HoverFadeModule : IPetModule
{
    public string CssCode => @"
#canvas { transition:opacity 0.18s ease; }
#canvas.hover-faded { opacity:0.4; }
";
    public string JsCode => @"
(function() {
    var canvas = document.getElementById('canvas');
    messageBus.on('hover_fade', function(msg) {
        canvas.classList.toggle('hover-faded', !!msg.on);
    });
})();
";

    readonly PetWindow bridge;
    readonly MouseThroughModule mouseThroughModule;
    bool isFaded;

    public HoverFadeModule(PetWindow bridge, MouseThroughModule mouseThroughModule)
    {
        this.bridge = bridge;
        this.mouseThroughModule = mouseThroughModule;
        bridge.OnMessage += OnBridgeMessage;
    }

    void OnBridgeMessage(string type, JsonElement _)
    {
        // 解锁后不再推送指针位置，此时就要恢复不透明。
        if (type is "pointer_hit" or "lock_toggle")
            SetFaded(mouseThroughModule.IsCursorOverModel);
    }

    void SetFaded(bool faded)
    {
        if (isFaded == faded)
            return;
        isFaded = faded;
        bridge.SendMessage("hover_fade", new { on = faded });
    }
}
