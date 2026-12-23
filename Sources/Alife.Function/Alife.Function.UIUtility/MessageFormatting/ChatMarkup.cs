using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Alife.Framework;

namespace Alife.Function.MessageFormatting;

sealed class ChatMarkup
{
    public static string? Format(ChatMessage message, IReadOnlyCollection<string>? plainAreas)
    {
        string text = message.Content;
        if (text.Contains(message.IsUser ? '[' : '<') == false)
            return null;

        ChatMarkup cache = Cache.GetOrCreateValue(message);
        lock (cache)
        {
            if (ReferenceEquals(text, cache.source) && cache.streaming == message.IsInputting && (plainAreas == null || ReferenceEquals(plainAreas, cache.areas)))
                return cache.html;

            cache.source = text;
            cache.areas = plainAreas;
            cache.streaming = message.IsInputting;
            cache.html = message.IsUser ? RenderInput(text) : Render(text, plainAreas, cache.streaming);
            return cache.html;
        }
    }

    static readonly ConditionalWeakTable<ChatMessage, ChatMarkup> Cache = new();
    static readonly Regex InputTag = new(
        @"(?m)^(?<fence> *```)|\[(?<label>[\u4e00-\u9fff][^\[\]\r\n()（）:：]*)(?:[(（](?<value>[^\[\]\r\n]*)[)）]|[:：] *(?<value>[^\[\]\r\n]*))?\]|^\[(?<id>-?\d+)(?:\((?<speaker>[^\[\]\r\n]*)\))?\][:：]",
        RegexOptions.NonBacktracking);
    static readonly Regex InputNotes = new(@"(?:\r?\n[（(][^\r\n]*[)）])+\z", RegexOptions.NonBacktracking);
    static readonly Regex Tag = new("""(?s)<!--.*?(?:-->|\z)|<\?.*?(?:\?>|\z)|<(?<close>/)?(?<name>[\p{L}_][\w.:-]*)(?:\s+(?:[^<>"']|"[^"]*"|'[^']*')*)?/?>""", RegexOptions.NonBacktracking);
    static readonly Regex Attribute = new("""([\w.:-]+)\s*=\s*(?:"([^"]*)"|'([^']*)')""", RegexOptions.NonBacktracking);
    static readonly Regex Unfinished = new("""</?(?:[\p{L}_][\w.:-]*(?:\s+(?:[^<>"']|"[^"]*"|'[^']*')*(?:"[^"]*|'[^']*)?)?/?)?\z|<!-?\z""", RegexOptions.NonBacktracking);
    static readonly Regex Token = new("""(?<string>"(?:\\.|[^"\\\r\n])*"|'(?:\\.|[^'\\\r\n])*')|(?<number>\b\d+(?:\.\d+)?\b)|\b(?:class|def|async|await|import|from|public|static|void|int|string|var|function|return|new|const|let|if|else|for|while|in|using|true|false|null|True|False|None|print|SELECT|FROM|WHERE)\b""", RegexOptions.NonBacktracking);
    static readonly (string Language, Regex Pattern)[] Languages = [
        ("Python", new(@"(?m)^\s*(?:from\s+\S+\s+import |import \w|def \w+\(|print\(|for .+ in .+:)")),
        ("JavaScript", new(@"(?m)^\s*(?:(?:const|let|var)\s+\w+\s*=|(?:async )?function \w+|console\.\w+\()")),
        ("C#", new(@"(?m)^\s*(?:using [\w.]+;|namespace \w|Console\.Write|public (?:static |class |void ))")),
        ("JSON", new("""^\s*(?:\{\s*"[^"]+"\s*:|\[\s*[\d"{])""")),
        ("SQL", new(@"(?is)^\s*(?:select\b.+\bfrom\b|insert into |update .+ set |create table )")),
        ("Shell", new(@"(?m)^\s*(?:#!.*/(?:ba)?sh|(?:echo|export|curl|git|dotnet|npm|pip) )")),
        ("XML", new(@"^\s*<[\w!?][^>]*>")),
        ("代码", new(@"(?m)^\s*(?:\w+(?:\.\w+)*\s*(?:\([^)]*\);?|\s*=\s*[^=].*)|[{}])\s*$"))
    ];

    bool streaming;
    string? source;
    string? html;
    IReadOnlyCollection<string>? areas;

