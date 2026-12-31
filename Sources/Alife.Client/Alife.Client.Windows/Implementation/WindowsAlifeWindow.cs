using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Alife.Foundation;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Color = System.Drawing.Color;

namespace Alife.Client.Windows;

[SuppressMessage("ReSharper", "InconsistentNaming")]
sealed partial class WindowsAlifeWindow
{
    const int GWL_EXSTYLE = -20;
    const int WS_EX_TRANSPARENT = 0x20;
    const int SWP_NOSIZE = 0x0001;
    const int SWP_NOMOVE = 0x0002;
    const int SWP_NOZORDER = 0x0004;
    const int SWP_NOACTIVATE = 0x0010;
    const int SWP_NOCOPYBITS = 0x0100;
    static readonly nint HwndTop = 0;

    [DllImport("user32.dll")]
    static extern int GetWindowLong(nint hWnd, int nIndex);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}

sealed partial class WindowsAlifeWindow : Form, IAlifeWindow
{
    public event Action<string>? MessageReceived;
    public event Action<Rectangle>? BoundsChanged;

    public async Task Launch()
    {
        if (InvokeRequired)
        {
            await Invoke(Launch);
            return;
        }
        Show(); //窗口激活后webview才能初始化

        webView = new WebView2 {
            DefaultBackgroundColor = options.Transparent ? Color.Transparent : Color.White,
            Dock = DockStyle.Fill,
        };

        CoreWebView2EnvironmentOptions environmentOptions = new() {
            AdditionalBrowserArguments = "--allow-file-access-from-files",
        }; //允许访问任意位置的文件
        CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
            userDataFolder: Path.Combine(AlifePath.RuntimeFolderPath, "AlifeWebViewData"),
            options: environmentOptions
        );
        await webView.EnsureCoreWebView2Async(environment);

        CoreWebView2 core = webView.CoreWebView2;
        if (options.UserAgent != null)
            core.Settings.UserAgent = options.UserAgent;
        core.WebMessageReceived += OnWebMessageReceived;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(BridgeScript);

        Uri navigateTo = NormalizeUrl(options.Url);
        if (navigateTo.IsFile)
        {
            core.DOMContentLoaded += (_, _) => ApplyTheme();
            theme.ThemeChanged += ApplyTheme;
            Disposed += (_, _) => theme.ThemeChanged -= ApplyTheme;
        }
        core.Navigate(navigateTo.ToString());

        void ApplyTheme()
        {
            if (IsDisposed == false)
                BeginInvoke(() => {
                    if (IsDisposed == false)
                        _ = core.ExecuteScriptAsync(theme.WindowThemeScript);
                });
        }

        Controls.Add(webView);

