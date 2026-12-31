using System;
using System.Collections.Generic;
using Alife.Framework;
using Alife.Function.VirtualWorld;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    const string SceneTag = "[虚拟世界]";
    const string ReadyTag = "虚拟世界已就绪。";
    (string Actor, string Viewer, string Visibility)? reported;

    void OnChatContentSend(ChatMessageContent message)
    {
        if (platform is not { } world || reported == null) return;
        // 纯推送以标记开头，合并推送则以用户发言开头。此时尚未附加时间戳。
        if (message.Content?.StartsWith(ChatBot.PokeMessageTag, StringComparison.Ordinal) == true) return;
        string changes = ReportPresence(world, changesOnly: true);
        if (changes.Length > 0) message.Content += $"\n{SceneTag}{changes}";
    }

    string ReportPresence(WorldPlatform world, bool changesOnly = false)
    {
        (string Actor, string Viewer, string Visibility) current = world.Presence(Character.Name);
        (string Actor, string Viewer, string Visibility)? previous = changesOnly ? reported : null;
        reported = current;
        if (previous == current) return "";
        string location = previous?.Actor == current.Actor ? "" : $"你在{current.Actor}";
        if (previous?.Viewer != current.Viewer)
            location += (location.Length == 0 ? "" : "，") + $"用户看{current.Viewer}";
        if (previous?.Visibility == current.Visibility) return location;
        return location.Length == 0 ? current.Visibility : location + "。" + current.Visibility;
    }

    void NotifyWorldReady(string? result)
    {
        WorldPlatform world = WorldPlatform.Current;
        Dictionary<string, string> previous = PreviousReport();
        reported = (previous.GetValueOrDefault("你在", ""), previous.GetValueOrDefault("用户看", ""),
            previous.GetValueOrDefault("桌宠", ""));
        string presence = ReportPresence(world, changesOnly: true);
        string state = DescribeState(world.GetCharacter(Character.Name), previous, result);
        if (presence.Length == 0 && state.Length == 0) return;
        interactor.Poke((previous.Count == 0 ? ReadyTag : SceneTag) + presence
            + (presence.Length > 0 && state.Length > 0 ? "。" : "") + state);
    }

    string DescribeState(WorldCharacter person, Dictionary<string, string>? previous = null, string? result = null)
    {
        WorldNeeds needs = person.Needs;
        string activity = simulation?.DescribeActivity(Character.Name) ?? "空闲";
        if (activity == previous?.GetValueOrDefault("活动"))
            activity = result == SimulationWorld.Restored ? "" : result ?? "";
        else activity = result + activity;
        List<string> changes = [];
        Add("饱食", needs.Satiety);
        Add("水分", needs.Hydration);
        Add("清洁", needs.Cleanliness);
        Add("精力", needs.Energy);
        if (changes.Count == 0) return activity;
        return (activity.Length == 0 ? "" : activity + "。") + string.Join("，", changes) + (changes.Count == 4 ? "（满值100）" : "");

        void Add(string label, int value)
        {
            if (previous?.GetValueOrDefault(label) != value.ToString()) changes.Add($"{label} {value}");
        }
    }

    // 仅挂接世界时从本角色已有的插件回执还原基线。清空上下文后会重新告知，不改历史或系统提示。
    Dictionary<string, string> PreviousReport()
    {
        Dictionary<string, string> fields = new();
        string source = Interactor<LifeSimulationService>.GetMessageTag();
        IReadOnlyList<ChatMessageContent> history = ChatBot.ChatHistory;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            ChatMessageContent message = history[i];
            if (message.Role != AuthorRole.User || message.Content is not string text) continue;
            if (text.Contains(SceneTag) == false && text.Contains(source) == false) continue;
            string[] lines = text.Split('\n');
            for (int j = lines.Length - 1; j >= 0; j--)
            {
                string line = lines[j].TrimEnd();
                string report = line.StartsWith(source, StringComparison.Ordinal) ? line[source.Length..] : line;
                bool initial = report.StartsWith(ReadyTag, StringComparison.Ordinal);
                if (initial) report = report[ReadyTag.Length..];
                else if (report.StartsWith(SceneTag, StringComparison.Ordinal)) report = report[SceneTag.Length..];
                else if (report == line || report.StartsWith("你在", StringComparison.Ordinal) == false) continue;
                foreach (string part in report.Split('。')) ReadPart(part);
                if (initial) return fields;
            }
        }
        return fields;

        void ReadPart(string part)
        {
            if (part.StartsWith(SimulationWorld.Restored, StringComparison.Ordinal)) part = part[SimulationWorld.Restored.Length..];
            if (part.StartsWith("正在", StringComparison.Ordinal) || part == "空闲") fields.TryAdd("活动", part);
            else if (part.StartsWith("桌宠", StringComparison.Ordinal) || part.EndsWith("，无活动桌宠", StringComparison.Ordinal))
                fields.TryAdd("桌宠", part);
            else
                foreach (string fact in part.Split('，'))
                {
                    if (fact.StartsWith("你在", StringComparison.Ordinal)) fields.TryAdd("你在", fact["你在".Length..]);
                    else if (fact.StartsWith("用户看", StringComparison.Ordinal)) fields.TryAdd("用户看", fact["用户看".Length..]);
                    else if (fact.Split(' ') is [string key, string value] && key is "饱食" or "水分" or "清洁" or "精力")
                        fields.TryAdd(key, value.Replace("（满值100）", ""));
                }
        }
    }
}

internal sealed partial class SimulationWorld
{
    internal string? DescribeActivity(string actor)
    {
        lock (active)
        {
            if (active.TryGetValue(actor, out RoleActivity? activity) == false) return null;
            if (activity is Work) return $"正在{activity.Label}，还需{Duration(activity.Remaining)}，离开会暂停";
            Rest rest = (Rest)activity;
            if (rest.Leaving) return null;
            string timing = rest.Activity.IsTimed ? $"还需{Duration(rest.Remaining)}" : "可用 GetUp 起身";
            string action = rest.Activity == InteractionRules.Sit ? "休息" : rest.Activity.Action;
            return $"正在{action}（{rest.Target.Name}），{timing}";
        }
    }
}