    static string? RenderInput(string text)
    {
        List<Match> tags = [];
        bool inCode = false;
        int end = 0;
        foreach (Match tag in InputTag.Matches(text))
        {
            if (tag.Groups["fence"].Success)
            {
                inCode = !inCode;
                continue;
            }
            // 和 Token 统计相同，只有行首和紧接前一标签的位置能开始新段。
            if (inCode || (tag.Index != end && text[tag.Index - 1] != '\n')) continue;
            int next = tag.Index + tag.Length;
            if (next < text.Length && text[next] == '(' && tag.Groups["label"].Success) continue;
            tags.Add(tag);
            end = next;
        }
        if (tags.Count == 0) return null;

        StringBuilder result = new();
        result.Append(WebUtility.HtmlEncode(text[..tags[0].Index].TrimEnd('\r', '\n')));
        bool section = false;
        for (int i = 0; i < tags.Count; i++)
        {
            Match tag = tags[i];
            string label = tag.Groups["label"].Value;
            string value = WebUtility.HtmlEncode(tag.Groups["value"].Value);
            bool speaker = tag.Groups["id"].Success;
            bool metadata = label is "时间" or "系统推送消息";
            bool adjacent = i > 0 && tags[i - 1].Index + tags[i - 1].Length == tag.Index;
            if (section && speaker == false && (adjacent == false || metadata || label == "源"))
            {
                result.Append("</span>");
                section = false;
            }

            if (metadata)
            {
                result.Append("""<span style="display:block;margin:5px 0;color:var(--alife-text-secondary);font:13px/1.6 system-ui">""")
                    .Append(label == "时间" && value.Length > 0 ? value : label + value).Append("</span>");
            }
            else
            {
                if (section == false)
                {
                    result.Append("""<span style="display:block;margin:5px 0;padding:6px 12px;border-left:3px solid var(--alife-primary);border-radius:4px 9px 9px 4px;background:color-mix(in srgb,var(--alife-primary-bg) 54%,var(--alife-bg-container));color:var(--alife-text)">""");
                    section = true;
                }
                if (speaker)
                {
                    string name = WebUtility.HtmlEncode(tag.Groups["speaker"].Value);
                    string id = tag.Groups["id"].Value;
                    result.Append("""<span style="display:block"><strong style="font-size:14px;font-weight:600">""")
                        .Append(name.Length == 0 ? id : name).Append("</strong>");
                    if (name.Length > 0)
                        result.Append("""<small style="margin-left:6px;color:var(--alife-text-secondary)">""").Append(id).Append("</small>");
                    result.Append('：');
                }
                else
                {
                    result.Append("""<span style="display:inline-flex;align-items:baseline;gap:6px;max-width:100%;box-sizing:border-box;margin:2px 6px 4px 0;padding:2px 8px;border-radius:6px;background:var(--alife-bg-container);color:var(--alife-text-secondary);font:13px/1.6 system-ui;overflow-wrap:anywhere;vertical-align:middle">""")
                        .Append("""<strong style="flex-shrink:0;max-width:100%;color:var(--alife-primary-text);font-weight:600">""")
                        .Append(label == "源" ? "来源" : WebUtility.HtmlEncode(label)).Append("</strong>");
                    if (value.Length > 0)
                        result.Append("<span>").Append(value).Append("</span>");
                    result.Append("</span>");
                }
            }
            int limit = i + 1 < tags.Count ? tags[i + 1].Index : text.Length;
            string body = text[(tag.Index + tag.Length)..limit].Trim('\r', '\n');
            // 模块附加的括号提示属于本段，不应连在最后一位发言人的正文里。
            Match notes = InputNotes.Match(body);
            if (notes.Success)
                body = body[..notes.Index];
            if (speaker)
                result.Append(WebUtility.HtmlEncode(body)).Append("</span>");
            else if (body.Length > 0)
                result.Append("""<span style="display:block">""").Append(WebUtility.HtmlEncode(body)).Append("</span>");
            if (notes.Success)
                result.Append("""<span style="display:block;margin-top:6px;padding-top:6px;border-top:1px solid var(--alife-split);color:var(--alife-text-secondary);font-size:13px;line-height:1.65">""")
                    .Append(WebUtility.HtmlEncode(notes.Value.TrimStart('\r', '\n'))).Append("</span>");
        }
        if (section) result.Append("</span>");
        return result.ToString();
    }

