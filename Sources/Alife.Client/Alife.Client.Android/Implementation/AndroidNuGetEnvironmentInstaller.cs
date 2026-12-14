using Alife.Framework;
using NuGet.Frameworks;

namespace Alife.Client.Android;

sealed class AndroidNuGetEnvironmentInstaller(CSharpCompiler csharpCompiler) : NuGetEnvironmentInstaller(csharpCompiler)
{
    protected override NuGetFramework GetTargetFramework()
    {
        int targetSdkVersion = (int)global::Android.App.Application.Context.ApplicationInfo!.TargetSdkVersion;
        return NuGetFramework.Parse($"net10.0-android{targetSdkVersion}.0");
    }
}
