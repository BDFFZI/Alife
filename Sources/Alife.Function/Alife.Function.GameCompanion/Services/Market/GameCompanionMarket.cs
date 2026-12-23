using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Alife.Function.GameCompanion;

public sealed class GameCompanionMarket
{
    public const string DirectoryUrl = "https://github.com/BDFFZI/Alife.OfficialPluginStorage/tree/main/Alife.Function.GameCompanion/Games";

    public static bool NeedsRefresh => File.GetLastWriteTime(CacheFile).Date != DateTime.Today;

    internal sealed record Listing(string Sha)
    {
        public string? Author { get; set; }
        public string? Description { get; set; }
    }

    internal static Dictionary<string, Listing> GetListings()
    {
        lock (CatalogLock)
            return new(OnlineGames, StringComparer.OrdinalIgnoreCase);
    }

    public static Task RefreshAsync()
    {
        lock (CatalogLock)
        {
            if (RefreshTask == null || RefreshTask.IsCompleted)
                RefreshTask = RefreshCoreAsync();
            return RefreshTask;
        }
    }

    public GameCompanionMarket(GameCompanionStore store)
    {
        this.store = store;
        installedVersions = ReadCache<string>(installStateFile);
    }

    public bool HasUpdate(string gameName, string version)
    {
        lock (syncRoot)
            return installedVersions.TryGetValue(gameName, out string? installed) && installed != version;
    }

    public async Task<GameConfig> InstallAsync(string gameName, bool update)
    {
        string sha;
        lock (CatalogLock)
            sha = OnlineGames[gameName].Sha;

        // 按目录中的文件 SHA 取对应内容，避免刷新后同名文件已被替换。
        string blob = await AlifeUtility.FetchStringAsync($"{RepositoryUrl}/git/blobs/{sha}", TimeSpan.FromSeconds(15));
        string json = Encoding.UTF8.GetString(Convert.FromBase64String(JObject.Parse(blob)["content"]!.ToString()));
        GameConfig? game = JsonConvert.DeserializeObject<GameConfig>(json.TrimStart('\uFEFF'));
        if (game == null || game.Collectors.Count == 0)
            throw new JsonException("在线配置缺少有效的采样项。");
        game.GameName = gameName;

        lock (syncRoot)
        {
            if ((store.GetGame(gameName) != null) != update || update && HasUpdate(gameName, sha) == false)
                throw new InvalidOperationException("本地配置已变动，请刷新后重试。");
            store.SaveGame(game);
            installedVersions[gameName] = sha;
            SaveInstalledVersions();
        }
        return game;
    }

    public void RemoveMissingVersions(HashSet<string> savedNames)
    {
        lock (syncRoot)
        {
            string[] removed = installedVersions.Keys.Where(name => savedNames.Contains(name) == false).ToArray();
            if (removed.Length == 0)
                return;
            foreach (string name in removed)
                installedVersions.Remove(name);
            SaveInstalledVersions();
        }
    }

    const string RepositoryUrl = "https://api.github.com/repos/BDFFZI/Alife.OfficialPluginStorage";
    static readonly object CatalogLock = new();
    static readonly string CacheFile = Path.Combine(AlifePath.RuntimeFolderPath, "GameCompanionMarket", "games.json");
    static Dictionary<string, Listing> OnlineGames = ReadCache<Listing>(CacheFile);
    static Task? RefreshTask;
    readonly object syncRoot = new();
    readonly string installStateFile = Path.Combine(AlifePath.StorageFolderPath, "GameCompanionMarket", "installed.json");
    readonly GameCompanionStore store;
    readonly Dictionary<string, string> installedVersions;

    static async Task RefreshCoreAsync()
    {
        try
        {
            Dictionary<string, Listing> fetched = await FetchListingsAsync();
            lock (CatalogLock)
                OnlineGames = fetched;
        }
        finally
        {
            // 缓存的修改日期记录当天已尝试刷新。失败时保留旧列表，避免反复请求。
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
                File.WriteAllText(CacheFile, JsonConvert.SerializeObject(OnlineGames));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AlifeLog.LogWarning($"保存在线陪玩列表失败：{CacheFile}\n{ex}");
            }
        }
    }

    static async Task<Dictionary<string, Listing>> FetchListingsAsync()
    {
        string json = await AlifeUtility.FetchStringAsync(
            $"{RepositoryUrl}/contents/Alife.Function.GameCompanion/Games?ref=main", TimeSpan.FromSeconds(15));
        Dictionary<string, Listing> fetched = new(StringComparer.OrdinalIgnoreCase);
        List<(string FileName, Listing Game)> changed = [];
        foreach (JToken file in JArray.Parse(json))
        {
            string fileName = file["name"]!.ToString();
            if (file["type"]!.ToString() != "file" || fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == false)
                continue;

            string name = Path.GetFileNameWithoutExtension(fileName);
            string sha = file["sha"]!.ToString();
            if (OnlineGames.TryGetValue(name, out Listing? game) == false || game.Sha != sha || game.Author == null)
            {
                game = new(sha);
                changed.Add((fileName, game));
            }
            if (name.Length == 0 || name != name.Trim() || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                fetched.TryAdd(name, game) == false)
                throw new JsonException($"在线配置文件名无效或重复：{fileName}");
        }

        if (changed.Count > 0)
        {
            using HttpClient client = new();
            await Parallel.ForEachAsync(changed, new ParallelOptions { MaxDegreeOfParallelism = 4 },
                (item, _) => ReadDetailsAsync(client, item.FileName, item.Game));
        }
        return fetched;
    }

    static async ValueTask ReadDetailsAsync(HttpClient client, string fileName, Listing game)
    {
        // 编辑器把作者和简介写在采样项之前，读到这两个字段即可关闭流。
        string url = $"https://raw.githubusercontent.com/BDFFZI/Alife.OfficialPluginStorage/main/Alife.Function.GameCompanion/Games/{Uri.EscapeDataString(fileName)}?v={game.Sha}";
        try
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
            await using Stream stream = await client.GetStreamAsync(AlifeMirror.TransformUrl(url), timeout.Token);
            using StreamReader text = new(stream);
            using JsonTextReader reader = new(text);
            string? author = null, description = null;
            while ((author == null || description == null) && await reader.ReadAsync(timeout.Token))
            {
                if (reader.Depth != 1 || reader.TokenType != JsonToken.PropertyName)
                    continue;
                if (reader.Value is nameof(GameConfig.Author))
                    author = await reader.ReadAsStringAsync(timeout.Token);
                else if (reader.Value is nameof(GameConfig.Description))
                    description = await reader.ReadAsStringAsync(timeout.Token);
                else
                    await reader.SkipAsync(timeout.Token);
            }
            game.Author = author ?? "";
            game.Description = description ?? "";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or JsonException)
        {
            AlifeLog.LogWarning($"读取在线陪玩信息失败：{fileName}\n{ex}");
        }
    }

    static Dictionary<string, TValue> ReadCache<TValue>(string path)
    {
        if (File.Exists(path) == false)
            return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            Dictionary<string, TValue>? parsed =
                JsonConvert.DeserializeObject<Dictionary<string, TValue>>(File.ReadAllText(path));
            return new(parsed ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AlifeLog.LogWarning($"读取陪玩缓存失败：{path}\n{ex}");
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    void SaveInstalledVersions()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(installStateFile)!);
        File.WriteAllText(installStateFile, JsonConvert.SerializeObject(installedVersions, Formatting.Indented));
    }
}
