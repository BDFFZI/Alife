using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Alife.Framework;
using Microsoft.AspNetCore.Components;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using ChatMessageContent = Microsoft.SemanticKernel.ChatMessageContent;

#pragma warning disable SKEXP0001

namespace Alife.Function.MessageRendering;

public static class MessageContentRendering
{
    public static string Render(ChatMessageContent content, ChatActivity? activity, bool formatText = true)
    {
        StringBuilder body = new();
        if (content.Items.Count == 0)
        {
            if (string.IsNullOrEmpty(content.Content) == false)
                body.Append(RenderText(content.Content, content.Role, activity, formatText));
        }
        else
        {
            foreach (KernelContent item in content.Items)
                body.Append(RenderItem(item, content.Role, activity, formatText));
        }

        if (body.Length == 0)
            return "";
        return "<div class=\"message-content\" data-role=\"" + Attr(ReadRoleLabel(content)) +
               "\" data-author-role=\"" + Attr(content.Role.ToString()) + "\" style=\"" +
               ContentStyle + "\">" + body + "</div>";
    }

    public static string? RenderForMessage(ChatMessage message, IReadOnlyList<ChatMessageContent>? contents, ChatActivity? activity)
    {
        if (contents == null || contents.Count == 0)
            return null;
        if (message.IsUser && contents.Count != 1)
            return null;

        StringBuilder builder = new();
        if (contents.Count > 1)
            builder.Append("<div class=\"message-content-group\" style=\"").Append(GroupStyle).Append("\">");
        for (int index = 0; index < contents.Count; index++)
        {
            ChatMessageContent content = contents[index];
            bool expectedRole = message.IsUser ? content.Role == AuthorRole.User : content.Role == AuthorRole.Assistant;
            string html = Render(content, activity);
            if (expectedRole)
            {
                builder.Append(html);
                continue;
            }

            builder.Append("<div class=\"message-content-source\" data-role=\"").Append(Attr(ReadRoleLabel(content)))
                .Append("\" data-author-role=\"").Append(Attr(content.Role.ToString()))
                .Append("\" style=\"").Append(SourceStyle).Append("\"><div class=\"message-content-role\" data-role=\"")
                .Append(Attr(ReadRoleLabel(content))).Append("\" style=\"").Append(RoleStyle).Append("\">角色：")
                .Append(Attr(ReadRoleLabel(content))).Append("</div>").Append(html).Append("</div>");
        }
        if (contents.Count > 1)
            builder.Append("</div>");
        return builder.Length == 0 ? null : builder.ToString();
    }

