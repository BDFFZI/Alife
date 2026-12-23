using System;
using System.Drawing;
using System.Threading;

namespace Alife.Function.DeskPet;

public class GazeModule : IPetModule, IDisposable
{
    public string JsCode => """
                            messageBus.on('look', (msg) =>{ 
                                model.focus(msg.x, msg.y, msg.instant); 
                            });
                            """;

    readonly PetWindow bridge;
    readonly PetWindow window;
    readonly SubtitleModule subtitleModule;
    readonly Timer resetTimer;

    public GazeModule(PetWindow bridge, PetWindow window, SubtitleModule subtitleModule)
    {
        this.bridge = bridge;
        this.window = window;
        this.subtitleModule = subtitleModule;
        resetTimer = new Timer(_ => LookCenter());

        window.MouseMoved += OnMouseMoved;
        subtitleModule.Showed += OnSubtitleShowed;
        subtitleModule.Hid += OnSubtitleHid;
    }

    public void Dispose()
    {
        window.MouseMoved -= OnMouseMoved;
        subtitleModule.Showed -= OnSubtitleShowed;
        subtitleModule.Hid -= OnSubtitleHid;
        resetTimer.Dispose();
    }

    void OnSubtitleShowed()
    {
        window.MouseMoved -= OnMouseMoved;
        resetTimer.Change(Timeout.Infinite, Timeout.Infinite);
        LookCenter();
    }
    void OnSubtitleHid()
    {
        window.MouseMoved += OnMouseMoved;
    }
    void OnMouseMoved()
    {
        Point point = window.CursorScreenPoint;
        Rectangle rectangle = window.Bounds;
        bridge.SendMessage("look", new {
            x = point.X - rectangle.X, y = point.Y - rectangle.Y, instant = false
        });
        resetTimer.Change(3000, Timeout.Infinite);
    }

    void LookCenter()
    {
        bridge.SendMessage("look", new {
            x = window.Bounds.Width / 2.0f,
            y = window.Bounds.Height / 2.0f,
            instant = false
        });
    }
}