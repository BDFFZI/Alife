using System;
using System.Collections.Generic;
using System.Text;
using ToolGood.Words.Pinyin;

namespace Alife.Function.AuditoryKeyword.Zipformer;

static class KeywordTokenization
{
    internal static string BuildKeywords(IReadOnlyList<string> keywords)
    {
        StringBuilder builder = new();
        foreach (string keyword in keywords)
        {
            string line = BuildLine(keyword);
            if (line.Length == 0)
                continue;
            if (builder.Length > 0)
                builder.Append('\n');
            builder.Append(line);
        }
        return builder.ToString();
    }

    static readonly string[] Initials = [
        "zh", "ch", "sh",
        "b", "p", "m", "f", "d", "t", "n", "l",
        "g", "k", "h", "j", "q", "x", "r", "z", "c", "s", "y", "w"
    ];

    static string BuildLine(string keyword)
    {
        if (WordsHelper.HasChinese(keyword) == false)
            return "";

        string[] syllables = WordsHelper.GetPinyinList(keyword, true);
        StringBuilder builder = new();
        foreach (string syllable in syllables)
            AppendSyllable(builder, syllable);
        if (builder.Length == 0)
            return "";

        builder.Append(" @");
        builder.Append(keyword);
        return builder.ToString();
    }

    static void AppendSyllable(StringBuilder builder, string syllable)
    {
        string value = syllable.ToLowerInvariant();
        string initial = "";
        foreach (string candidate in Initials)
        {
            if (value.StartsWith(candidate, StringComparison.Ordinal) && value.Length > candidate.Length)
            {
                initial = candidate;
                break;
            }
        }

        if (builder.Length > 0)
            builder.Append(' ');
        if (initial.Length == 0)
        {
            builder.Append(value);
            return;
        }

        builder.Append(initial);
        builder.Append(' ');
        builder.Append(value[initial.Length..]);
    }
}
