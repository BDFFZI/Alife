using System;
using System.Collections.Generic;
using System.Diagnostics;
using Alife.Framework;

namespace Alife.Function.DeskPet;

internal sealed class ThoughtModule(ChatMessageStatistics statistics)
{
    public string? Update(string name, bool occupied)
    {
        ChatMessage? reply = null;
        if (occupied)
        {
            List<ChatMessage> messages = statistics.GetMessages(name);
            lock (messages)
            {
                if (messages.Count > 0 && messages[^1] is
                    { IsUser: false, IsInputting: true, IsReasoning: true, HasReasoning: true } last && last.Content.Length == 0)
                    reply = last;
            }
        }
        if (reply != thinkingMessage)
        {
            thinkingMessage = reply;
            thinkingStarted = Stopwatch.GetTimestamp();
            thinkingSeconds = 0;
            return "";
        }
        if (reply is null) return null;
        int seconds = (int)Stopwatch.GetElapsedTime(thinkingStarted).TotalSeconds;
        if (seconds == thinkingSeconds) return null;

        thinkingSeconds = seconds;
        string preview = reply.Reasoning;
        int start = Math.Max(0, preview.Length - 24);
        if (start > 0 && char.IsLowSurrogate(preview[start])) start++;
        return $"{preview[start..].ReplaceLineEndings(" ")}  {seconds}s";
    }

    ChatMessage? thinkingMessage;
    long thinkingStarted;
    int thinkingSeconds;
}
