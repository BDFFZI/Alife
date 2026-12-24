using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Alife.Foundation;

namespace Alife.Framework;
public partial class PluginLoadContext
{
    public static PluginLoadContext? RootPluginContext { get; set; }
    static readonly Dictionary<string, Assembly> LoadedAssemblies = new();
    static readonly Dictionary<Assembly, PluginLoadContext> AssemblyOwners = new();
}
public partial class PluginLoadContext(string name, string[] unmanagedDirectories)
    : AssemblyLoadContext(isCollectible: true, name: name), IAsyncDisposable
{
    public bool IsDisposed => isDisposed;
    public event Func<Task>? Disposed;
    
    public Assembly LoadDll(string dllPath)
    {
        string pdbPath = Path.ChangeExtension(dllPath, ".pdb");
        var dllStream = new MemoryStream(File.ReadAllBytes(dllPath));
        MemoryStream? pdbStream = File.Exists(pdbPath) ? new MemoryStream(File.ReadAllBytes(pdbPath)) : null;
        Assembly assembly = LoadFromStream(dllStream, pdbStream);
        dllStream.Dispose();
        pdbStream?.Dispose();

        string? assemblyName = assembly.GetName().Name;
        if (assemblyName != null)
        {
            LoadedAssemblies.Add(assemblyName, assembly);
            AssemblyOwners.Add(assembly, this);
        }

        return assembly;
    }
    public async ValueTask DisposeAsync()
    {
        if (isDisposed)
            return;
        isDisposed = true;

        foreach (PluginLoadContext childContext in childContexts.ToArray())
            await childContext.DisposeAsync();
        foreach (PluginLoadContext parentContext in parentContexts.ToArray())
            parentContext.childContexts.Remove(this);
        parentContexts.Clear();

        foreach (Assembly assembly in Assemblies)
        {
            string? assemblyName = assembly.GetName().Name;
            if (assemblyName == null)
                continue;

            LoadedAssemblies.Remove(assemblyName);
            AssemblyOwners.Remove(assembly);
        }

        Unload();

        if (Disposed != null)
        {
            try
            {
                await Task.WhenAll(Disposed.GetInvocationList()
                    .Cast<Func<Task>>()
                    .Select(func => func()));
            }
            catch (Exception e)
            {
                AlifeLog.LogError(e);
            }
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name != null && LoadedAssemblies.TryGetValue(assemblyName.Name, out Assembly? load))
        {
            var parent = AssemblyOwners[load];
            parent.childContexts.Add(this);
            parentContexts.Add(parent);

            return load;
        }

        return base.Load(assemblyName);
    }
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        if (unmanagedDllName == "__Internal")
            return IntPtr.Zero;

        IEnumerable<string> queryUnmanagedDirectories = unmanagedDirectories;
        if (RootPluginContext != null && this != RootPluginContext)
            queryUnmanagedDirectories = queryUnmanagedDirectories.Concat(RootPluginContext.unmanagedDirectories);

        List<string> fileNames = GetUnmanagedDllFileNames(unmanagedDllName);
        foreach (string dir in queryUnmanagedDirectories)
        {
            foreach (string fileName in fileNames)
            {
                string[] candidatePaths = [
                    Path.Combine(dir, fileName),
                    Path.Combine(dir, "runtimes", rid, "native", fileName)
                ];

                foreach (string path in candidatePaths)
                {
                    if (File.Exists(path))
                        return LoadUnmanagedDllFromPath(path);
                }
            }
        }

        foreach (string fileName in fileNames)
        {
            if (NativeLibrary.TryLoad(fileName, out IntPtr handle))
                return handle;
        }

        return IntPtr.Zero;
    }

    static List<string> GetUnmanagedDllFileNames(string unmanagedDllName)
    {
        string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        string fileName = Path.HasExtension(unmanagedDllName) ? unmanagedDllName : unmanagedDllName + extension;
        List<string> fileNames = [fileName];

        string name = Path.GetFileName(fileName);
        if (name.StartsWith("lib", StringComparison.OrdinalIgnoreCase) == false)
            fileNames.Add(Path.Combine(Path.GetDirectoryName(fileName) ?? string.Empty, "lib" + name));

        return fileNames;
    }

    readonly HashSet<PluginLoadContext> childContexts = new();
    readonly HashSet<PluginLoadContext> parentContexts = new();
    readonly string[] unmanagedDirectories = unmanagedDirectories;
    bool isDisposed;

    readonly string rid = OperatingSystem.IsWindows()
        ? $"win-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}"
        : OperatingSystem.IsAndroid()
            ? $"android-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}"
            : OperatingSystem.IsMacOS()
                ? $"osx-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}"
                : $"linux-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
}