    public static string FileKind(string mime)
    {
        if (mime.ToLowerInvariant() is "image/png" or "image/jpeg" or "image/jpg" or "image/gif" or
            "image/webp" or "image/bmp" or "image/avif" or "image/x-icon" or "image/vnd.microsoft.icon")
            return "image";
        if (mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
            return "audio";
        return mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? "video" : "file";
    }

    public static string ReadPlainText(ChatMessageContent content)
    {
        if (content.Items.Count == 0)
            return content.Content ?? "";
        StringBuilder text = new();
        foreach (KernelContent item in content.Items)
        {
            if (item is TextContent { Text: { Length: > 0 } value })
                text.Append(value).Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    public static string ReadSearchText(ChatMessageContent content)
    {
        if (content.Items.Count == 0)
            return content.Content ?? "";
        StringBuilder text = new();
        foreach (KernelContent item in content.Items)
        {
            if (item is TextContent { Text: { Length: > 0 } value })
            {
                text.AppendLine(value);
                continue;
            }
            if (item is FunctionCallContent call)
            {
                AppendFunctionCall(text, call);
                continue;
            }
            if (item is FunctionResultContent result)
            {
                AppendFunctionResult(text, result);
                continue;
            }
            if (TryReadMedia(item, out MediaInfo media))
            {
                text.Append(KindLabel(media.Kind)).Append(' ').AppendLine(DescribeMedia(media));
                continue;
            }
            text.Append(item.GetType().Name).Append(' ').AppendLine(BuildUnknownDescription(item));
        }
        return text.ToString();
    }

    public static string ReadRoleLabel(ChatMessageContent content)
    {
        if (content.Role == AuthorRole.User)
            return "用户";
        if (content.Role == AuthorRole.Assistant)
            return "助手";
        if (content.Role == AuthorRole.System)
            return "系统";
        string label = content.Role.Label;
        return string.IsNullOrWhiteSpace(label) ? content.Role.ToString() : label;
    }

    static string RenderItem(KernelContent item, AuthorRole role, ChatActivity? activity, bool formatText)
    {
        if (item is TextContent text)
            return RenderText(text.Text, role, activity, formatText);
        if (item is FunctionCallContent call)
            return RenderFunctionCall(call);
        if (item is FunctionResultContent result)
            return RenderFunctionResult(result);
        if (TryReadMedia(item, out MediaInfo media))
            return RenderMedia(media, item);
        return RenderUnknown(item);
    }

    static string RenderText(string? text, AuthorRole role, ChatActivity? activity, bool formatText)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        MarkupString? formatted = null;
        if (formatText && (role == AuthorRole.User || role == AuthorRole.Assistant))
            formatted = MessageDisplay.Format(new ChatMessage { Content = text, IsUser = role == AuthorRole.User }, activity);
        string value = formatted is { } html ? html.Value : WebUtility.HtmlEncode(text);
        return "<div class=\"message-content-text\" data-content-type=\"TextContent\" style=\"" + TextStyle + "\">" +
               value + "</div>";
    }

    static string RenderMedia(MediaInfo media, KernelContent item)
    {
        string mime = ResolveMime(media) ?? "application/octet-stream";
        if (IsMimeToken(mime) == false)
            mime = "application/octet-stream";
        string? source = ResolveSource(media, mime, out int size);
        if (source == null)
            return RenderCard("message-content-unavailable", KindLabel(media.Kind), media.TypeName, DescribeMedia(media) + "\n无内嵌文件");

        string kind = FileKind(mime);
        string? name = item.Metadata?.GetValueOrDefault("FileName") as string;
        name = System.IO.Path.GetFileName(name?.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
            name = SafeFileName("alife-" + kind, mime);
        string attributes = "data-content-type=\"" + Attr(media.TypeName) + "\" data-name=\"" + Attr(name) +
                            "\" data-size=\"" + size + "\" data-kind=\"" + kind + "\"";
        if (kind == "image")
            return "<button type=\"button\" class=\"message-content-file\" " + attributes +
                   " onclick=\"alifePreviewFile(this.dataset,this.firstElementChild.src)\" style=\"padding:0;border:0;background:transparent;max-width:100%;align-self:flex-start;cursor:zoom-in\">" +
                   "<img class=\"message-content-image\" src=\"" + Attr(source) + "\" alt=\"" + Attr(name) +
                   "\" title=\"点击放大\" loading=\"lazy\" draggable=\"false\" style=\"" + MediaStyle + "\"></button>";
        return "<button type=\"button\" class=\"message-content-file\" " + attributes + " data-file=\"" + Attr(source) +
               "\" onclick=\"alifePreviewFile(this.dataset)\" style=\"" + CardStyle + "cursor:pointer;text-align:left;overflow-wrap:anywhere\">" +
               "<strong>" + Attr(name) + "</strong><br><small>" + KindLabel(kind) + " · " + Attr(mime) +
               " · " + size + " 字节　预览</small></button>";
    }

    static string RenderFunctionCall(FunctionCallContent call)
    {
        StringBuilder body = new();
        if (string.IsNullOrWhiteSpace(call.Id) == false)
            body.Append("<div class=\"message-content-detail\" style=\"").Append(DetailStyle).Append("\">调用 ID：")
                .Append(Attr(call.Id)).Append("</div>");
        if (call.Arguments is { Count: > 0 } arguments)
        {
            StringBuilder text = new();
            foreach ((string key, object? value) in arguments)
                text.Append(key).Append(": ").AppendLine(FormatValue(value));
            AppendPre(body, text.ToString().TrimEnd('\r', '\n'));
        }
        if (call.Exception != null)
            body.Append("<div class=\"message-content-detail\" style=\"").Append(DetailStyle).Append("\">异常：")
                .Append(Attr(call.Exception.GetType().Name + ": " + call.Exception.Message)).Append("</div>");
        return RenderDetailsCard("message-content-function", "函数调用",
            FormatFunctionName(call.PluginName, call.FunctionName),
            call.GetType().FullName ?? nameof(FunctionCallContent), body.ToString());
    }

    static string RenderFunctionResult(FunctionResultContent result)
    {
        StringBuilder body = new();
        if (string.IsNullOrWhiteSpace(result.CallId) == false)
            body.Append("<div class=\"message-content-detail\" style=\"").Append(DetailStyle).Append("\">调用 ID：")
                .Append(Attr(result.CallId)).Append("</div>");
        AppendPre(body, FormatValue(result.Result));
        return RenderDetailsCard("message-content-function", "函数结果",
            FormatFunctionName(result.PluginName, result.FunctionName),
            result.GetType().FullName ?? nameof(FunctionResultContent), body.ToString());
    }

    static string RenderUnknown(KernelContent item)
    {
        Type type = item.GetType();
        MediaInfo media = new("file", type.FullName ?? type.Name, item.MimeType, null,
            ReadBytes(item, "Data"), ReadString(item, "DataUri"), null, null);
        if (media.Data.IsEmpty == false || media.DataUri != null)
            return RenderMedia(media, item);
        return RenderCard("message-content-unknown", "未直接展示的内容", media.TypeName, BuildUnknownDescription(item));
    }

    static string RenderDetailsCard(string variant, string kind, string title, string fullType, string body) =>
        "<details class=\"message-content-card " + variant + "\" open data-content-type=\"" + Attr(fullType) +
        "\" style=\"" + CardStyle + "\"><summary style=\"" + SummaryStyle + "\"><span class=\"message-content-kind\" style=\"" +
        KindStyle + "\">" + Attr(kind) + "</span><strong>" + Attr(title) + "</strong></summary>" + body + "</details>";

    static string RenderCard(string variant, string kind, string fullType, string details)
    {
        string displayType = fullType;
        int dot = fullType.LastIndexOf('.');
        if (dot >= 0 && dot + 1 < fullType.Length)
            displayType = fullType[(dot + 1)..];
        string encodedType = Attr(fullType);
        return "<div class=\"message-content-card " + variant + "\" data-content-type=\"" + encodedType + "\" style=\"" +
               CardStyle + "\"><div style=\"" + CardHeaderStyle + "\"><span class=\"message-content-kind\" style=\"" +
               KindStyle + "\">" + Attr(kind) + "</span><code class=\"message-content-type\" title=\"" + encodedType +
               "\" style=\"" + TypeStyle + "\">" + Attr(displayType) + "</code></div>" +
               (string.IsNullOrEmpty(details)
                   ? ""
                   : "<div class=\"message-content-detail\" style=\"" + DetailStyle + "\">" + Attr(details) + "</div>") +
               "</div>";
    }

    static void AppendPre(StringBuilder body, string text) =>
        body.Append("<pre class=\"message-content-detail\" style=\"").Append(PreStyle).Append("\">")
            .Append(Attr(text)).Append("</pre>");

    static string BuildUnknownDescription(KernelContent item)
    {
        List<string> details = [];
        if (string.IsNullOrWhiteSpace(item.MimeType) == false)
            details.Add("MIME: " + item.MimeType);
        if (string.IsNullOrWhiteSpace(item.ModelId) == false)
            details.Add("ModelId: " + item.ModelId);
        foreach (PropertyInfo property in item.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.CanRead == false || property.GetIndexParameters().Length != 0)
                continue;
            if (property.Name is nameof(KernelContent.MimeType) or nameof(KernelContent.ModelId) or
                nameof(KernelContent.Metadata) or nameof(KernelContent.InnerContent))
                continue;
            if (IsScalar(property.PropertyType) == false)
                continue;
            string text;
            try
            {
                text = DescribeValue(property.GetValue(item));
            }
            catch (Exception exception)
            {
                text = "<读取失败 " + exception.GetType().Name + ">";
            }
            if (text.Length > 0)
                details.Add(property.Name + ": " + text);
        }
        if (item.Metadata is { Count: > 0 } metadata)
        {
            foreach ((string key, object? value) in metadata)
            {
                string text = DescribeValue(value);
                if (text.Length > 0)
                    details.Add(key + ": " + text);
            }
        }
        return string.Join("\n", details);
    }

    static bool TryReadMedia(KernelContent item, out MediaInfo media)
    {
        if (item is BinaryContent binary)
        {
            string? mime = binary.MimeType;
            if ((string.IsNullOrWhiteSpace(mime) || mime.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)) &&
                binary.DataUri != null && TryReadDataMime(binary.DataUri, out string dataMime))
                mime = dataMime;
            if ((string.IsNullOrWhiteSpace(mime) || mime.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)) &&
                binary.Data is { IsEmpty: false } data && IsWave(data.Span))
                mime = "audio/wav";
            string kind = item is ImageContent ? "image" : item is AudioContent ? "audio" : FileKind(mime ?? "");
            media = new MediaInfo(kind, binary.GetType().FullName!, mime, null,
                binary.Data ?? default, binary.DataUri, binary.Uri, null);
            return true;
        }

        string typeName = item.GetType().FullName ?? item.GetType().Name;
        switch (typeName)
        {
            case "Alife.Function.Language.OpenAI.AudioContent":
                media = new MediaInfo("audio", typeName, item.MimeType, ReadString(item, "Format"),
                    ReadBytes(item, "Data"), null, null, null);
                return true;
            case "Alife.Function.Language.OpenAI.VideoUrlContent":
                media = new MediaInfo("video", typeName, item.MimeType, null, default,
                    null, null, ReadString(item, "Url"));
                return true;
            default:
                media = default;
                return false;
        }
    }

