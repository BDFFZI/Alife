using System.Runtime.Loader;
using Alife.Foundation;
using Newtonsoft.Json;

namespace Alife.Framework;

public struct PluginSyncReport
{
    public string[] UnloadedPlugins { get; set; }
    public string[] ReloadedPlugins { get; set; }
}

/// <summary>
/// 一个插件代表一个包含 cs、dll、版本、依赖信息 的文件夹。
/// 插件系统负责安装这些插件依赖的环境，编译 cs 为 dll，以及将他们加载到程序中，从而可以被实际使用。
/// 插件是从软件启动时就被载入的内容，并且将一直常驻，只能重载或加载新插件。
/// </summary>
/// <param name="pluginRootDirectory"></param>
/// <param name="dllOutputDirectory"></param>
/// <param name="environmentInstallers"></param>
/// <param name="codeCompiler"></param>
public class PluginContext(
    string pluginRootDirectory,
    string dllOutputDirectory,
    Dictionary<string, IEnvironmentInstaller> environmentInstallers,
    CSharpCompiler codeCompiler)
{
    public event Func<string, PluginLoadContext, Task>? PluginLoadedAsync;
    public event Func<string, PluginLoadContext, Task>? PluginUnloadedAsync;
    public event Action<PluginSyncReport>? PluginEnvironmentSynced;

    public string PluginRootDirectory => pluginRootDirectory;
    public bool Headless { get; init; }
    public IReadOnlyDictionary<string, PluginLoadContext> CurrentPluginLoadContexts => currentPluginLoadContexts;
    public IReadOnlyDictionary<string, PluginManifest> AllPluginManifests => allPluginManifests;
    public Func<string, PluginManifest> PluginManifestFallback { get; set; } = _ => new PluginManifest() { Version = "0.0.0" };

    /// <summary>
    /// 当插件增加或插件依赖变更时应调用该函数来同步环境。
    /// 调用后会重新解算环境，卸载多余的插件，并加载新增的插件。
    /// </summary>
    public async Task<PluginSyncReport> SyncPluginEnvironment(bool reloadEnvironment = true, IProgress<string>? progress = null)
    {
        PluginSyncReport report = new();

        SyncPluginManifests();
        Dictionary<string, PluginManifest> loadablePlugins = Headless
            ? allPluginManifests.Where(entry => entry.Value.RequiresUI == false).ToDictionary()
            : allPluginManifests;
        if (reloadEnvironment)
        {
            try
            {
                await SyncEnvironment();
            }
            catch (Exception e)
            {
                AlifeLog.LogError(new Exception("环境同步失败，部分插件可能存在异常。", e));
            }
        }
        await SyncPlugin();

        PluginEnvironmentSynced?.Invoke(report);

        return report;

        void SyncPluginManifests()
        {
            allPluginManifests.Clear();
            foreach (var pluginDirectory in Directory.GetDirectories(pluginRootDirectory))
            {
                string pluginId = Path.GetFileName(pluginDirectory);
                try
                {
                    LoadPluginManifest(pluginId);
                }
                catch (Exception e)
                {
                    AlifeLog.LogError(new Exception($"加载 {pluginId} 插件清单失败。", e));
                }
            }
        }

        async Task SyncEnvironment()
        {
            //汇总所有环境依赖
            Dictionary<string, List<KeyValuePair<string, string>>> allEnvironments = new();
            foreach (PluginManifest dependency in loadablePlugins.Values)
            {
                foreach (KeyValuePair<string, Dictionary<string, string>> dependencyEnvironment in dependency.GetEffectiveEnvironments())
                {
                    if (allEnvironments.TryGetValue(dependencyEnvironment.Key, out List<KeyValuePair<string, string>>? environment) == false)
                        allEnvironments.Add(dependencyEnvironment.Key, environment = new List<KeyValuePair<string, string>>());
                    environment.AddRange(dependencyEnvironment.Value);
                }
            }

            //确认环境支持
            foreach (string environmentType in allEnvironments.Keys)
            {
                if (environmentInstallers.ContainsKey(environmentType) == false)
                    throw new NotSupportedException($"不支持的环境类型 {environmentType}，请检查环境字段是否填写错误。");
            }

            //安装环境
            foreach ((string environmentType, List<KeyValuePair<string, string>> environment) in allEnvironments)
            {
                progress?.Report($"正在安装 {environmentType} 依赖…");
                await environmentInstallers[environmentType].InstallEnvironment(environment, progress);
            }
        }

        async Task SyncPlugin()
        {
            report.UnloadedPlugins = currentPluginLoadContexts.Keys
                .Where(pluginId => loadablePlugins.ContainsKey(pluginId) == false)
                .ToArray();

            //清除已不在的插件
            foreach (string pluginId in report.UnloadedPlugins)
            {
                if (currentPluginLoadContexts.TryGetValue(pluginId, out PluginLoadContext? context))
                    await context.DisposeAsync();
            }

            report.ReloadedPlugins = loadablePlugins.Keys
                .Where(pluginId => !currentPluginLoadContexts.ContainsKey(pluginId))
                .ToArray();

            //加载新增的插件
            using CompilationScope scope = new(codeCompiler);
            foreach (string pluginId in report.ReloadedPlugins)
            {
                try
                {
                    if (currentPluginLoadContexts.ContainsKey(pluginId) == false)
                    {
                        progress?.Report($"正在编译并加载插件：{pluginId}");
                        await ReloadPluginDll(pluginId, scope);
                    }
                }
                catch (Exception e)
                {
                    AlifeLog.LogError(new Exception($"加载 {pluginId} 插件失败。", e));
                }
            }
        }
    }
    public async Task ReloadPluginDll(string pluginId, bool recompile = false)
    {
        using CompilationScope scope = new(codeCompiler);
        await ReloadPluginDll(pluginId, scope, recompile);
    }
    async Task ReloadPluginDll(string pluginId, CompilationScope scope, bool recompile = false)
    {
        PluginManifest pluginManifest = LoadPluginManifest(pluginId);
        if (Headless && pluginManifest.RequiresUI)
            throw new NotSupportedException($"插件 {pluginId} 需要图形界面，无法在无头模式下加载。");

        //卸载旧dll
        if (currentPluginLoadContexts.TryGetValue(pluginId, out PluginLoadContext? pluginLoadContext))
            await pluginLoadContext.DisposeAsync();
        if (recompile)
            DeletePluginCompiledFiles(pluginId);

        //确保依赖插件环境存在
        if (pluginManifest.Dependencies != null)
        {
            foreach ((string dependentPluginId, string _) in pluginManifest.Dependencies)
            {
                if (currentPluginLoadContexts.ContainsKey(dependentPluginId) == false)
                    await ReloadPluginDll(dependentPluginId, scope);
            }
        }

        //加载新插件dll
        pluginLoadContext = new(pluginId, [GetPluginDirectoryPath(pluginId)]);
        foreach (string dll in RequirePluginDll(pluginId, scope))
            pluginLoadContext.LoadDll(dll);
        currentPluginLoadContexts.Add(pluginId, pluginLoadContext);
        pluginLoadContext.Disposed += async () => {
            currentPluginLoadContexts.Remove(pluginId);
            if (PluginUnloadedAsync != null)
            {
                try
                {
                    await Task.WhenAll(PluginUnloadedAsync.GetInvocationList()
                        .Cast<Func<string, PluginLoadContext, Task>>()
                        .Select(func => func(pluginId, pluginLoadContext)));
                }
                catch (Exception e)
                {
                    AlifeLog.LogError(e);
                }
            }
        };

        //触发插件重载事件
        if (PluginLoadedAsync != null)
        {
            try
            {
                await Task.WhenAll(PluginLoadedAsync.GetInvocationList()
                    .Cast<Func<string, PluginLoadContext, Task>>()
                    .Select(func => func(pluginId, pluginLoadContext)));
            }
            catch (Exception e)
            {
                AlifeLog.LogError(e);
            }
        }
    }

    public async Task ClearPluginDll(string pluginId)
    {
        {
            if (currentPluginLoadContexts.TryGetValue(pluginId, out PluginLoadContext? value))
                await value.DisposeAsync();
            DeletePluginCompiledFiles(pluginId);
        }

        //同时清理被依赖插件的的dll，以重新编译
        List<string> beDependentPlugins = GetBeDependentPlugins(pluginId);
        foreach (string beDependentPluginId in beDependentPlugins)
        {
            if (currentPluginLoadContexts.TryGetValue(beDependentPluginId, out PluginLoadContext? value))
                await value.DisposeAsync();
            DeletePluginCompiledFiles(beDependentPluginId);
        }
    }
    public async Task ClearAllPluginDll()
    {
        foreach (var pluginLoadContext in currentPluginLoadContexts.Values.ToArray())
            await pluginLoadContext.DisposeAsync();
        Directory.Delete(dllOutputDirectory, true);
        Directory.CreateDirectory(dllOutputDirectory);
    }

    public string GetPluginManifestPath(string pluginId) => Path.Combine(pluginRootDirectory, pluginId, "manifest.json");
    public string GetPluginDirectoryPath(string pluginId) => Path.Combine(pluginRootDirectory, pluginId);
    public string GetPluginCompiledDllPath(string pluginId) => Path.Combine(dllOutputDirectory, pluginId + ".dll");

    public string? GetTypeAttachedPlugin(Type type)
    {
        AssemblyLoadContext? assemblyLoadContext = AssemblyLoadContext.GetLoadContext(type.Assembly);
        if (assemblyLoadContext == null)
            return null;
        string? pluginId = assemblyLoadContext.Name;
        if (pluginId == null || currentPluginLoadContexts.ContainsKey(pluginId) == false)
            return null;
        return pluginId;
    }
    public List<string> GetBeDependentPlugins(string pluginId)
    {
        List<string> dependents = new();
        foreach ((string id, PluginManifest manifest) in AllPluginManifests)
        {
            if (id == pluginId)
                continue;

            Dictionary<string, string>? dependencies = manifest.Dependencies;
            if (dependencies != null && dependencies.ContainsKey(pluginId))
                dependents.Add(id);
        }

        return dependents;
    }


    public PluginManifest LoadPluginManifest(string pluginId)
    {
        if (Directory.Exists(GetPluginDirectoryPath(pluginId)) == false)
            throw new Exception($"插件 {pluginId} 不存在，请确保插件根文件夹中存在该插件目录。");

        string pluginManifestFile = GetPluginManifestPath(pluginId);

        PluginManifest pluginManifest = File.Exists(pluginManifestFile)
            ? JsonConvert.DeserializeObject<PluginManifest>(File.ReadAllText(pluginManifestFile))
            : PluginManifestFallback(pluginId);
        if (string.IsNullOrEmpty(pluginManifest.Version) == false && pluginManifest.Version != "0.0.0")
            allPluginManifests[pluginId] = pluginManifest;

        return pluginManifest;
    }

    readonly Dictionary<string, PluginManifest> allPluginManifests = new();
    readonly Dictionary<string, PluginLoadContext> currentPluginLoadContexts = new();

    void DeletePluginCompiledFiles(string pluginId)
    {
        string pluginCompiledDllPath = GetPluginCompiledDllPath(pluginId);
        File.Delete(pluginCompiledDllPath);
        File.Delete(Path.ChangeExtension(pluginCompiledDllPath, ".pdb"));
    }

    sealed class CompilationScope(CSharpCompiler compiler) : IDisposable
    {
        public CSharpCompiler.CompilationBatch GetBatch() => batch ??= compiler.BeginBatch();
        public void Dispose() => batch?.Dispose();

        CSharpCompiler.CompilationBatch? batch;
    }

    void CompilePluginCode(string pluginId, CompilationScope scope)
    {
        string pluginDirectory = GetPluginDirectoryPath(pluginId);
        if (!Directory.Exists(pluginDirectory))
            throw new Exception($"未找到名为 {pluginId} 的插件目录，每个插件需在插件根目录建立同名子目录作为插件目录");

        if (!allPluginManifests.TryGetValue(pluginId, out PluginManifest pluginManifest))
            throw new Exception($"未找到插件环境信息，请先使用 {nameof(SyncPluginEnvironment)} 同步环境。");

        string[] codeFiles = GetPluginFiles(pluginDirectory, "*.cs");
        if (codeFiles.Length == 0)
            throw new Exception("插件目录中不存在 cs 文件，请确认插件是否真的需要编译代码，且代码文件放在了插件目录中。");

        HashSet<string> dllFiles = GetPluginFiles(pluginDirectory, "*.dll").ToHashSet();
        DependencyResolver pluginDependencyResolver = new();
        AddDependencies(pluginManifest);

        void AddDependencies(PluginManifest pluginManifest)
        {
            if (pluginManifest.Dependencies == null)
                return;

            pluginDependencyResolver.AddDependencies(pluginManifest.Dependencies);

            foreach (string dependencyPlugin in pluginManifest.Dependencies.Keys)
            {
                //验证依赖插件存在
                if (allPluginManifests.TryGetValue(dependencyPlugin, out var manifest) == false)
                    throw new Exception($"未找到依赖的插件 {dependencyPlugin}，请检查依赖的插件 id 填写是否正确，是否存在，或是否已同步插件环境。");

                //验证依赖插件当前版本可用
                if (!pluginDependencyResolver.IsSatisfiedVersion(dependencyPlugin, manifest.Version))
                    throw new Exception($"环境中的 {dependencyPlugin} 插件版本不满足于 {pluginId} 的要求，请更换插件版本，或调整版本号要求。");

                foreach (string pluginDll in RequirePluginDll(dependencyPlugin, scope))
                    dllFiles.Add(pluginDll);
                AddDependencies(manifest);
            }
        }

        scope.GetBatch().Compile(GetPluginCompiledDllPath(pluginId), codeFiles, dllFiles.ToArray());
    }

    List<string> RequirePluginDll(string pluginId, CompilationScope scope)
    {
        List<string> result = new List<string>();

        string pluginDirectory = GetPluginDirectoryPath(pluginId);
        //添加需要编译的dll
        if (GetPluginFiles(pluginDirectory, "*.cs").Length > 0)
        {
            string pluginCompiledDllPath = GetPluginCompiledDllPath(pluginId);
            if (AlifeUtility.IsValidDll(pluginCompiledDllPath, out _) == false)
                CompilePluginCode(pluginId, scope);
            result.Add(pluginCompiledDllPath);
        }

        //添加插件自带的dll
        result.AddRange(GetPluginFiles(pluginDirectory, "*.dll"));

        return result;
    }

    /// <summary>
    /// 枚举插件目录下的源码或 dll 文件。
    /// 跳过 bin、obj 等构建输出目录，避免重复加载项目自身构建出的程序集；
    /// 但保留 obj 下 generated 目录（razor 编译生成的 g.cs），以支持含 razor 的插件项目作为热更新源码加载。
    /// </summary>
    static string[] GetPluginFiles(string path, string searchPattern)
    {
#if DEBUG
        return Directory.EnumerateFiles(path, searchPattern, SearchOption.AllDirectories)
            .Where(file => {
                string relativeDir = Path.GetDirectoryName(file)![path.Length..]
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                if (relativeDir.Contains("Debug", StringComparison.OrdinalIgnoreCase) &&
                    relativeDir.Contains("generated", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (relativeDir.Contains("bin", StringComparison.OrdinalIgnoreCase) ||
                    relativeDir.Contains("obj", StringComparison.OrdinalIgnoreCase))
                    return false;

                return true;
            })
            .ToArray();
#else
        return Directory.GetFiles(path, searchPattern, SearchOption.AllDirectories);
#endif
    }
}
