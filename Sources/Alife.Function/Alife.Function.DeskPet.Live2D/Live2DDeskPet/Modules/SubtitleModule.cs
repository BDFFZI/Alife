using System;
using System.Threading;

namespace Alife.Function.DeskPet;

public class SubtitleModule : IPetModule, IDisposable
{
    public string CssCode => @"
#bubble-container {
    position:fixed; top:2%; left:50%;
    transform:translateX(-50%) scale(var(--ui-scale));
    transform-origin:top center; width:250px;
    pointer-events:none; z-index:1000;
    opacity:0; transition:opacity 0.3s ease;
}
#bubble-container.show { opacity:1; }
#bubble {
    background:rgba(255,255,255,0.9);
    backdrop-filter:blur(8px); border-radius:18px;
    padding:12px 16px; font-family:'Microsoft YaHei',sans-serif;
    font-size:14px; color:#444;
    box-shadow:0 4px 15px rgba(0,0,0,0.1);
    border:1px solid rgba(255,255,255,0.5);
    position:relative; line-height:1.5;
}
#bubble::after {
    content:''; position:absolute; bottom:-8px; left:50%;
    transform:translateX(-50%);
    border-left:8px solid transparent;
    border-right:8px solid transparent;
    border-top:8px solid rgba(255,255,255,0.9);
}
";

    public string HtmlCode => "<div id='bubble-container'><div id='bubble'></div></div>";

    public string JsCode => @"
messageBus.on('bubble', (msg) => {
    document.getElementById('bubble').innerText = msg.text;
    document.getElementById('bubble-container').classList.add('show');
});
messageBus.on('hide-bubble', () => {
    document.getElementById('bubble-container').classList.remove('show');
});
";

    public event Action? Showed;
    public event Action? Hid;

    public void Show(string text)
    {
        bridge.SendMessage("bubble", new { text });
        hideTimer.Change(Math.Max(text.Length * 200, 1500), Timeout.Infinite);
        if (isShowing == false)
        {
            isShowing = true;
            Showed?.Invoke();
        }
    }

    public void Hide()
    {
        hideTimer.Change(Timeout.Infinite, Timeout.Infinite);
        bridge.SendMessage("hide-bubble");
        if (isShowing)
        {
            isShowing = false;
            Hid?.Invoke();
        }
    }

    readonly PetWindow bridge;
    readonly Timer hideTimer;
    bool isShowing;

    public SubtitleModule(PetWindow bridge)
    {
        this.bridge = bridge;
        hideTimer = new Timer(_ => Hide());
    }

    public void Dispose() => hideTimer.Dispose();
}
