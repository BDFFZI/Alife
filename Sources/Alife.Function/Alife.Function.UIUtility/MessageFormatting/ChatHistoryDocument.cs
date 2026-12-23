using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Alife.Framework;
using Markdig;
using Markdig.Parsers.Inlines;
using Markdig.Syntax;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.MessageFormatting;

internal sealed class ChatHistoryDocument : IMessageDocument
{
    public sealed class Section(string? title, string text)
    {
        public string? Title => title;
        public string Text => text;
        public MarkupString Html => new(html ??= Markdown.ToHtml(text, Pipeline));
        string? html;
    }

    public string? Title { get; }
    public List<Section> Sections { get; } = [];

    public ChatHistoryDocument(string text)
    {
        Match header = Header.Match(text);
        if (header.Success)
        {
            string value = header.Groups["value"].Value;
            Title = header.Groups["name"].Value == "记忆存档" ? MemoryTitle(value) : value;
            text = text[header.Length..].TrimStart('\r', '\n');
        }

        // 同一份功能说明可以包含多份工具文档。只在顶层段落切分，避免拆开示例代码。
        int start = 0;
        string? title = null;
        if (text.Contains("文档(", StringComparison.Ordinal))
        {
            foreach (Block block in Markdown.Parse(text, Pipeline))
            {
                int offset = block.Span.Start;
                if (block is ParagraphBlock && Header.Match(text, offset) is { Success: true } tag
                    && tag.Groups["name"].Value.EndsWith("文档", StringComparison.Ordinal))
                {
                    AddSection(offset);
                    title = tag.Groups["value"].Value;
                    start = offset + tag.Length;
                }
                else if (title != null && block is HeadingBlock { Level: <= 2 })
                {
                    AddSection(offset);
                    title = null;
                    start = offset;
                }
            }
        }
        AddSection(text.Length);

        void AddSection(int end)
        {
            if (title != null || end > start)
                Sections.Add(new Section(title, text[start..end]));
        }
    }

    static readonly Regex Header = new(@"\G\[(?<name>\w+)\((?<value>[^\r\n\]]+)\)\]");
    static readonly MarkdownPipeline Pipeline = CreatePipeline();

    static MarkdownPipeline CreatePipeline()
    {
        // 文档里的 XML、链接和远程图片都只是示例，不能触发页面导航或网络请求。
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder().DisableHtml().UsePipeTables().UseSoftlineBreakAsHardlineBreak();
        builder.InlineParsers.TryRemove<LinkInlineParser>();
        builder.InlineParsers.TryRemove<AutolinkInlineParser>();
        return builder.Build();
    }

    static string MemoryTitle(string value)
    {
        string[] parts = value.Split('-');
        if (parts.Length != 3 || int.TryParse(parts[0], out int level) == false ||
            ParseTime(parts[1], out DateTime start) == false || ParseTime(parts[2], out DateTime end) == false)
            return value;
        string until = end.ToString(start.Date == end.Date ? "HH:mm:ss" : "yyyy-MM-dd HH:mm:ss");
        return $"{start:yyyy-MM-dd HH:mm:ss} – {until} · {level} 级";

        static bool ParseTime(string text, out DateTime time) =>
            DateTime.TryParseExact(text, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }
}
