using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.DeskPet;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

public sealed partial class LifeSimulationService
{
    async Task AttachActivityAsync(SimulationWorld current)
    {
        // 视频桌宠的布局尚未建立时返回零坐标。等原有角色更新节拍再次检查。
        if (WorldPlatform.Current.GetCharacter(Character.Name).Activity != null &&
            ChatActivity.Container.Instances.OfType<IDeskPet>().FirstOrDefault() is { } pet &&
            (pet is ChatBehaviour { IsAwaked: false } || await pet.GetPosition() == Vector2.Zero)) return;
        if (simulation != null)
        {
            SimulationWorld.ActivityCompleted -= OnActivityCompleted;
            SimulationWorld.ActivityCompleted += OnActivityCompleted;
        }
        simulation = current;
        string? result = await current.RestoreActivityAsync(ChatActivity);
        if (current.Ready) NotifyWorldReady(result);
    }
}

internal sealed partial class SimulationWorld
{
    internal const string Restored = "已恢复原活动，";

    internal async Task<string?> RestoreActivityAsync(ChatActivity chat)
    {
        string actor = chat.Character.Name;
        lock (active) if (active.ContainsKey(actor)) return null;
        SavedActivity? saved = SettleOfflineRest(actor, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (saved == null) return platform.TakeActivityResult(actor);
        WorldDrop target = saved.Target;
        ActivityRule rule = activities[target.Name];
        try
        {
            if (rule is WorkSite site)
            {
                CheckWork(actor, target);
                if (platform.GetCharacter(actor).StackCount(site.Tool) == 0)
                    throw new InvalidOperationException($"缺少{site.Tool}。");
                await ApproachAsync(actor, target.WorldId, target.X, target.Y);
                if (Ready == false) return null;
                StartWork(chat, target, saved.Elapsed);
            }
            else await StartRestAsync(actor, target, (FurnitureActivity)rule, chat, saved.Elapsed);
            return Restored;
        }
        catch (InvalidOperationException error)
        {
            if (rule is WorkSite) Pause(actor, target, saved.Elapsed);
            platform.SaveActivity(actor, null);
            return DescribeInterruption(target, error.Message);
        }
    }

    string DescribeInterruption(WorldDrop target, string reason)
    {
        string action = activities.GetValueOrDefault(target.Name) is FurnitureActivity activity ? activity.Action : $"{target.Name}作业";
        return $"{action}已中断，{reason}";
    }

    SavedActivity? SettleOfflineRest(string actor, long now)
    {
        // 角色激活与世界的离线结算可能恰好同一刻发生。
        lock (active)
        {
            WorldCharacter person = platform.GetCharacter(actor);
            if (person.Activity is not SavedActivity saved) return null;
            WorldDrop target = saved.Target;
            if (IsEnabled(actor) == false) return platform.SaveActivity(actor, null);
            if (person.WorldId != target.WorldId || platform.Worlds.ContainsKey(target.WorldId) == false)
                return Cancel("所在世界已变化。");
            WorldDrop? live = platform.Drops.FirstOrDefault(d => d.Id == target.Id);
            if (live == null) return Cancel("目标已移除。");
            ActivityRule? rule = activities.GetValueOrDefault(target.Name);
            if (rule is WorkSite)
                return Work.Matches(target, live) ? saved with { Target = live } : Cancel("目标已变化。");
            if (target != live || rule is not FurnitureActivity activity)
                return Cancel("目标已变化。");
            if (activity.AdvancesOffline == false) return saved;

            long elapsed = saved.Elapsed + Math.Max(0, now - saved.CheckedAt);
            string? result = activity.IsTimed && elapsed >= activity.Seconds ? $"离线时{activity.Action}已完成。" : null;
            return platform.SettleRest(actor, target, activity, elapsed, now, platform.GetPressureConfig(actor, configurations), result);

            SavedActivity? Cancel(string reason)
            {
                platform.SaveActivity(actor, null, result: DescribeInterruption(target, reason));
                platform.AdvanceNeeds(actor, now, platform.GetPressureConfig(actor, configurations));
                return null;
            }
        }
    }
}
