using Alife.Foundation;

namespace Alife.Framework;

public abstract class PipEnvironmentInstaller : IEnvironmentInstaller
{
    public string EnvironmentName => "pip";
    public async Task InstallEnvironment(IEnumerable<KeyValuePair<string, string>> environment, IProgress<string>? progress = null)
    {
        KeyValuePair<string, string>[] packages = environment.ToArray();
        await InstallRequirements(packages, progress);
        AlifeLog.LogInformation($"pip 环境安装完成：{string.Join(", ", packages.Select(package => package.Key))}");
    }

    protected abstract Task InstallRequirements(IList<KeyValuePair<string, string>> items, IProgress<string>? progress);
}
