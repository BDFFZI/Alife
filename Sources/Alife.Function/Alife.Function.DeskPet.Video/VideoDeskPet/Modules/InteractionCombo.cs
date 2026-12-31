using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace Alife.Function.DeskPet;

internal sealed class InteractionCombo
{
    const int NotificationScore = 6;
    readonly List<string> actions = new(NotificationScore);
    int score;
    long deadline;

    public string? Record(string action, long now, Vector2 position, string? fileName = null)
    {
        deadline = now + 2 * Stopwatch.Frequency;
        score += action switch {
            "提起" or "放下" => 1,
            "拖拽" => 2,
            "戳击" or "抚摸" => 3,
            "晃晕" or "撞晕" or "摔倒" or "吃文件" => NotificationScore,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
        };
        string location = action is "戳击" or "抚摸" ? "触点" : "桌宠中心";
        string file = fileName is null ? "" : $"，已移入回收站的文件名为 \"{fileName}\"";
        actions.Add($"{action}（{location} ({position.X:F0}, {position.Y:F0}){file}）");
        if (score < NotificationScore) return null;

        string summary = $"用户与桌宠互动了 {actions.Count} 次（屏幕像素坐标），依次是{string.Join("、", actions)}。";
        Clear();
        return summary;
    }

    public void ClearIfExpired(long now)
    {
        if (score > 0 && now >= deadline) Clear();
    }

    void Clear()
    {
        actions.Clear();
        score = 0;
    }
}