    static bool IsWave(ReadOnlySpan<byte> data) =>
        data.Length >= 12 &&
        data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
        data[8] == 0x57 && data[9] == 0x41 && data[10] == 0x56 && data[11] == 0x45;

    static string DescribeMedia(MediaInfo media)
    {
        List<string> details = [];
        string? mime = ResolveMime(media);
        if (string.IsNullOrWhiteSpace(mime) == false)
            details.Add("MIME: " + mime);
        if (string.IsNullOrWhiteSpace(media.Format) == false)
            details.Add("格式: " + media.Format);
        if (media.Data.IsEmpty == false)
            details.Add("数据: " + media.Data.Length + " 字节");
        if (string.IsNullOrEmpty(media.DataUri) == false)
            details.Add(DescribeLocation("数据地址", media.DataUri));
        if (media.Uri != null)
            details.Add(DescribeLocation("地址", media.Uri.OriginalString));
        if (string.IsNullOrEmpty(media.Url) == false)
            details.Add(DescribeLocation("视频地址", media.Url));
        if (details.Count == 0)
            details.Add("无可用数据");
        return string.Join("\n", details);
    }

    static string DescribeLocation(string label, string value) =>
        IsDataUri(value) ? "内嵌数据: " + value.Length + " 字符" : label + ": " + DescribeText(value);

