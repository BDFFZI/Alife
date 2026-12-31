using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Alife.Framework;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Alife.Function.Assistant;

sealed class MemoryReview
{
    public const string Marker = "【修改建议】";
    public record Revision(int Number, string Body);
    public record Change(int Number, string Title, string Before, string After);
    public record Group(string Title, string Body, int[] Sources);
    public List<Change> Changes { get; } = [];
    public string CharacterName => character.Name;
    public bool IsOffline => target == null;
    public string? ArchiveDirectory { get; private init; }
    public Group[] Groups { get; private set; } = [];
    public string? BackupPath { get; private set; }
    public string? Error { get; private set; }

    public static async Task<MemoryReview> OpenAsync(Character character, ChatActivitySystem activities,
        StorageSystem storage, bool reorganize = false)
    {
        ChatActivity? target = activities.GetChatActivity(character);
        string path = storage.GetObjectAbsolutePath($"{character.StorageKey}/Memory/History");
        MemoryReview review = new(character, target) {
            ArchiveDirectory = reorganize ? Path.GetDirectoryName(path) : null
        };
        if (target != null)
        {
            foreach (ChatMessageContent item in target.ChatBot.ChatHistory)
                if (item.Role == AuthorRole.Assistant && item.Content is string text)
                    AddArchive(text, item, -1);
            return review;
        }

        if (File.Exists(path) == false)
        {
            if (reorganize) return review;
            throw new InvalidOperationException("这个角色还没有保存的对话。启用「持久记忆」并聊一段时间，生成记忆摘要后再来整理。");
        }
        try
        {
            string snapshot = await File.ReadAllTextAsync(path);
            using JsonDocument history = JsonDocument.Parse(snapshot);
            JsonElement records = history.RootElement;
            if (records.ValueKind != JsonValueKind.Array) throw new JsonException();
            int index = 0;
            foreach (JsonElement record in records.EnumerateArray())
            {
                if (record.GetProperty("Role").GetProperty("Label").GetString() == AuthorRole.Assistant.Label &&
                    record.GetProperty("Content").GetString() is string text)
                    AddArchive(text, null, index);
                index++;
            }
            review.savedHistory = snapshot;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException("无法识别这个角色的历史记录，文件未改动。", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("读不到这个角色的历史记录，请检查文件是否可访问。", exception);
        }
        if (reorganize == false && review.archives.Count == 0)
            throw new InvalidOperationException("这个角色已有对话，但还没有可整理的记忆摘要。普通聊天记录不会发给小助手。");
        return review;

        void AddArchive(string text, ChatMessageContent? item, int position)
        {
            Match match = ArchiveTitle.Match(text);
            if (match.Success)
                review.archives.Add(new Archive(item, position, match.Value, text[match.Length..]));
        }
    }

    public string DescribeArchives()
    {
        string location = ArchiveDirectory == null ? "" : $"「{CharacterName}」的记忆目录：{ArchiveDirectory}\n";
        return location + "当前记忆摘要（仅作资料）：\n" + JsonSerializer.Serialize(archives.Select((archive, index) => new {
            Number = index + 1, Title = archive.Title.TrimEnd(), archive.Body
        }), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public string Source(int number) => archives[number - 1].Title.TrimEnd()["[记忆存档(".Length..^2];

    public void Preview(string json)
    {
        Changes.Clear();
        Error = null;
        try
        {
            Revision[]? revisions = ArchiveDirectory == null ? JsonSerializer.Deserialize<Revision[]>(json) : Compose(json);
            HashSet<int> seen = [];
            if (revisions == null || revisions.Length == 0)
                throw new JsonException("缺少修改内容。");
            foreach (Revision revision in revisions)
            {
                if (revision == null || revision.Number < 1 || revision.Number > archives.Count ||
                    seen.Add(revision.Number) == false || string.IsNullOrWhiteSpace(revision.Body) ||
                    revision.Body.Contains("[记忆存档", StringComparison.Ordinal))
                    throw new JsonException("存档编号或正文不正确。");

                Archive archive = archives[revision.Number - 1];
                if (archive.Body != revision.Body)
                    Changes.Add(new Change(revision.Number, archive.Title, archive.Body, revision.Body));
            }
        }
        catch (JsonException exception)
        {
            Changes.Clear();
            Error = "这份建议不完整，记忆没有改动。请让小助手重新整理。";
            Alife.Foundation.AlifeLog.LogWarning(exception);
        }
    }

    public async Task ApplyAsync(CharacterSystem characters, ChatActivitySystem activities, StorageSystem storage)
    {
        if (Changes.Count == 0 || BackupPath != null)
            throw new InvalidOperationException("没有待确认的修改。");
        CheckTarget();
        string key = $"Assistant/Backups/{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        string backup = storage.GetObjectAbsolutePath(key);
        if (target == null)
        {
            string path = storage.GetObjectAbsolutePath($"{character.StorageKey}/Memory/History");
            JsonArray records = JsonNode.Parse(savedHistory!)!.AsArray();
            foreach (Change change in Changes)
            {
                Archive source = archives[change.Number - 1];
                records[source.Position]!["Content"] = change.Title + change.After;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            string temporary = backup + ".tmp";
            try
            {
                await using (FileStream output = File.Create(temporary))
                    await JsonSerializer.SerializeAsync(output, records, HistoryOptions);
                if (await File.ReadAllTextAsync(path) != savedHistory)
                    throw new InvalidOperationException("历史记录已变化。请新建对话，重新整理后再确认。");
                CheckTarget();
                File.Replace(temporary, path, backup);
                BackupPath = backup;
            }
            finally
            {
                File.Delete(temporary);
            }
            return;
        }

        await target.ChatBot.EditChatHistoryAsync(thread => {
            List<(ChatMessageContent Item, string Updated)> updates = [];
            foreach (Change change in Changes)
            {
                Archive source = archives[change.Number - 1];
                ChatMessageContent original = source.Item!;
                if (thread.ChatHistory.Any(item => ReferenceEquals(item, original)) == false ||
                    original.Content != change.Title + change.Before)
                    throw new InvalidOperationException("这条记忆已经变化。请新建对话，重新整理后再确认。");
                updates.Add((original, change.Title + change.After));
            }

            storage.SetObject(key, new { CharacterName, Changes });
            BackupPath = backup;
            foreach ((ChatMessageContent item, string updated) in updates)
                item.Content = updated;
            return Task.CompletedTask;
        }, "应用已确认的记忆修改");

        void CheckTarget()
        {
            if (characters.GetAllCharacters().Contains(character) == false ||
                activities.GetChatActivity(character) != target || target?.ChatBot.IsChatOccupied == true)
                throw new InvalidOperationException("角色状态变了或正在说话，请等角色空闲后新建对话，重新整理。");
        }
    }

    sealed record Archive(ChatMessageContent? Item, int Position, string Title, string Body);
    static readonly Regex ArchiveTitle = new(@"^\[记忆存档\(\d+-.+\)\]\r?\n");
    static readonly JsonSerializerOptions HistoryOptions = new() {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    readonly Character character;
    readonly ChatActivity? target;
    readonly List<Archive> archives = [];
    string? savedHistory;

    MemoryReview(Character character, ChatActivity? target)
    {
        this.character = character;
        this.target = target;
    }

    Revision[] Compose(string json)
    {
        Group[] groups = JsonSerializer.Deserialize<Group[]>(json) ?? throw new JsonException();
        Dictionary<int, StringBuilder> bodies = [];
        foreach (Group group in groups)
        {
            if (group == null || string.IsNullOrWhiteSpace(group.Title) || string.IsNullOrWhiteSpace(group.Body) ||
                group.Sources is not { Length: > 0 } || group.Sources.Distinct().Count() != group.Sources.Length ||
                group.Sources.Any(number => number < 1 || number > archives.Count))
                throw new JsonException("分组或来源编号不正确。");

            int main = group.Sources[0];
            foreach (int number in group.Sources)
                bodies.TryAdd(number, new StringBuilder());
            bodies[main].AppendLine($"【{group.Title}】{group.Body}");
            if (group.Sources.Length == 1) continue;
            bodies[main].AppendLine("相关存档：" + string.Join("、", group.Sources.Skip(1).Select(Source)));
            foreach (int number in group.Sources.Skip(1))
                bodies[number].AppendLine($"【{group.Title}】详见存档 {Source(main)} 的摘要。");
        }
        Groups = groups;
        return bodies.OrderBy(item => item.Key).Select(item => new Revision(item.Key, item.Value.ToString().TrimEnd())).ToArray();
    }
}
