using Alife.Foundation;

namespace Alife.Client;

/// <summary>
/// 主窗口和独立浮窗共享外观主题，AntDesign 的明暗样式表由宿主布局同步。
/// </summary>
public class UIThemeSystem
{
    public static IReadOnlyDictionary<string, string> Themes { get; } = new Dictionary<string, string> {
        ["light"] = "晴空",
        ["moon"] = "蓝莓",
        ["purple"] = "紫藤",
        ["sakura"] = "樱花",
        ["apricot"] = "蜜杏",
        ["mint"] = "薄荷",
        ["ocean"] = "曜石",
        ["dark"] = "夜幕",
    };

    /// <summary>主题变化事件，宿主布局订阅后把样式表切过去。</summary>
    public event Action? ThemeChanged;

    public string Mode { get; private set; } = ReadMode();

    public void SetTheme(string mode)
    {
        if (Themes.ContainsKey(mode) == false)
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (Mode == mode)
            return;

        Mode = mode;
        AlifeConfig.SetString(SettingsKey, mode);
        ThemeChanged?.Invoke();
    }

    // 只有主动声明主题的本地独立页面才装载客户端配色。
    public string WindowThemeScript => $$"""
        (() => {
            if (location.protocol !== 'file:' || !document.querySelector('meta[name="alife-theme"]')) return;
            document.documentElement.dataset.theme = '{{Mode}}';
            if (document.getElementById('alife-theme')) return;
            const style = document.createElement('style');
            style.id = 'alife-theme';
            style.textContent = {{WindowStyle}};
            document.head.prepend(style);
        })()
        """;

    static readonly string WindowStyle = ReadWindowStyle();

    static string ReadWindowStyle()
    {
        using StreamReader reader = new(typeof(UIThemeSystem).Assembly.GetManifestResourceStream("Alife.Theme.css")!);
        return System.Text.Json.JsonSerializer.Serialize(reader.ReadToEnd());
    }

    const string SettingsKey = "UITheme.Mode";

    static string ReadMode()
    {
        string mode = AlifeConfig.GetString(SettingsKey);
        return Themes.ContainsKey(mode) ? mode : AlifeConfig.GetBool("UITheme.Dark") ? "dark" : "light";
    }
}
