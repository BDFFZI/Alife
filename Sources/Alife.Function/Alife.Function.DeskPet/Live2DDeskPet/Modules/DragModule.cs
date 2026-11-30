using System;
using System.Drawing;
using System.Text.Json;

namespace Alife.Function.DeskPet;

public class DragModule : IPetModule, IDisposable
{
    public string JsCode => @"
(() => {
    let drag = null;
    window.addEventListener('pointerdown', e => {
        if (!e.isPrimary || e.button !== 0 || !e.target.closest('[data-drag]')) return;
        drag = { id: e.pointerId, lastX: e.screenX, lastY: e.screenY, target: e.target };
        e.target.setPointerCapture(e.pointerId);
        postMessage({type:'drag_start'});
    });
    window.addEventListener('pointermove', e => {
        if (!drag || drag.id !== e.pointerId) return;
        const stepX = Math.round(e.screenX-drag.lastX);
        const stepY = Math.round(e.screenY-drag.lastY);
        drag.lastX = e.screenX;
        drag.lastY = e.screenY;
        if (stepX !== 0 || stepY !== 0)
            postMessage({type:'drag_move', x:Math.round(window.screenX+stepX), y:Math.round(window.screenY+stepY)});
    });
    function end(e) { if (drag && drag.id === e.pointerId) drag = null; }
    window.addEventListener('pointerup', e => {
        if (drag && drag.id === e.pointerId) {
            const stepX = Math.round(e.screenX-drag.lastX);
            const stepY = Math.round(e.screenY-drag.lastY);
            if (stepX !== 0 || stepY !== 0)
                postMessage({type:'drag_move', x:Math.round(window.screenX+stepX), y:Math.round(window.screenY+stepY)});
        }
        end(e);
    });
    window.addEventListener('pointercancel', end);
    window.addEventListener('lostpointercapture', end);
})();
";

    readonly PetWindow bridge;
    readonly PetWindow window;

    public DragModule(PetWindow bridge, PetWindow window)
    {
        this.bridge = bridge;
        this.window = window;
        bridge.OnMessage += OnBridgeMessage;
    }
    public void Dispose()
    {
        bridge.OnMessage -= OnBridgeMessage;
    }

    void OnBridgeMessage(string type, JsonElement data)
    {
        switch (type)
        {
            case "drag_move":
                int x = data.GetProperty("x").GetInt32();
                int y = data.GetProperty("y").GetInt32();
                Rectangle moved = new(x, y, window.Bounds.Width, window.Bounds.Height);
                _ = window.SetBoundsAsync(moved);
                break;
        }
    }
}