        static Uri NormalizeUrl(string url)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(url);
            if (Path.IsPathRooted(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
            {
                string path = Path.GetFullPath(url);
                if (!File.Exists(path))
                    throw new FileNotFoundException("Window HTML file not found.", path);
                url = new Uri(path).AbsoluteUri;
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? target) ||
                (target.Scheme is not ("http" or "https" or "file") && url != "about:blank"))
                throw new NotSupportedException("Web windows require an absolute HTTP, HTTPS or file URL, or about:blank.");
            return target;
        }
    }

    public Task ShowAsync()
    {
        if (InvokeRequired)
            return Invoke(ShowAsync);
        Show();
        webView?.Show();
        Activate();
        return Task.CompletedTask;
    }
    public Task HideAsync()
    {
        if (InvokeRequired)
            return Invoke(HideAsync);
        webView?.Hide();
        Hide();
        return Task.CompletedTask;
    }

    public Task SetBoundsAsync(Rectangle bounds)
    {
        if (InvokeRequired)
        {
            Invoke(new Action(() => SetBoundsAsync(bounds)));
            return Task.CompletedTask;
        }

        Rectangle? previousPublished = publishedBounds;
        Size size = Size.Round(bounds.Size * dpiScale);
        Point location = new Point(
            (int)Math.Round(bounds.X * dpiScale) - clientOffsetPs.X,
            (int)Math.Round(bounds.Y * dpiScale) - clientOffsetPs.Y
        );
        Screen targetScreen = Screen.FromRectangle(new Rectangle(location, size));
        Rectangle screen = targetScreen.Bounds;
        int width = Math.Clamp(size.Width, 1, screen.Width);
        int height = Math.Clamp(size.Height, 1, screen.Height);
        // Keep a third visible in each direction, but never less than a finger-sized strip.
        int visibleWidth = Math.Min(width, Math.Max(width / 3, (int)Math.Round(MinVisibleDip * dpiScale)));
        int visibleHeight = Math.Min(height, Math.Max(height / 3, (int)Math.Round(MinVisibleDip * dpiScale)));
        int x = Math.Clamp(location.X, screen.Left + visibleWidth - width, screen.Right - visibleWidth);
        int y = Math.Clamp(location.Y, screen.Top + visibleHeight - height, screen.Bottom - visibleHeight);
        if (options.Transparent && IsHandleCreated && ClientSize != new Size(width, height))
        {
            // 透明无边框窗口移动和缩放一次完成，避免把旧尺寸的 WebView 画面复制到新客户区。
            webView?.Hide();
            try
            {
                if (SetWindowPos(Handle, 0, x, y, width, height, SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOCOPYBITS) == false)
                    throw new System.ComponentModel.Win32Exception();
            }
            finally
            {
                webView?.Show();
            }
        }
        else
        {
            ClientSize = new Size(width, height);
            Location = new Point(x, y);
        }
        Rectangle? applied = GetActualBounds();
        if (applied is { } actual) {
            bool wasClamped = actual != bounds;
            bool actualUnchanged = previousPublished == actual;
            PublishBounds(wasClamped && actualUnchanged);
        }
        return Task.CompletedTask;
    }
    public Task SetTopMostAsync(bool topMost, int priority = 0)
    {
        if (InvokeRequired)
            return Invoke(() => SetTopMostAsync(topMost, priority));
        topMostPriority = priority;
        if (TopMost != topMost) TopMost = topMost;
        return UpdateTopMostOrderAsync();
    }
    public Task SetInputRegionsAsync(Rectangle[]? regions)
    {
        var snapshot = regions?.ToArray();
        if (InvokeRequired)
            return Invoke(() => SetInputRegionsAsync(snapshot));
        mouseInputRegions = snapshot;
        inputRegionTimer.Enabled = snapshot is { Length: > 0 };
        UpdateMouseInputRegion();
        return Task.CompletedTask;
    }

    void UpdateMouseInputRegion()
    {
        Point physical = PointToClient(Cursor.Position);
        var cursor = new PointF(physical.X / dpiScale, physical.Y / dpiScale);
        bool ignore = mouseInputRegions != null && !mouseInputRegions.Any(r =>
            cursor.X >= r.Left && cursor.X < r.Right && cursor.Y >= r.Top && cursor.Y < r.Bottom);
        int style = GetWindowLong(Handle, GWL_EXSTYLE);
        int next = ignore ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        if (next != style) SetWindowLong(Handle, GWL_EXSTYLE, next);
    }

    public Task PostMessageAsync(string messageJson)
    {
        if (InvokeRequired)
        {
            Invoke(new Action(() => PostMessageAsync(messageJson)));
            return Task.CompletedTask;
        }
        WebView2? view = webView;
        if (view == null)
            throw new NotSupportedException("Message channel is only supported on Html windows.");
        view.CoreWebView2.PostWebMessageAsJson(messageJson);
        return Task.CompletedTask;
    }
    public async Task<string?> ExecuteScriptAsync(string script)
    {
        if (InvokeRequired)
        {
            var result = Invoke(() => ExecuteScriptAsync(script));
            return await result;
        }
        WebView2? view = webView;
        if (view == null)
            throw new NotSupportedException("Script execution is only supported on Html windows.");
        TaskCompletionSource<string?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await view.CoreWebView2.ExecuteScriptAsync(script).ContinueWith(t => {
            if (t.IsFaulted)
                tcs.TrySetException(t.Exception?.InnerException ?? t.Exception!);
            else if (t.IsCanceled)
                tcs.TrySetCanceled();
            else
                tcs.TrySetResult(t.Result);
        }, TaskScheduler.Default);
        return await tcs.Task;
    }

    static readonly List<(nint Handle, int Priority)> TopWindows = [];
    static readonly SemaphoreSlim RaiseGate = new(1);
    int topMostPriority;
    readonly UIThemeSystem theme;
    readonly AlifeWindowOptions options;
    readonly float dpiScale;
    Rectangle[]? mouseInputRegions;
    readonly System.Windows.Forms.Timer inputRegionTimer = new() { Interval = 16 };
    WebView2? webView;
    const string BridgeScript = """
                                (function () {
                                    if (window.alifeWindow) return;
                                    const handlers = [];
                                    function postMessage(data) {
                                        try {
                                            if (data && typeof data === 'object' && data.type === 'drag_start')
                                                document.activeElement?.blur?.();
                                            window.chrome.webview.postMessage(
                                                typeof data === 'string' ? data : JSON.stringify(data)
                                            );
                                        } catch { }
                                    }
                                    window.alifeWindow = {
                                        postMessage,
                                        onMessage(handler) {
                                            handlers.push(handler);
                                        },
                                        _dispatch(msg) {
                                            handlers.forEach(function (handler) {
                                                try {
                                                    handler(msg);
                                                } catch (e) {
                                                    console.error('[alifeWindow] handler error:', e);
                                                }
                                            });
                                        },
                                    };
                                    try {
                                        window.chrome.webview.addEventListener('message', function (event) {
                                            let msg = event.data;
                                            if (typeof msg === 'string') {
                                                try { msg = JSON.parse(msg); } catch { return; }
                                            }
                                            window.alifeWindow._dispatch(msg);
                                        });
                                    } catch { }
                                    document.addEventListener('pointerdown', function (event) {
                                        if (event.target?.closest?.('input, textarea, [contenteditable]')) return;
                                        document.activeElement?.blur?.();
                                    }, true);
                                })();
                                """;
    const int MinVisibleDip = 50;
    readonly Point clientOffsetPs;

    public WindowsAlifeWindow(AlifeWindowOptions options, UIThemeSystem theme)
    {
        this.theme = theme;
        this.options = options;
        inputRegionTimer.Tick += (_, _) => {
            // Preserve the input receiver until a press or drag completes.
            if (Control.MouseButtons == MouseButtons.None) UpdateMouseInputRegion();
        };
        Disposed += (_, _) => inputRegionTimer.Dispose();

        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        dpiScale = DeviceDpi / 96f;

        Text = options.Title;
        FormBorderStyle = options.Transparent ? FormBorderStyle.None : options.Resizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedSingle;
        BackColor = options.Transparent ? Color.Red : Color.White;
        TransparencyKey = options.Transparent ? Color.Red : Color.Empty; //当透明掩码的 R!=G 时，可以透明的同时保持鼠标事件
        TopMost = options.TopMost;
        ShowInTaskbar = false;
        ControlBox = false;

        Point clientOrigin = PointToScreen(Point.Empty);
        clientOffsetPs = new Point(
            clientOrigin.X - Location.X,
            clientOrigin.Y - Location.Y
        );

        if (options.Bounds is { } bounds)
        {
            StartPosition = FormStartPosition.Manual;
            SetBoundsAsync(bounds);
        }
        else
        {
            StartPosition = FormStartPosition.CenterScreen;
        }

        string iconPath = Path.Combine(AppContext.BaseDirectory, "alife-icon.ico");
        if (File.Exists(iconPath))
            Icon = new Icon(iconPath);
    }
    public ValueTask DisposeAsync()
    {
        if (InvokeRequired)
        {
            Invoke(DisposeAsync);
            return ValueTask.CompletedTask;
        }
        if (webView != null)
        {
            webView.Dispose();
            webView = null;
        }
        Close();
        return ValueTask.CompletedTask;
    }

    protected override async void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (TopMost) await UpdateTopMostOrderAsync();
    }

    protected override async void SetVisibleCore(bool value)
    {
        // VisibleChanged 早于原生窗口显示，需等 ShowWindow 完成后再按优先级排序。
        base.SetVisibleCore(value);
        if (TopMost && IsHandleCreated) await UpdateTopMostOrderAsync();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        nint handle = Handle;
        lock (TopWindows) TopWindows.RemoveAll(window => window.Handle == handle);
        base.OnHandleDestroyed(e);
    }

    async Task UpdateTopMostOrderAsync()
    {
        nint handle = Handle;
        lock (TopWindows)
        {
            TopWindows.RemoveAll(window => window.Handle == handle);
            if (TopMost == false || Visible == false) return;
            int index = TopWindows.FindLastIndex(window => window.Priority <= topMostPriority) + 1;
            TopWindows.Insert(index, (handle, topMostPriority));
        }

        // 每窗独立 UI 线程，排序请求串行执行，跨线程调整 Z 序时不持列表锁。
        await RaiseGate.WaitAsync().ConfigureAwait(false);
        try
        {
            nint[] raise;
            lock (TopWindows)
                raise = TopWindows.SkipWhile(window => window.Handle != handle).Select(window => window.Handle).ToArray();
            foreach (nint window in raise)
                SetWindowPos(window, HwndTop, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        finally { RaiseGate.Release(); }
    }

    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        PublishBounds();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PublishBounds();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        PublishBounds();
    }

    void PublishBounds(bool force = false)
    {
        Rectangle? actual = GetActualBounds();
        if (actual is not { } actualBounds)
            return;
        if (force == false && publishedBounds is not null && actualBounds == publishedBounds.Value)
            return;

        publishedBounds = actualBounds;
        BoundsChanged?.Invoke(actualBounds);
    }

    Rectangle? GetActualBounds()
    {
        if (IsHandleCreated == false || IsDisposed)
            return null;

        Rectangle client = RectangleToScreen(ClientRectangle);
        return new Rectangle(
            (int)Math.Round(client.X / dpiScale),
            (int)Math.Round(client.Y / dpiScale),
            (int)Math.Round(client.Width / dpiScale),
            (int)Math.Round(client.Height / dpiScale));
    }

    void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? message = e.TryGetWebMessageAsString();
        MessageReceived?.Invoke(message ?? e.WebMessageAsJson);
    }

    Rectangle? publishedBounds;
}
