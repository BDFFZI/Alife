using Alife.Foundation;
using Alife.Framework;

namespace Alife.Client.Windows;

class WindowsPipEnvironmentInstaller : PipEnvironmentInstaller
{
    protected override async Task InstallRequirements(IList<KeyValuePair<string, string>> items, IProgress<string>? progress)
    {
        string packageListOutput = Path.Combine(AlifePath.RuntimeFolderPath, "PluginEnvironment", "PipPackages.txt");
        await File.WriteAllLinesAsync(packageListOutput, items.Select(dep => $"{dep.Key}{dep.Value}"));
        progress?.Report($"正在安装 Python 依赖：{string.Join("、", items.Select(dep => dep.Key))}");
        WindowsCommand.CommandResult result = WindowsCommand.Run("python", $"-m pip install -r \"{packageListOutput}\"",
            line => progress?.Report(line));
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"pip 安装失败（退出码 {result.ExitCode}）：\n{result.StandardError}");
    }
}
