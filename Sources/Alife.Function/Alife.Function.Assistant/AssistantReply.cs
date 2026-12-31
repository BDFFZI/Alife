using System;
using System.Text.RegularExpressions;
using Alife.Framework;
using Markdig;
using Markdig.Parsers.Inlines;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.Assistant;

sealed class AssistantReply
{
    public static bool IsToolResult(ChatMessage message)
    {
        if (message.IsUser == false) return false;
        ReadOnlySpan<char> text = message.Content;
        if (text.StartsWith("[时间(", StringComparison.Ordinal))
            text = text[(text.IndexOf('\n') + 1)..];
        return text.StartsWith(ChatBot.PokeMessageTag, StringComparison.Ordinal);
    }

    public static (int Answer, int Last) FindAnswer(ChatMessage[] messages, int first)
    {
        // 每次系统推送与随后的模型回复占两条消息，仍属于同一次提问。
        int last = first;
        while (last + 2 < messages.Length && IsToolResult(messages[last + 1]))
            last += 2;

        // 消息过滤可能要求模型单独补一个空注释，正文仍在上一条回复中。
        if (last > first && messages[last].IsInputting == false && messages[last].Content.Trim() == "<!---->" &&
            messages[last - 1].Content.Contains("[回复格式纠正]", StringComparison.Ordinal))
            return (last - 2, last);
        return (last, last);
    }

    public string Text { get; }
    public string? Suggestions { get; }
    public bool IsToolCall { get; }
    public string? ToolNote { get; }
    public MarkupString Html => new(html ??= Markdown.ToHtml(Text, Pipeline));

    public AssistantReply(string content, bool reviewing)
    {
        string text = Regex.Replace(content, @"<!--[\s\S]*?(?:-->|$)", "").Trim();
        int marker = reviewing ? text.IndexOf(MemoryReview.Marker, StringComparison.Ordinal) : -1;
        if (marker >= 0)
        {
            Suggestions = text[(marker + MemoryReview.Marker.Length)..].Trim();
            text = text[..marker].TrimEnd();
        }
        Text = text;
        // 工具返回会延迟推送。以 XML 调用收尾时，先收进处理过程。
        IsToolCall = Regex.IsMatch(text, @"<(?:[\p{L}_][\w.:-]*(?:\s+[^<>]*)?/|/[\p{L}_][\w.:-]*)>\z");
        if (IsToolCall && text[0] != '<')
            ToolNote = text[..text.IndexOf('<')].TrimEnd();
    }

    public string GetStage(ChatMessage message, bool afterTool)
    {
        if (message.IsReasoning) return "正在思考";
        if (IsToolCall) return message.IsInputting ? "正在调用工具" : "等待工具返回";
        if (Text.Length > 0) return "正在回答";
        if (message.Content.Length > 0) return "正在接收回复";
        return afterTool ? "已收到工具结果，等待模型回复" : "等待模型回复";
    }

    public string? GetExcerpt(ChatMessage message, AssistantReply? previous)
    {
        if (message.IsInputting == false && IsToolCall == false) return null;
        if (IsToolCall == false && Text.Length > 0) return null;
        string? source = message.IsReasoning ? message.Reasoning : IsToolCall ? ToolNote : previous?.ToolNote;
        ReadOnlySpan<char> text = source.AsSpan().Trim();
        if (text.IsEmpty) return null;
        const int limit = 160;
        if (text.Length <= limit) return text.ToString();
        int start = text.Length - limit;
        if (char.IsLowSurrogate(text[start])) start++;
        return string.Concat("…", text[start..]);
    }

    static readonly MarkdownPipeline Pipeline = CreatePipeline();
    string? html;

    static MarkdownPipeline CreatePipeline()
    {
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder().DisableHtml().UsePipeTables().UseSoftlineBreakAsHardlineBreak();
        // 模型回复中的链接和图片仅作文字展示，避免在客户端导航或请求远程资源。
        builder.InlineParsers.TryRemove<LinkInlineParser>();
        builder.InlineParsers.TryRemove<AutolinkInlineParser>();
        return builder.Build();
    }
}
