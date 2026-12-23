using Alife.Foundation;

namespace Alife.Framework;

public class PluginSystem
{
    public event Action? PluginSynced;
    public PluginMarket PluginMarket => pluginMarket;
    public PluginContext PluginContext => pluginContext;

    /// <summary>
    /// 云端拉取插件
    /// </summary>
    public Task SyncOnlinePluginPackages(IProgress<(string Step, float? Fraction)>? progress = null) =>
        pluginMarket.SyncOnlinePluginPackagesAsync(progress);

    /// <summary>
    /// 刷新本地插件。
    /// 安装卸载插件时会自动同步，因此默认情况下无需调用，只有手动修改插件清单等数据后，才会用到此函数来主动同步。
    /// </summary>
    public Task SyncLocalPluginEnvironment(bool reloadEnvironment = true,
        IProgress<(string Step, float? Fraction)>? progress = null) =>
        pluginContext.SyncPluginEnvironment(reloadEnvironment, progress == null ? null : new StageProgress(progress));

    public IReadOnlyDictionary<string, PluginPackage> GetAllOnlinePlugins()
    {
        return pluginMarket.AllPluginPackages;
    }

    public IReadOnlyDictionary<string, PluginManifest> GetAllLocalPlugins()
    {
        return pluginContext.AllPluginManifests;
    }

    public List<PluginPackage> GetForceUpgradedPlugins()
    {
        return GetAllOnlinePlugins().Values.Where(NeedForceUpgrade).ToList();

        bool NeedForceUpgrade(PluginPackage pluginPackage)
        {
            string? installedVersion = GetInstalledVersion(pluginPackage.Id);
            if (installedVersion == null || pluginPackage.Releases == null)
                return false;

            int clientMajor = DependencyResolver.GetMajorVersion(AlifeContext.AppVersion);
            int installedMajor = DependencyResolver.GetMajorVersion(installedVersion);

            if (installedMajor >= clientMajor)
                return false;

            return pluginPackage.Releases.Keys.Any(v => DependencyResolver.GetMajorVersion(v) == clientMajor);
        }
    }

    public bool IsInstalled(string pluginId)
    {
        return GetAllLocalPlugins().ContainsKey(pluginId);
    }

    public bool IsClientCompatible(string pluginVersion)
    {
        return DependencyResolver.GetMajorVersion(pluginVersion) <= DependencyResolver.GetMajorVersion(AlifeContext.AppVersion);
    }

    public bool HasUpdate(PluginPackage pluginPackage)
    {
        string? installedVersion = GetInstalledVersion(pluginPackage.Id);
        if (installedVersion == null || pluginPackage.Releases == null)
            return false;

        string? latestVersion = GetLatestVersion(pluginPackage);
        if (latestVersion == null || latestVersion == installedVersion)
            return false;

        return DependencyResolver.CompareVersions(installedVersion, latestVersion) < 0;
    }

    public string? GetInstalledVersion(string pluginId)
    {
        if (GetAllLocalPlugins().TryGetValue(pluginId, out PluginManifest pluginManifest))
            return pluginManifest.Version;
        return null;
    }

    public string? GetLatestVersion(PluginPackage pluginPackage)
    {
        return pluginPackage.Releases?.Keys
            .Where(IsClientCompatible)
            .OrderByDescending(v => v, Comparer<string>.Create(DependencyResolver.CompareVersions))
            .FirstOrDefault();
    }

    public async Task InstallPlugins(List<KeyValuePair<PluginPackage, string>> plugins,
        IProgress<(string Step, float? Fraction)>? progress = null)
    {
        //卸载插件并删除其dll，以便在后同步插件环境时重新编译加载
        foreach ((PluginPackage pluginPackage, _) in plugins)
            await pluginContext.ClearPluginDll(pluginPackage.Id);
        //下载新的插件文件
        await pluginMarket.InstallPlugins(plugins, progress);
        //重新加载
        progress?.Report(("正在同步插件依赖环境", null));
        await SyncLocalPluginEnvironment(true, progress);
        List<string> failedPluginIds = plugins
            .Select(pair => pair.Key.Id)
            .Distinct()
            .Where(pluginId => pluginContext.CurrentPluginLoadContexts.ContainsKey(pluginId) == false)
            .ToList();
        if (failedPluginIds.Count > 0)
            throw new Exception($"插件已下载，但未能加载：{string.Join("、", failedPluginIds)}。请查看日志了解详情。");
    }

    public async Task UninstallPlugins(IEnumerable<PluginPackage> pluginPackages)
    {
        foreach (var plugin in pluginPackages)
            await UninstallPluginCore(plugin.Id);
        await pluginContext.SyncPluginEnvironment(false);
    }

    public async Task UninstallPlugin(string pluginId)
    {
        await UninstallPluginCore(pluginId);
        await pluginContext.SyncPluginEnvironment(false);
    }

    public async Task ReloadPlugin(string pluginId, IProgress<(string Step, float? Fraction)>? progress = null)
    {
        await pluginContext.ReloadPluginDll(pluginId, true);
        await SyncLocalPluginEnvironment(false, progress);
    }

    async Task UninstallPluginCore(string pluginId)
    {
        await pluginMarket.UninstallPlugins(pluginId);
        await pluginContext.ClearPluginDll(pluginId);
    }

    sealed class StageProgress(IProgress<(string Step, float? Fraction)> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report((value, null));
    }

    readonly PluginMarket pluginMarket;
    readonly PluginContext pluginContext;

    public PluginSystem(PluginMarket pluginMarket,
        PluginContext pluginContext)
    {
        this.pluginMarket = pluginMarket;
        this.pluginContext = pluginContext;
        pluginMarket.PluginPackageSynced += () => PluginSynced?.Invoke();
        pluginContext.PluginEnvironmentSynced += _ => PluginSynced?.Invoke();
    }
}
