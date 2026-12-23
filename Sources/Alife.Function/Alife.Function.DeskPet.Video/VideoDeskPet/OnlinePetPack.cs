using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.DeskPet;

internal sealed record OnlinePetPack(string Name, long Size, string Sha256)
{
    internal static async Task<OnlinePetPack[]> ListAsync()
    {
        string document = await AlifeUtility.FetchStringAsync(DirectoryUrl + "README.md", TimeSpan.FromSeconds(15));
        return ReadCatalog(document);
    }

    internal static OnlinePetPack[] ReadCatalog(string document)
    {
        const string marker = "```json";
        int start = document.IndexOf(marker, StringComparison.Ordinal);
        int end = start < 0 ? -1 : document.IndexOf("```", start + marker.Length, StringComparison.Ordinal);
        if (end < 0) throw new InvalidDataException("官方目录中未找到角色列表。");
        OnlinePetPack[] packs = JsonSerializer.Deserialize<OnlinePetPack[]>(document.AsSpan()[(start + marker.Length)..end])
            ?? throw new InvalidDataException("角色列表无效。");
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (OnlinePetPack pack in packs)
        {
            if (pack is null || VideoDeskPetPack.IsPathPart(pack.Name) == false ||
                names.Add(pack.Name) == false || pack.Size is <= 0 or > VideoDeskPetPack.MaxPackBytes || pack.Sha256 is not { Length: 64 })
                throw new InvalidDataException("在线角色的名称、大小或校验值无效。");
        }
        return packs;
    }

    internal async Task InstallAsync(string root, IProgress<(string Step, float? Fraction)>? progress = null)
    {
        Directory.CreateDirectory(root);
        VideoDeskPetPack.CheckRealPath(root);
        string destination = Path.Combine(root, Name);
        if (Path.Exists(destination))
            throw new IOException($"目录“{Name}”已存在，请先移走同名文件或目录。");

        // 点号开头的暂存目录不会被本地角色扫描识别。校验通过后在同一卷内一次移入。
        string staging = Directory.CreateDirectory(Path.Combine(root, "." + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string zip = Path.Combine(staging, ".download");
            string url = DirectoryUrl + Uri.EscapeDataString($"{Name}.zip") + "?v=" + Uri.EscapeDataString(Sha256);
            using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(3));
            progress?.Report(("正在连接角色包下载源", null));
            await AlifeUtility.DownloadFileAsync(url, zip, (received, total) => {
                if (total > Size || received > Size) throw new InvalidDataException("下载内容超过目录标注的大小。");
                progress?.Report(($"正在下载角色包 · {received / 1048576d:F1} / {Size / 1048576d:F1} MiB · {received * 100 / Size}%",
                    (float)received / Size));
            }, cancellationToken: timeout.Token).ConfigureAwait(false);
            progress?.Report(("正在校验角色包", null));
            Extract(zip, staging, progress);
            Directory.Move(Path.Combine(staging, Name), destination);
        }
        finally { Directory.Delete(staging, true); }
    }

    internal void Extract(string zip, string staging, IProgress<(string Step, float? Fraction)>? progress = null)
    {
        using FileStream input = File.OpenRead(zip);
        if (input.Length != Size || string.Equals(Convert.ToHexString(SHA256.HashData(input)), Sha256, StringComparison.OrdinalIgnoreCase) == false)
            throw new InvalidDataException("角色包与目录校验值不符，请刷新列表后重试。");
        progress?.Report(("正在解压角色包", null));
        input.Position = 0;
        using ZipArchive archive = new(input, ZipArchiveMode.Read);
        if (archive.Entries.Count > VideoDeskPetPack.MaxClips + 3)
            throw new InvalidDataException("角色包文件过多。");
        string directory = Directory.CreateDirectory(Path.Combine(staging, Name)).FullName;
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        long remaining = VideoDeskPetPack.MaxPackBytes;
        int videos = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string file = entry.FullName;
            if (VideoDeskPetPack.IsPathPart(file) == false || names.Add(file) == false ||
                (file is not ("manifest.json" or "使用说明.md") && Path.GetExtension(file).ToLowerInvariant() is not (".webm" or ".png")))
                throw new InvalidDataException("角色包包含重复或不支持的文件：" + file);
            if (entry.Length > remaining || (file.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) && ++videos > VideoDeskPetPack.MaxClips))
                throw new InvalidDataException("角色包超出大小或视频数量限制。");
            remaining -= entry.Length;
            entry.ExtractToFile(Path.Combine(directory, file));
        }
        VideoDeskPetPack.Load(staging, Name);
    }

    const string DirectoryUrl = "https://raw.githubusercontent.com/BDFFZI/Alife.OfficialPluginStorage/refs/heads/main/Alife.Function.DeskPet.Video/Packs/";
}
