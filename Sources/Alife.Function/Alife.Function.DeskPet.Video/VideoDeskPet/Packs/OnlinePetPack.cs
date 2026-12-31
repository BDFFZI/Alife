using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.DeskPet;

internal sealed record OnlinePetPack(string Name, long Size, string Sha256)
{
    // 每次加载插件只查一次目录，共用角色包的窗口等待同一次更新再打开视频。
    static readonly Dictionary<string, Task> Updates = new();
    static Task<OnlinePetPack[]>? updateCatalog;

    internal static async Task<OnlinePetPack[]> ListAsync(bool automatic = false)
    {
        try
        {
            string document = await AlifeUtility.FetchStringAsync(DirectoryUrl + "README.md", TimeSpan.FromSeconds(automatic ? 3 : 15));
            return ReadCatalog(document);
        }
        catch (Exception error) when (automatic)
        {
            AlifeLog.LogInformation($"无法检查视频桌宠更新，继续使用本地角色包。{error}");
            return [];
        }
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

    internal static Task UpdateAsync(string folder, IProgress<(string Step, float? Fraction)>? progress)
    {
        lock (Updates)
        {
            if (Updates.TryGetValue(folder, out Task? update)) return update;
            Task<OnlinePetPack[]> catalog = updateCatalog ??= ListAsync(automatic: true);
            return Updates[folder] = Task.Run(async () => {
                try
                {
                    OnlinePetPack? pack = (await catalog).FirstOrDefault(item => item.Name == folder);
                    if (pack is null) return;
                    string root = VideoDeskPet.PackRoot;
                    VideoDeskPetPack.CheckRealPath(root);
                    if (pack.NeedsUpdate(root))
                        await pack.InstallAsync(root, progress, update: true);
                }
                catch (Exception error)
                {
                    AlifeLog.LogWarning($"视频桌宠「{folder}」更新失败，继续使用本地角色包。{error}");
                }
            });
        }
    }

    internal bool NeedsUpdate(string root)
    {
        VideoDeskPetPack.CheckRealPath(Path.Combine(root, Name));
        lock (Updates)
            return string.Equals(ReadVersions(root).GetValueOrDefault(Name), Sha256, StringComparison.OrdinalIgnoreCase) == false;
    }

    static string VersionsPath(string root) => Path.Combine(Directory.GetParent(root)!.FullName, "versions.json");

    static Dictionary<string, string> ReadVersions(string root)
    {
        string path = VersionsPath(root);
        if (File.Exists(path) == false) return [];
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
            ?? throw new InvalidDataException("角色包版本记录无效。");
    }

    internal async Task InstallAsync(string root, IProgress<(string Step, float? Fraction)>? progress = null, bool update = false)
    {
        Directory.CreateDirectory(root);
        VideoDeskPetPack.CheckRealPath(root);
        string destination = Path.Combine(root, Name);
        if (update == false && Path.Exists(destination))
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
            Commit(root, staging, update);
        }
        finally { Directory.Delete(staging, true); }
    }

    internal void Commit(string root, string staging, bool update)
    {
        string destination = Path.Combine(root, Name);
        string incoming = Path.Combine(staging, Name);
        string previous = staging + ".old";
        string pending = Path.Combine(staging, ".versions");
        // 不同角色可同时下载，仅在换包和合并版本记录时互斥。
        lock (Updates)
        {
            Dictionary<string, string> versions = ReadVersions(root);
            versions[Name] = Sha256;
            File.WriteAllText(pending, JsonSerializer.Serialize(versions));
            if (update)
            {
                VideoDeskPetPack.CheckRealPath(destination);
                Directory.Move(destination, previous);
            }
            bool installed = false;
            try
            {
                Directory.Move(incoming, destination);
                installed = true;
                File.Move(pending, VersionsPath(root), overwrite: true);
            }
            catch
            {
                if (installed) Directory.Move(destination, incoming);
                if (update) Directory.Move(previous, destination);
                throw;
            }
            if (update == false) Updates[Name] = Task.CompletedTask;
        }
        if (update) Directory.Delete(previous, true);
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
