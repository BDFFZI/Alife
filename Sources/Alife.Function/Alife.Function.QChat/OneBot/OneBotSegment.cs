using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Alife.Function.QChat;

/// <summary>
/// OneBot CQ 码与富文本处理工具
/// </summary>
public static class OneBotSegment
{
    public static string GetSpeakerTag(this OneBotBasicMessageEvent basicMessage)
    {
        string sayerLabel = basicMessage is OneBotMessageEvent messageEvent
            ? $"{basicMessage.UserId}({messageEvent.Sender?.Nickname})"
            : $"{basicMessage.UserId}";
        return $"[{sayerLabel}]";
    }

    public static async Task<string> GetReadableMessage(this OneBotMessageEvent message, IOneBotClient client) =>
        (await message.ReadAsync(client)).Content;

    internal static async Task<(string Content, bool Mentioned)> ReadAsync(this OneBotMessageEvent message, IOneBotClient client)
    {
        StringBuilder text = new();
        bool mentioned = false;
        foreach (Segment segment in Segments(message))
        {
            if (segment.Type == "at" && segment["qq"] == client.BotId.ToString())
                mentioned = true;

            if (client is IOneBotApi quotes && segment.Type == "reply" && long.TryParse(segment["id"], out long id) && id != 0)
            {
                try
                {
                    OneBotMessageEvent? quoted = await quotes.GetMessage(id);
                    if (quoted != null)
                    {
                        text.Append($"[对“{quoted.UserId}：{Preview(Segments(quoted))}”的回复]");
                        continue;
                    }
                }
                catch (OneBotActionException error)
                {
                    // SnowLuma 可能已经清理了本地引用记录，仍需保留这条消息的正文。
                    text.Append($"[引用消息 {id} 不可用：{error.Message}]");
                    continue;
                }
            }

            if (client is IOneBotApi files && segment.Type == "file" && segment["url"] == null && segment.FileId is { } fileId)
            {
                try
                {
                    OneBotFile? file = message.GroupId != 0
                        ? await files.GetGroupFileUrl(message.GroupId, fileId)
                        : await files.GetPrivateFileUrl(message.UserId, fileId, segment["file_hash"] ?? "");
                    text.Append(segment.FileDescription(file?.Url));
                }
                catch (OneBotActionException error)
                {
                    text.Append(segment.FileDescription(null)).Append($"[下载地址不可用：{error.Message}]");
                }
                continue;
            }

            text.Append(segment.Describe(false));
        }
        return (text.ToString(), mentioned);
    }

    public static string FormatForwardList(string forwardId, List<OneBotForwardMessage> messages)
    {
        StringBuilder text = new();
        text.AppendLine($"# 转发消息内容 (ID: {forwardId})");
        foreach (OneBotForwardMessage node in messages)
        {
            text.AppendLine($"## {node.Sender?.UserId ?? node.UserId}({node.Sender?.Nickname})：");
            text.AppendLine(Preview(Segments(node)));
        }
        return text.ToString();
    }

    public static long? GetAtID(this OneBotMessageEvent message) => FirstId(Segments(message), "at", "qq");
    public static long? GetAtID(string rawMessage) => FirstId(ParseCq(rawMessage), "at", "qq");
    public static long? GetReplyId(this OneBotMessageEvent message) => FirstId(Segments(message), "reply", "id");
    public static long? GetReplyId(string rawMessage) => FirstId(ParseCq(rawMessage), "reply", "id");
    public static bool HasFile(this OneBotMessageEvent message) => Segments(message).Any(part => part.Type == "file");
    public static string? GetFileId(this OneBotMessageEvent message) => FirstFile(message).FileId;
    public static string? GetFileName(this OneBotMessageEvent message) => FirstFile(message).FileName;
    public static long? GetFileSize(this OneBotMessageEvent message) =>
        long.TryParse(FirstFile(message).FileSize, out long size) ? size : null;
    public static string? GetForwardId(this OneBotMessageEvent message) =>
        Segments(message).FirstOrDefault(part => part.Type == "forward").ForwardId;

    public static string GetPlainText(string text) => Decode(CqPattern.Replace(text, "")).Trim();

    internal static string Escape(string text) =>
        text.Replace("&", "&amp;").Replace("[", "&#91;").Replace("]", "&#93;").Replace(",", "&#44;");

    static readonly Regex CqPattern = new(@"\[CQ:(\w+)(,[^\]]*)?\]");

