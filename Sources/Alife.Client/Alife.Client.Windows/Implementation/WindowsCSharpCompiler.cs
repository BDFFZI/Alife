using System.Reflection;
using System.Runtime.Loader;
using Alife.Framework;

namespace Alife.Client.Windows;

class WindowsCSharpCompiler : CSharpCompiler
{
    public WindowsCSharpCompiler()
    {
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "Microsoft.Windows.SDK.NET.dll"));
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "WinRT.Runtime.dll"));
        SetBasicDlls(GetAppCompilingAssemblies());
    }

    protected override IEnumerable<string> GetAssemblyReferenceFiles(IEnumerable<Assembly> assemblies)
    {
        return assemblies
            .Select(assembly => assembly.Location)
            .Where(location => string.IsNullOrEmpty(location) == false && File.Exists(location));
    }
}