    static string? Render(string text, IReadOnlyCollection<string>? areas, bool streaming)
    {
        StringBuilder result = new();
        int start = 0;
        Stack<string> functions = new();
        while (Tag.Match(text, start) is { Success: true } tag)
        {
            result.Append(WebUtility.HtmlEncode(text[start..tag.Index]));
            start = tag.Index + tag.Length;
            if (tag.Groups["name"].Success == false)
                continue;

            string name = tag.Groups["name"].Value;
            if (tag.Groups["close"].Success)
            {
                if (functions.TryPeek(out string? current) && current.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    functions.Pop();
                    result.Append("</span></span>");
                    SkipLineBreak();
                }
                continue;
            }

            bool single = tag.Value.EndsWith("/>", StringComparison.Ordinal);
            if (single || areas?.Contains(name, StringComparer.OrdinalIgnoreCase) != true)
            {
                AppendStrip(result, tag, name);
                if (single)
                    result.Append("</span></span>");
                else
                    functions.Push(name);
                SkipLineBreak();
                continue;
            }

            // 原文区内保留程序源码，只收起本区域的结束标记。
            string closing = "</" + name + ">";
            int end = text.IndexOf(closing, start, StringComparison.OrdinalIgnoreCase);
            bool open = end < 0;
            if (open)
            {
                end = text.Length;
                int last = text.LastIndexOf('<');
                if (streaming && last >= start && closing.AsSpan().StartsWith(text.AsSpan(last), StringComparison.OrdinalIgnoreCase))
                    end = last;
            }
            AppendPlainArea(result, tag, name, text[start..end].Trim('\r', '\n'));
            start = open ? text.Length : end + closing.Length;
            SkipLineBreak();
        }

        int limit = streaming && Unfinished.Match(text, start) is { Success: true } partial ? partial.Index : text.Length;
        if (start == 0 && limit == text.Length)
            return null;
        result.Append(WebUtility.HtmlEncode(text[start..limit]));
        // 每一帧都生成完整的容器，下一帧再按实际结束标签确定正文边界。
        for (int i = 0; i < functions.Count; i++)
            result.Append("</span></span>");
        return result.ToString();

        void SkipLineBreak()
        {
            if (start < text.Length && text[start] == '\r') start++;
            if (start < text.Length && text[start] == '\n') start++;
        }
    }

    static void AppendStrip(StringBuilder html, Match tag, string name)
    {
        html.Append("""<span style="display:flex;align-items:stretch;margin:8px 0;border:1px solid var(--alife-warning-border);border-radius:10px;background:color-mix(in srgb,var(--alife-warning-bg) 32%,var(--alife-bubble-ai-bg));overflow:hidden">""")
            .Append("""<span style="display:flex;align-items:center;flex:none;max-width:70%;padding:7px 11px;background:var(--alife-warning-bg);color:var(--alife-warning);font:600 13px/1.5 system-ui"><span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap">""")
            .Append(WebUtility.HtmlEncode(name))
            .Append("""</span></span><span style="min-width:0;flex:1;align-self:center;padding:7px 11px;color:var(--alife-text);line-height:1.6">""");
        AppendArguments(html, tag);
    }

    static void AppendArguments(StringBuilder html, Match tag)
    {
        foreach (Match attribute in Attribute.Matches(tag.Value))
        {
            string value = attribute.Groups[2].Success ? attribute.Groups[2].Value : attribute.Groups[3].Value;
            html.Append("""<span style="display:block;min-width:0;overflow:hidden;white-space:nowrap;text-overflow:ellipsis;font:400 12px/1.6 system-ui;color:var(--alife-text-secondary)">""")
                .Append(WebUtility.HtmlEncode(attribute.Groups[1].Value)).Append(' ')
                .Append(WebUtility.HtmlEncode(WebUtility.HtmlDecode(value))).Append("</span>");
        }
    }

    static void AppendPlainArea(StringBuilder html, Match tag, string name, string body)
    {
        string? language = Languages.FirstOrDefault(entry => entry.Pattern.IsMatch(body)).Language;
        html.Append("""<span style="display:block;margin:8px 0;border:1px solid var(--alife-border);border-radius:12px;background:var(--alife-bg-subtle);overflow:hidden">""")
            .Append("""<span style="display:flex;align-items:center;gap:10px;color:var(--alife-primary);background:var(--alife-primary-bg);font:600 13px/1.5 system-ui;padding:7px 12px;border-bottom:1px solid var(--alife-border)">""")
            .Append("""<span style="margin-right:auto;flex:none;max-width:65%;overflow-wrap:anywhere">""").Append(WebUtility.HtmlEncode(name)).Append("</span>");
        AppendArguments(html, tag);
        if (language != null && language.Equals(name, StringComparison.OrdinalIgnoreCase) == false)
            html.Append(language);
        html.Append("</span>");
        if (language == null)
            html.Append("""<span style="display:block;padding:10px 12px;color:var(--alife-text)">""").Append(WebUtility.HtmlEncode(body)).Append("</span>");
        else
            AppendCode(html, body);
        html.Append("</span>");
    }

    static void AppendCode(StringBuilder html, string code)
    {
        html.Append("""<code style="display:block;overflow:auto;scrollbar-width:thin;max-height:42vh;white-space:pre;font:clamp(12px,3.4vw,14px)/1.65 Consolas,monospace;padding:10px 12px;color:var(--alife-text)">""");
        int start = 0;
        foreach (Match token in Token.Matches(code))
        {
            string tone = token.Groups["string"].Success ? "error" : token.Groups["number"].Success ? "warning" : "primary";
            html.Append(WebUtility.HtmlEncode(code[start..token.Index]))
                .Append($"<span style=\"color:var(--alife-{tone})\">")
                .Append(WebUtility.HtmlEncode(token.Value)).Append("</span>");
            start = token.Index + token.Length;
        }
        html.Append(WebUtility.HtmlEncode(code[start..])).Append("</code>");
    }
}
