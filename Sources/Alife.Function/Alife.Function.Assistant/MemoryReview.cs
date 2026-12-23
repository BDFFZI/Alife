using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
    public List<Change> Changes { get; } = [];
    public string CharacterName => target.Character.Name;
    public string? BackupPath { get; private set; }
    public string? Error { get; private set; }

    public MemoryReview(ChatActivity target)
    {
        this.target = target;
        foreach (ChatMessageContent item in target.ChatBot.ChatHistory)
        {
            if (item.Role != AuthorRole.Assistant || item.Content is not string text)
                continue;
            Match match = Regex.Match(text, @"^\[记忆存档\(\d+-.+\)\]\r?\n");
            if (match.Success)
                archives.Add(new Archive(item, match.Value, text[match.Length..]));
        }
    }

    public string DescribeArchives() => JsonSerializer.Serialize(archives.Select((archive, index) => new {
        Number = index + 1, Title = archive.Title.TrimEnd(), archive.Body
    }), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public void Preview(string json)
    {
        Changes.Clear();
        Error = null;
        try
        {
            Revision[]? revisions = JsonSerializer.Deserialize<Revision[]>(json);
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

    public async Task ApplyAsync(ChatActivitySystem activities, StorageSystem storage)
    {
        if (Changes.Count == 0 || BackupPath != null)
            throw new InvalidOperationException("没有待确认的修改。");
        if (activities.GetChatActivity(target.Character) != target || target.ChatBot.IsChatOccupied)
            throw new InvalidOperationException("角色状态变了或正在说话，请等角色空闲后重新整理。");

        await target.ChatBot.EditChatHistoryAsync(thread => {
            List<(ChatMessageContent Item, string Updated)> updates = [];
            foreach (Change change in Changes)
            {
                Archive source = archives[change.Number - 1];
                if (thread.ChatHistory.Any(item => ReferenceEquals(item, source.Item)) == false ||
                    source.Item.Content != change.Title + change.Before)
                    throw new InvalidOperationException("这条记忆已经变化。请新建对话，重新整理后再确认。");
                updates.Add((source.Item, change.Title + change.After));
            }

            string key = $"Assistant/Backups/{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
            storage.SetObject(key, new { CharacterName, Changes });
            BackupPath = storage.GetObjectAbsolutePath(key);
            foreach ((ChatMessageContent item, string updated) in updates)
                item.Content = updated;
            return Task.CompletedTask;
        }, "应用已确认的记忆修改");
    }

    sealed record Archive(ChatMessageContent Item, string Title, string Body);
    readonly ChatActivity target;
    readonly List<Archive> archives = [];
}
