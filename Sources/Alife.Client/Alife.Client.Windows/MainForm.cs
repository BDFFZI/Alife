using System.Runtime.InteropServices;
using Alife.Foundation;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Alife.Client.Windows;

class MainForm : Form
{
    public MainForm(IServiceProvider provider, IAlifeFoundation alifeFoundation)
    {
        InitializeComponent();
        InitializeTrayIcon();

        void InitializeComponent()
        {
            BlazorWebView blazor = new() {
                HostPage = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"),
                Services = provider,
                Dock = DockStyle.Fill,
            };
            blazor.RootComponents.Add(new RootComponent("#app", typeof(Components.Routes), null));
            blazor.BlazorWebViewInitializing += (_, args) => {
                args.UserDataFolder = Path.Combine(alifeFoundation.RuntimeFolderPath, "AlifeMainWindow");
            };
            blazor.BlazorWebViewInitialized += (_, args) => {
                browser = args.WebView;
                browser.CoreWebView2.WebMessageReceived += OnTitleBarThemeChanged;
            };
            Controls.Add(blazor);

            Text = "Alife";
            float dpiScale = DeviceDpi / 96f;
            ClientSize = new Size((int)(1200 * dpiScale), (int)(700 * dpiScale));
            StartPosition = FormStartPosition.CenterScreen;
            Icon = new Icon(Path.Combine(AppContext.BaseDirectory, "alife-icon.ico"));
        }
        void InitializeTrayIcon()
        {
            NotifyIcon trayIcon = new() {
                Text = "Alife",
                Icon = new Icon(Path.Combine(AppContext.BaseDirectory, "alife-icon.ico")),
            };

            ContextMenuStrip trayMenu = new();
            trayMenu.Items.Add("显示主窗口", null, (_, _) => ShowWindow());
            trayMenu.Items.Add("退出", null, (_, _) => Close());
            trayIcon.ContextMenuStrip = trayMenu;

            trayIcon.MouseClick += (_, e) => {
                if (e.Button == MouseButtons.Left)
                {
                    if (Visible)
                        HideWindow();
                    else
                        ShowWindow();
                }
            };

            trayIcon.Visible = true;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (shuttingDown == false)
        {
            DialogResult result = MessageBox.Show(
                this,
                "是 - 直接关闭\n否 - 最小化到托盘",
                "是否直接关闭应用？",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (result == DialogResult.Yes)
            {
                shuttingDown = true;
                Hide();
                Application.Exit();
            }
            else if (result == DialogResult.No)
            {
                HideWindow();
            }

            e.Cancel = true;
            return;
        }

        base.OnFormClosing(e);
    }

    Rectangle? savedBounds;
    WebView2? browser;
    bool shuttingDown;
    (int Dark, int Background, int Text)? titleBar;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // 进出托盘时更改 ShowInTaskbar 会重建窗口句柄。
        ApplyTitleBarTheme();
    }

    void OnTitleBarThemeChanged(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        const string Prefix = "alife-titlebar:";
        string message = e.TryGetWebMessageAsString();
        if (message.StartsWith(Prefix, StringComparison.Ordinal) == false) return;

        string[] values = message[Prefix.Length..].Split(',');
        titleBar = (values[0] == "dark" ? 1 : 0, ToColorRef(values[1]), ToColorRef(values[2]));
        ApplyTitleBarTheme();

        static int ToColorRef(string color) => ColorTranslator.ToWin32(ColorTranslator.FromHtml(color));
    }

    void ApplyTitleBarTheme()
    {
        if (titleBar is not { } theme || SystemInformation.HighContrast) return;
        const int UseImmersiveDarkMode = 20;
        const int CaptionColor = 35;
        const int TextColor = 36;
        DwmSetWindowAttribute(Handle, UseImmersiveDarkMode, theme.Dark, sizeof(int));
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) == false) return;
        DwmSetWindowAttribute(Handle, CaptionColor, theme.Background, sizeof(int));
        DwmSetWindowAttribute(Handle, TextColor, theme.Text, sizeof(int));
    }

    void ShowWindow()
    {
        if (browser != null)
        {
            browser.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            browser.Show();
        }
        Show();
        ShowInTaskbar = true;

        if (savedBounds.HasValue)
        {
            Rectangle bounds = savedBounds.Value;
            WindowState = FormWindowState.Normal;
            Left = bounds.X;
            Top = bounds.Y;
            Width = bounds.Width;
            Height = bounds.Height;
        }
        else
        {
            WindowState = FormWindowState.Maximized;
        }

        Activate();
    }
    async void HideWindow()
    {
        savedBounds = WindowState == FormWindowState.Normal ? new Rectangle(Left, Top, Width, Height) : null;
        // 仅隐藏父窗体不会让 WebView2 控制器及时进入可挂起状态。
        browser?.Hide();
        ShowInTaskbar = false;
        WindowState = FormWindowState.Minimized;
        Hide();
        if (browser == null) return;
        browser.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        await browser.CoreWebView2.TrySuspendAsync();
    }
}
