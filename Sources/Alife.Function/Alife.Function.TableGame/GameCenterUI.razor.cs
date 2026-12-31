#if WINDOWS
using Alife.Client;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
#endif

namespace Alife.Function.TableGame;

public partial class GameCenterUI
{
#if WINDOWS
    Form? window;
    FormBorderStyle border;
    FormWindowState state;
    Rectangle bounds;
#endif

    void EnterFullscreen()
    {
#if WINDOWS
        // 同进程还有插件创建的独立窗口，只改变宿主主窗体。
        window = Application.OpenForms.Cast<Form>().SingleOrDefault(form =>
            form is not IAlifeWindow && form.GetType().Assembly == Assembly.GetEntryAssembly());
        if (window == null)
            return;
        border = window.FormBorderStyle;
        state = window.WindowState;
        bounds = state == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
        Rectangle screen = Screen.FromControl(window).Bounds;
        window.WindowState = FormWindowState.Normal;
        window.FormBorderStyle = FormBorderStyle.None;
        window.Bounds = screen;
#endif
    }

    void RestoreWindow()
    {
#if WINDOWS
        if (window is not { IsDisposed: false })
            return;
        window.WindowState = FormWindowState.Normal;
        window.FormBorderStyle = border;
        window.Bounds = bounds;
        window.WindowState = state;
        window = null;
#endif
    }
}