    // 数组直接读取原值。只有字符串协议需要在分段后还原 CQ 转义。
    internal readonly record struct Segment(string Type, JsonElement Data, string? Raw = null)
    {
        public string? FileId => this["file_id"] ?? this["id"];
        public string? FileName => this["file"] ?? this["name"];
        public string? FileSize => this["file_size"] ?? this["size"];
        public string? ForwardId => this["id"] ?? this["res_id"] ?? this["forward_id"];

        public string? this[string key]
        {
            get
            {
                if (Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(key, out JsonElement value))
                    return value.ToString() is { Length: > 0 } field ? field : null;
                if (Raw == null)
                    return null;
                if (Type == "text")
                    return Decode(Raw);

                string prefix = $",{key}=";
                int start = Raw.IndexOf(prefix, StringComparison.Ordinal);
                if (start < 0)
                    return null;
                start += prefix.Length;
                int end = Raw.IndexOf(',', start);
                string encoded = end < 0 ? Raw[start..] : Raw[start..end];
                return encoded.Length == 0 ? null : Decode(encoded);
            }
        }

        public string FileDescription(string? url)
        {
            string size = FileSize is { } bytes ? $", 大小: {bytes} B" : "";
            string link = string.IsNullOrEmpty(url) ? "" : $", 下载地址: {url}";
            return $"[文件: {FileName ?? FileId}{size}{link}]";
        }

        public string Describe(bool nested) => Type switch
        {
            "text" => this["text"] ?? "",
            "face" => $"[表情: {this["id"]}]",
            "at" => this["qq"] == "all" ? "@全体成员" : $"@{this["qq"]}",
            "forward" => $"[{(nested ? "嵌套转发消息" : "转发消息")}: {ForwardId}]",
            "reply" => Quote(),
            "file" => FileDescription(this["url"]),
            "image" => Media("图片"),
            "record" => Media("音频"),
            "video" => Media("视频"),
            "json" or "xml" => $"[{Type}: {this["data"]}]",
            _ => $"[{Type}]"
        };

        string Media(string label) => (this["url"] ?? this["path"] ?? this["file"]) is { } source
            ? $"[{label}: {source}]" : $"[{label}]";

        string Quote()
        {
            if (Data.ValueKind != JsonValueKind.Object || Data.TryGetProperty("message", out JsonElement quoted) == false)
                return $"[引用消息: {this["id"]}]";

            string author = this["qq"] is { } user ? $"{user}：" : "";
            return $"[对“{author}{Preview(Parse(quoted))}”的回复]";
        }
    }

    static Segment FirstFile(OneBotMessageEvent message) => Segments(message).FirstOrDefault(part => part.Type == "file");

    static long? FirstId(IEnumerable<Segment> segments, string type, string key)
    {
        foreach (Segment segment in segments)
            if (segment.Type == type && long.TryParse(segment[key], out long id))
                return id;
        return null;
    }

    // 转发节点里的引用属于转发包，不能把节点 ID 当成当前账号的 get_msg 参数。
    static string Preview(IEnumerable<Segment> segments)
    {
        StringBuilder text = new();
        foreach (Segment segment in segments)
            text.Append(segment.Describe(true));
        return text.ToString();
    }

    static IEnumerable<Segment> Segments(OneBotMessageEvent message)
    {
        if (message.Message is JsonElement { ValueKind: JsonValueKind.Array or JsonValueKind.String } body)
            return Parse(body);
        if (message is OneBotForwardMessage { Content.ValueKind: JsonValueKind.Array or JsonValueKind.String } node)
            return Parse(node.Content);
        return ParseCq(message.RawMessage);
    }

    static IEnumerable<Segment> Parse(JsonElement body)
    {
        if (body.ValueKind == JsonValueKind.String)
        {
            foreach (Segment segment in ParseCq(body.GetString()!))
                yield return segment;
            yield break;
        }

        foreach (JsonElement item in body.EnumerateArray())
            yield return new Segment(item.GetProperty("type").GetString()!, item.GetProperty("data"));
    }

    internal static IEnumerable<Segment> ParseCq(string text)
    {
        int position = 0;
        foreach (Match match in CqPattern.Matches(text))
        {
            if (match.Index > position)
                yield return new Segment("text", default, text[position..match.Index]);
            yield return new Segment(match.Groups[1].Value, default, match.Groups[2].Value);
            position = match.Index + match.Length;
        }
        if (position < text.Length)
            yield return new Segment("text", default, text[position..]);
    }

    static string Decode(string text) =>
        text.Replace("&#91;", "[").Replace("&#93;", "]").Replace("&#44;", ",").Replace("&amp;", "&");
}
