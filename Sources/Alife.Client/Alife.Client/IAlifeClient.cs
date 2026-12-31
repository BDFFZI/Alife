namespace Alife.Client;

public sealed record EnvironmentItem(string Id, string Name, bool IsReady, bool IsRequired);

public interface IAlifeClient
{
    #region 客户端更新功能

    /// <summary>
    /// 下载并安装指定版本的客户端更新，完成后重启客户端。
    /// </summary>
    /// <param name="version">目标版本号，不含前缀 v</param>
    /// <param name="onProgress">下载进度回调，参数为 0-100</param>
    Task UpgradeClient(string version, Action<int>? onProgress = null);

    #endregion

    #region 自定义路径功能

    void SetStorageFolderPath(string path);
    void SetRuntimeFolderPath(string path);
    void SetTempFolderPath(string path);

    #endregion

    #region 开机自启功能

    bool GetAutoStart();
    void SetAutoStart(bool value);

    #endregion

    #region 新手引导

    /// <summary>
    /// 获取推荐安装的插件 Id 列表。
    /// </summary>
    IReadOnlyList<string> GetRecommendedPluginIds() => [
        //基础能力
        "Alife.Function.Developer",
        "Alife.Function.Memory",
        "Alife.Function.MessageFilter",
        "Alife.Function.Neighbor",
        "Alife.Function.SystemEvent",
        "Alife.Function.TimedTask",
        //客户端
        "Alife.Function.Assistant",
        "Alife.Function.CharacterPresets",
        "Alife.Function.ChatHistory",
        "Alife.Function.ChatWindow",
        "Alife.Function.TokenStatistics",
        //功能接口
        "Alife.Function.FunctionCaller",
        "Alife.Function.Mcp",
        "Alife.Function.Skill",
        //实用工具
        "Alife.Function.Browser",
        "Alife.Function.ComputerUse",
        "Alife.Function.Execution",
        "Alife.Function.FileService",
        "Alife.Function.Todo",
        //交互
        "Alife.Function.Auditory",
        "Alife.Function.DeskPet",
        "Alife.Function.Speech",
        "Alife.Function.Vision",
        //模型
        "Alife.Function.Auditory.SenseVoice",
        "Alife.Function.AuditoryKeyword.Zipformer",
        "Alife.Function.DeskPet.Video",
        "Alife.Function.Language.OpenAI",
        "Alife.Function.Ocr.Rapid",
        "Alife.Function.Speech.BertVITS2",
    ];

    /// <summary>
    /// 获取按需安装的可选插件 Id 列表。
    /// </summary>
    IReadOnlyList<string> GetOptionalPluginIds() => [
        "Alife.Function.QChat",
        "Alife.Function.GameCompanion",
        "Alife.Function.McAgent",
        "Alife.Function.TableGame",
        "Alife.Function.VirtualWorld",
    ];

    #endregion

    #region 环境安装功能

    IReadOnlyList<EnvironmentItem> GetEnvironmentItems();
    Task InstallEnvironmentAsync(string id, IProgress<string>? progress = null);

    #endregion
}

/// <summary>
/// 一个特殊回调，其发生在系统初始化前，但UI进度条显示时，可借此实现一些用户友好的额外的初始化工作
/// </summary>
public interface IAlifeClientInitialize
{
    Task OnInitializeAsync(IProgress<string>? progress);
}

/// <summary>
/// 一个特殊回调，其发生在系统初始化后，但UI进度条消失前，可借此实现一些用户友好的额外的初始化后工作
/// </summary>
public interface IAlifeClientInitialized
{
    Task OnInitializedAsync(IProgress<string>? progress);
}