    static string? ResolveMime(MediaInfo media)
    {
        if (string.IsNullOrWhiteSpace(media.Mime) == false)
            return media.Mime;
        if (TryReadDataMime(media.DataUri, out string dataMime))
            return dataMime;
        if (media.Uri != null && TryReadDataMime(media.Uri.OriginalString, out string uriMime))
            return uriMime;
        if (TryReadDataMime(media.Url, out string urlMime))
            return urlMime;
        return media.Kind == "audio" ? AudioMime(media.Format) : null;
    }

    static string? ResolveSource(MediaInfo media, string mime, out int size)
    {
        size = media.Data.Length;
        if (size > 0)
            return "data:" + mime + ";base64," + Convert.ToBase64String(media.Data.Span);
        string? source = media.DataUri ?? media.Uri?.OriginalString ?? media.Url;
        if (source == null || IsDataUri(source) == false)
            return null;
        int comma = source.IndexOf(',');
        if (comma < 0 || source.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase) == false)
            return null;
        ReadOnlySpan<char> payload = source.AsSpan(comma + 1);
        if (System.Buffers.Text.Base64.IsValid(payload, out size) == false || size == 0)
            return null;
        return string.Concat("data:", mime, ";base64,", payload);
    }

    static bool IsMimeToken(string mime)
    {
        if (mime.Contains('/', StringComparison.Ordinal) == false)
            return false;
        foreach (char character in mime)
        {
            if (char.IsWhiteSpace(character) || character is ';' or ',' or '"' or '\'' or '<' or '>')
                return false;
        }
        return true;
    }

    static string KindLabel(string kind) => kind switch
    {
        "image" => "图片",
        "audio" => "音频",
        "video" => "视频",
        _ => "文件",
    };

    static string? AudioMime(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
            return null;
        if (format.Contains('/', StringComparison.Ordinal))
            return format;
        return format.ToLowerInvariant() switch
        {
            "mp3" => "audio/mpeg",
            "wav" => "audio/wav",
            "ogg" or "opus" => "audio/ogg",
            "m4a" => "audio/mp4",
            "flac" => "audio/flac",
            "aac" => "audio/aac",
            "webm" => "audio/webm",
            _ => "audio/" + format.ToLowerInvariant(),
        };
    }

    static bool TryReadDataMime(string? value, out string mime)
    {
        mime = "";
        if (value == null || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase) == false)
            return false;
        int comma = value.IndexOf(',');
        if (comma <= 5)
            return false;
        string header = value[5..comma];
        int semicolon = header.IndexOf(';');
        mime = (semicolon < 0 ? header : header[..semicolon]).Trim();
        return mime.Length > 0;
    }

    static bool IsDataUri(string value) => value.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

    static string? ReadString(object target, string propertyName)
    {
        PropertyInfo? property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        object? value = property?.GetValue(target);
        return value switch
        {
            string text => text,
            Uri uri => uri.OriginalString,
            _ => null,
        };
    }

    static ReadOnlyMemory<byte> ReadBytes(object target, string propertyName)
    {
        PropertyInfo? property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        object? value = property?.GetValue(target);
        return value switch
        {
            byte[] bytes => bytes.AsMemory(),
            ReadOnlyMemory<byte> memory => memory,
            _ => default,
        };
    }

    static void AppendFunctionCall(StringBuilder text, FunctionCallContent call)
    {
        text.Append("函数调用 ").AppendLine(FormatFunctionName(call.PluginName, call.FunctionName));
        if (string.IsNullOrWhiteSpace(call.Id) == false)
            text.Append("调用 ID: ").AppendLine(call.Id);
        if (call.Arguments is { Count: > 0 } arguments)
        {
            foreach ((string key, object? value) in arguments)
                text.Append(key).Append(": ").AppendLine(FormatValue(value));
        }
        if (call.Exception != null)
            text.Append("异常: ").AppendLine(call.Exception.GetType().Name + ": " + call.Exception.Message);
    }

    static void AppendFunctionResult(StringBuilder text, FunctionResultContent result)
    {
        text.Append("函数结果 ").AppendLine(FormatFunctionName(result.PluginName, result.FunctionName));
        if (string.IsNullOrWhiteSpace(result.CallId) == false)
            text.Append("调用 ID: ").AppendLine(result.CallId);
        text.AppendLine(FormatValue(result.Result));
    }

    static string FormatFunctionName(string? pluginName, string? functionName)
    {
        string name = string.IsNullOrWhiteSpace(pluginName) ? functionName ?? "" : pluginName + "." + functionName;
        return name.Length == 0 ? "未知函数" : name;
    }

    static string FormatValue(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return text;
            case Exception exception:
                return exception.GetType().Name + ": " + exception.Message;
            case JsonElement element:
                return element.GetRawText();
            case JsonDocument document:
                return document.RootElement.GetRawText();
            case Uri uri:
                return uri.OriginalString;
            case byte[] bytes:
                return "[" + bytes.Length + " 字节二进制数据]";
            case ReadOnlyMemory<byte> memory:
                return "[" + memory.Length + " 字节二进制数据]";
            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture) ?? "";
        }

        try
        {
            return JsonSerializer.Serialize(value);
        }
        catch (Exception exception)
        {
            return value + " (" + exception.GetType().Name + ")";
        }
    }

    static bool IsScalar(Type type) =>
        type == typeof(string) || type == typeof(Uri) || type == typeof(byte[]) ||
        type == typeof(ReadOnlyMemory<byte>) || Nullable.GetUnderlyingType(type) == typeof(ReadOnlyMemory<byte>) ||
        type.IsEnum || type.IsPrimitive || type == typeof(decimal);

    static string DescribeValue(object? value) => value switch
    {
        null => "",
        string text => DescribeText(text),
        Uri uri => DescribeText(uri.OriginalString),
        byte[] bytes => "[" + bytes.Length + " 字节]",
        ReadOnlyMemory<byte> memory => "[" + memory.Length + " 字节]",
        _ => DescribeText(FormatValue(value)),
    };

    static string DescribeText(string text) =>
        text.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? "内嵌数据（" + text.Length + " 字符）"
            : text;

    static string SafeFileName(string prefix, string mime)
    {
        string extension = mime.ToLowerInvariant() switch
        {
            "image/png" => "png",
            "image/jpeg" or "image/jpg" => "jpg",
            "image/gif" => "gif",
            "image/webp" => "webp",
            "image/bmp" => "bmp",
            "image/avif" => "avif",
            "image/x-icon" or "image/vnd.microsoft.icon" => "ico",
            "audio/mpeg" or "audio/mp3" => "mp3",
            "audio/wav" or "audio/x-wav" => "wav",
            "audio/ogg" => "ogg",
            "audio/mp4" or "audio/m4a" => "m4a",
            "audio/flac" or "audio/x-flac" => "flac",
            "audio/aac" => "aac",
            "audio/webm" => "webm",
            "video/mp4" => "mp4",
            "video/webm" => "webm",
            "video/quicktime" => "mov",
            "video/x-matroska" => "mkv",
            "video/x-msvideo" => "avi",
            "text/plain" => "txt",
            "text/markdown" => "md",
            "text/csv" => "csv",
            "application/json" => "json",
            "application/xml" or "text/xml" => "xml",
            "application/pdf" => "pdf",
            _ => "bin",
        };
        return prefix + "." + extension;
    }

    static string Attr(string? value) => WebUtility.HtmlEncode(value ?? "");

    readonly record struct MediaInfo(string Kind, string TypeName, string? Mime, string? Format,
        ReadOnlyMemory<byte> Data, string? DataUri, Uri? Uri, string? Url);

    const string ContentStyle = "display:flex;flex-direction:column;gap:6px;min-width:0;max-width:100%;white-space:normal;";
    const string GroupStyle = "display:flex;flex-direction:column;gap:6px;min-width:0;max-width:100%;";
    const string SourceStyle = "display:flex;flex-direction:column;gap:4px;min-width:0;max-width:100%;";
    const string RoleStyle = "display:inline-flex;align-self:flex-start;max-width:100%;padding:1px 7px;border:1px solid var(--alife-border);border-radius:999px;background:var(--alife-bg-subtle);color:var(--alife-text-secondary);font:600 11px/1.6 system-ui;overflow-wrap:anywhere;";
    const string TextStyle = "white-space:pre-wrap;overflow-wrap:anywhere;min-width:0;";
    const string MediaStyle = "display:block;max-width:min(420px,100%);max-height:360px;width:auto;height:auto;border-radius:10px;border:1px solid var(--alife-border);background:var(--alife-bg-subtle);";
    const string CardStyle = "min-width:0;max-width:100%;padding:8px 10px;border:1px solid var(--alife-border);border-radius:10px;background:var(--alife-bg-subtle);color:var(--alife-text);";
    const string CardHeaderStyle = "display:flex;align-items:center;flex-wrap:wrap;gap:6px;min-width:0;";
    const string KindStyle = "font-size:12px;font-weight:600;color:var(--alife-text-secondary);";
    const string TypeStyle = "min-width:0;overflow-wrap:anywhere;font:12px/1.5 Consolas,monospace;color:var(--alife-text-tertiary);";
    const string DetailStyle = "margin-top:4px;white-space:pre-wrap;overflow-wrap:anywhere;font-size:12px;line-height:1.65;color:var(--alife-text-secondary);";
    const string PreStyle = "margin:6px 0 0;padding:6px 8px;white-space:pre-wrap;overflow-wrap:anywhere;font:12px/1.65 Consolas,monospace;color:var(--alife-text-secondary);background:var(--alife-bg-container);border-radius:6px;";
    const string SummaryStyle = "display:flex;align-items:center;flex-wrap:wrap;gap:6px;min-width:0;cursor:pointer;color:var(--alife-text);";
}
