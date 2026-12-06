using System.Collections;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Alife.Foundation;

namespace Alife.Client;

/// <summary>
/// 客户端功能，可以实现自动帮用户配置软件运行环境。
/// </summary>
class WindowsEnvironment(IAlifeFoundation alifeFoundation)
{
    public bool IsVCRedistReady { get; private set; }
    public bool IsPythonReady { get; private set; }
    public bool IsPipReady { get; private set; }
    public bool IsCudaReady { get; private set; }

    public IReadOnlyList<EnvironmentItem> GetEnvironmentItems()
    {
        SyncEnvironment();
        return [
            new("vcredist", "VC++ 运行库", IsVCRedistReady, true),
            new("python", "Python 3.12", IsPythonReady, true),
            new("pip", "pip", IsPipReady, true),
            new("cuda", "CUDA (需 NVIDIA 显卡支持)", IsCudaReady, false),
        ];
    }
    public Task InstallEnvironmentAsync(string id, IProgress<string>? progress = null) => id switch {
        "vcredist" => InstallVCppRedistAsync(progress),
        "python" => InstallPythonAsync(progress),
        "pip" => InstallPipAsync(progress),
        "cuda" => Task.Run(() => InstallCuda(progress)),
        _ => throw new ArgumentException("Unknown environment item.", nameof(id)),
    };
    /// <summary>
    /// 重新计算设置环境信息，在软件启动和环境变动（安装卸载）后应当执行一次
    /// </summary>
    public void SyncEnvironment()
    {
        RefreshProcessEnvironment();

        //检查 VC++
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "vcruntime140.dll");
            IsVCRedistReady = File.Exists(path);
        }

        //检查python和pip
        {
            string? pythonDirectory = FindPythonDirectory();
            if (pythonDirectory == null)
            {
                IsPythonReady = false;
                IsPipReady = false;
            }
            else
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                Environment.SetEnvironmentVariable("PATH", $"{pythonDirectory}{Path.PathSeparator}{path}");
                IsPythonReady = true;

                string pythonExecutable = Path.Combine(pythonDirectory, "python.exe");
                IsPipReady = WindowsCommand.Run(pythonExecutable, "-m pip --version").ExitCode == 0;
            }
        }

        //检查cuda
        {
            if (IsPythonReady == false || IsPipReady == false)
            {
                IsCudaReady = false;
            }
            else
            {
                string output = WindowsCommand.Run(GetPythonExecutable(), "-c \"import torch; print(torch.version.cuda or 'none')\"").StandardOutput;
                IsCudaReady = output.Contains("12.");
            }
        }
    }

    public async Task InstallVCppRedistAsync(IProgress<string>? progress = null)
    {
        progress?.Report("正在下载 Visual C++ Redistributable...");
        string tempExe = Path.Combine(alifeFoundation.TempFolderPath, "vc_redist.x64.exe");
        await AlifeUtility.DownloadFileAsync("https://aka.ms/vs/17/release/vc_redist.x64.exe", tempExe);

        progress?.Report("正在静默安装 Visual C++ Redistributable...");
        WindowsCommand.Run(tempExe, "/install /quiet /norestart");
        File.Delete(tempExe);

        progress?.Report("Visual C++ 安装完成");
    }
    public async Task InstallPythonAsync(IProgress<string>? progress = null)
    {
        string pyDir = Path.Combine(alifeFoundation.RuntimeFolderPath, "Python312");
        Directory.CreateDirectory(pyDir);

        progress?.Report("正在安装 Python 3.12 嵌入版...");
        await AlifeUtility.DownloadZipFileAsync(
            "https://repo.huaweicloud.com/python/3.12.10/python-3.12.10-embed-amd64.zip",
            pyDir);

        progress?.Report("配置 site-packages...");
        string pthFile = Path.Combine(pyDir, "python312._pth");
        if (File.Exists(pthFile))
        {
            string content = await File.ReadAllTextAsync(pthFile);
            content = content.Replace("#import site", "import site");
            await File.WriteAllTextAsync(pthFile, content);
        }

        progress?.Report("Python 3.12 安装完成");
    }
    public async Task InstallPipAsync(IProgress<string>? progress = null)
    {
        string pythonDirectory = FindPythonDirectory() ?? throw new InvalidOperationException("请先安装 Python");
        string pyExe = Path.Combine(pythonDirectory, "python.exe");

        progress?.Report("正在安装 pip...");
        string pipWheelPath = Path.Combine(AlifePath.TempFolderPath, "pip.whl");
        await AlifeUtility.DownloadFileAsync(await GetPipWheelUrlAsync(), pipWheelPath);

        //嵌入版 Python 没有 ensurepip，直接把 pip 解压进 site-packages，只用 `python -m pip` 调用
        string sitePackages = Path.Combine(pythonDirectory, "Lib", "site-packages");
        Directory.CreateDirectory(sitePackages);
        if (Directory.Exists(Path.Combine(sitePackages, "pip")))
            Directory.Delete(Path.Combine(sitePackages, "pip"), true);
        foreach (string distInfo in Directory.GetDirectories(sitePackages, "pip-*.dist-info"))
            Directory.Delete(distInfo, true);
        await ZipFile.ExtractToDirectoryAsync(pipWheelPath, sitePackages, overwriteFiles: true);
        File.Delete(pipWheelPath);

        WindowsCommand.CommandResult verifyResult = WindowsCommand.Run(pyExe, "-m pip --version");
        if (verifyResult.ExitCode != 0)
            throw new InvalidOperationException($"pip 验证失败（退出码 {verifyResult.ExitCode}）：\n{verifyResult.StandardError}");

        progress?.Report("正在安装 setuptools / wheel...");
        WindowsCommand.CommandResult installResult = WindowsCommand.Run(pyExe,
            "-m pip install setuptools wheel --quiet --no-warn-script-location --disable-pip-version-check");
        if (installResult.ExitCode != 0)
            throw new InvalidOperationException($"setuptools / wheel 安装失败（退出码 {installResult.ExitCode}）：\n{installResult.StandardError}");

        progress?.Report("pip 安装完成");
    }
    public void InstallCuda(IProgress<string>? progress = null)
    {
        if (IsPythonReady == false)
            throw new InvalidOperationException("请先安装 Python");
        if (IsPipReady == false)
            throw new InvalidOperationException("请先安装 pip");

        progress?.Report("正在卸载已有 torch...");
        WindowsCommand.Run(GetPythonExecutable(), "-m pip uninstall torch torchvision -y");

        progress?.Report("正在安装 PyTorch 2.10.0 + CUDA 12.8（可能需要较长时间）...");
        string pytorchIndex = AlifeMirror.TransformUrl("--index-url https://download.pytorch.org/whl/cu128");
        string pipInstall = $"install torch==2.10.0+cu128 torchvision==0.25.0+cu128 {pytorchIndex}";
        WindowsCommand.Run(GetPythonExecutable(), $"-m pip {pipInstall}", line => progress?.Report(line));

        progress?.Report("CUDA 安装完成");
    }

    string GetPythonExecutable()
    {
        string? pythonDirectory = FindPythonDirectory();
        if (pythonDirectory == null)
            throw new InvalidOperationException("请先安装 Python");
        return Path.Combine(pythonDirectory, "python.exe");
    }

    /// <summary>
    /// 官方 get-pip.py 的下载地址国内经常超时，改为从当前配置的 PyPI 索引取最新的纯 Python pip wheel，
    /// 索引默认是新手流程里配置的阿里云镜像。
    /// </summary>
    async Task<string> GetPipWheelUrlAsync()
    {
        string indexUrl = AlifeMirror.MirrorEnvironmentVariables.TryGetValue("PIP_INDEX_URL", out string? configuredIndexUrl)
            ? configuredIndexUrl
            : "https://pypi.org/simple/";
        string pageUrl = $"{indexUrl.TrimEnd('/')}/pip/";

        string html = await AlifeUtility.FetchStringAsync(pageUrl);
        Version latestVersion = new(0, 0);
        string? latestUrl = null;
        foreach (Match match in Regex.Matches(html, "href=\"(?<path>[^\"]+/pip-(?<version>\\d+(\\.\\d+)*)-py3-none-any\\.whl)[^\"]*\""))
        {
            Version version = Version.Parse(match.Groups["version"].Value);
            if (version <= latestVersion)
                continue;
            latestVersion = version;
            latestUrl = new Uri(new Uri(pageUrl), match.Groups["path"].Value).AbsoluteUri;
        }

        if (latestUrl == null)
            throw new InvalidOperationException($"未在 {pageUrl} 找到可用的 pip 安装包");
        return latestUrl;
    }

    string? FindPythonDirectory()
    {
        //优先使用 Runtime 中的沙盒 python
        string runtimePy = Path.Combine(alifeFoundation.RuntimeFolderPath, "Python312");
        if (File.Exists(Path.Combine(runtimePy, "python.exe")))
            return runtimePy;

        //否则尝试使用环境中的 Python
        string? paths = Environment.GetEnvironmentVariable("Path");
        if (paths != null)
        {
            foreach (string path in paths.Split(";"))
            {
                if (path.Contains("WindowsApps"))
                    continue; //避开微软的假python
                if (File.Exists(Path.Combine(path, "python.exe")))
                    return path;
            }
        }

        return null;
    }

    /// <summary>
    /// 安装程序写入的环境变量不会自动同步到当前进程，需要从注册表重新读取。
    /// </summary>
    void RefreshProcessEnvironment()
    {
        //PATH 需要合并机器和用户两处，并展开 %SystemRoot% 之类的占位符
        string? machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine);
        string? userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User);
        string mergedPath = string.Join(Path.PathSeparator.ToString(),
            new[] { machinePath, userPath }.Where(p => !string.IsNullOrWhiteSpace(p)));
        if (mergedPath.Length > 0)
            Environment.SetEnvironmentVariable("Path", Environment.ExpandEnvironmentVariables(mergedPath));

        //其余变量以 机器->用户 的顺序覆盖
        foreach (var target in new[] { EnvironmentVariableTarget.Machine, EnvironmentVariableTarget.User })
        {
            foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables(target))
            {
                string? key = entry.Key.ToString();
                string? value = entry.Value?.ToString();
                if (string.IsNullOrEmpty(key) || key == "Path")
                    continue;
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
