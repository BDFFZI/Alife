using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Microsoft.Extensions.Logging;

namespace Alife.Function.Speech;

public static class SpeechModelDownload
{
    public static async Task EnsureAsync(string model, string directory, string[] files, string sha256, ILogger logger,
        IProgress<(string Step, float? Fraction)>? progress, CancellationToken cancellationToken)
    {
        string url = $"https://github.com/BDFFZI/Alife.OfficialPluginStorage/releases/download/{model}-ONNX/{model}-ONNX.zip";
        await Gate.WaitAsync(cancellationToken);
        string staging = Path.Combine(directory, ".download-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (files.All(name => File.Exists(Path.Combine(directory, name)))) return;
            Directory.CreateDirectory(staging);
            progress?.Report(("正在连接语音模型下载源", null));
            logger.LogInformation("正在下载 {Model} ONNX 模型，首次使用需等待下载完成。", model);
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(30));
            string zipPath = Path.Combine(staging, "model.zip");
            await AlifeUtility.DownloadFileAsync(url, zipPath,
                AlifeUtility.CreateDownloadReporter("语音模型", progress, message => logger.LogInformation("{Message}", message)),
                Timeout.InfiniteTimeSpan, timeout.Token);
            logger.LogInformation("语音模型下载完成，正在校验 SHA256...");
            progress?.Report(("正在校验语音模型包", null));
            await using (FileStream input = File.OpenRead(zipPath))
            {
                string actual = Convert.ToHexString(await SHA256.HashDataAsync(input, timeout.Token));
                if (actual != sha256) throw new InvalidDataException("语音模型包 SHA256 校验失败，请重试下载。");
            }
            logger.LogInformation("语音模型校验通过，正在解压...");
            progress?.Report(("正在解压语音模型包", null));
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (string name in files)
                {
                    ZipArchiveEntry entry = archive.GetEntry($"{model}/onnx/{name}")
                        ?? throw new InvalidDataException("语音模型包缺少 " + name);
                    await using Stream input = entry.Open();
                    await using FileStream output = File.Create(Path.Combine(staging, name));
                    await input.CopyToAsync(output, timeout.Token);
                }
            }
            timeout.Token.ThrowIfCancellationRequested();
            // Publish only a fully downloaded and verified set; cancellation never leaves partial files.
            foreach (string name in files) File.Move(Path.Combine(staging, name), Path.Combine(directory, name), overwrite: true);
            logger.LogInformation("{Model} ONNX 模型已下载并校验完成。", model);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
            finally { Gate.Release(); }
        }
    }

    static readonly SemaphoreSlim Gate = new(1, 1);
}
