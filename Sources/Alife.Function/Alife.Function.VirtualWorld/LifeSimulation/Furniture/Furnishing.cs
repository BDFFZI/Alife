using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    void RegisterActivity(string name, FurnitureActivity activity)
    {
        activities.Add(name, activity);
        RegisterInteraction(name, "家具使用", ToggleRestAsync, (drop, profile) => {
            RestView view = RestAt(drop)!;
            if (profile != null)
            {
                profile.Details.Add(new("状态", view.Actor == null ? "空闲" : $"{view.Actor}正在{activity.Action}"));
                if (activity.IsTimed) profile.Details.Add(new("时长", Duration(activity.Seconds)));
                profile.AddEffects(activity.IsTimed ? "效果" : $"每{Duration(activity.Seconds)}", activity.Gain);
            }
            if (view.Actor != null) return $"{view.Actor}正在{activity.Action}";
            return activity.IsTimed
                ? $"{activity.Action}{Duration(activity.Seconds)}，清洁 +{activity.Gain.Cleanliness}，完成自动结束"
                : $"可{activity.Action}恢复精力";
        });
    }

    internal sealed record RestView([property: System.Text.Json.Serialization.JsonIgnore] FurnitureActivity Activity,
        string? Actor, bool ShowSprite, bool Staged)
    {
        public string Action => Activity.Action;
        internal TaskProgress? Progress { get; init; }
    }
    sealed record Rest(string Actor, WorldDrop Target, FurnitureActivity Activity, ChatActivity? Chat)
        : RoleActivity(Actor, Target, Activity, Chat != null)
    {
        public override Task AssistAsync(SimulationWorld world) => world.AdvanceRestAsync(this, AssistSeconds(Seconds), true);
        public bool Leaving { get; set; }
        public Func<Task>? EndPose { get; set; }
    }

    internal RestView? RestAt(WorldDrop drop)
    {
        if (activities.GetValueOrDefault(drop.Name) is not FurnitureActivity activity) return null;
        lock (active)
        {
            Rest? rest = ActivityAt(drop) as Rest;
            if (rest?.Target != drop) rest = null;
            if (activity == InteractionRules.Fishing && rest == null) return null;
            bool sprite = rest != null && rest.EndPose == null && platform.GetCharacter(rest.Actor).X == null;
            return new(activity, rest?.Actor, sprite, rest?.EndPose != null) {
                Progress = rest == null ? null : ProgressOf(rest)
            };
        }
    }

    Task<string> ToggleRestAsync(string actor, WorldDrop drop, string? item)
    {
        if (item != null) throw new InvalidOperationException("无需道具，直接互动即可开始或结束。");
        RestView rest = RestAt(drop)!;
        return rest.Actor == actor
            ? GetUpAsync(actor, false)
            : StartRestAsync(actor, drop, rest.Activity, null);
    }

    internal async Task<string> StartRestAsync(string actor, WorldDrop drop, FurnitureActivity activity, ChatActivity? chat, int? restored = null)
    {
        if (IsEnabled(actor) == false) throw new InvalidOperationException("请先为角色启用虚拟世界。");
        if (activities.GetValueOrDefault(drop.Name) != activity)
            throw new InvalidOperationException($"不能在{drop.Name}上{activity.Action}。");
        if (RestAt(drop)?.Actor != null) throw new InvalidOperationException("这里已经有人了，请先起身。");
        StopWork(actor);
        await LeaveAsync(actor);
        OnSiteMotion wash = new(nameof(LifeSimulationService.Wash), .29f);
        bool atBasin = chat != null && drop.Name == "洗手池";
        bool washing = atBasin && await PlayAtAsync(chat!, drop, wash);
        if (washing) await platform.LocateAsync(actor);
        else if (chat != null) await platform.NavigateAsync(actor, drop.WorldId, drop.X, drop.Y);
        if (platform.IsNear(actor, drop.WorldId, drop.X, drop.Y) == false || platform.Drops.Contains(drop) == false)
            throw new InvalidOperationException("家具已移动或无法到达。");
        bool fishing = activity == InteractionRules.Fishing;
        Rest rest;
        lock (active)
        {
            if (active.ContainsKey(actor) || ActivityAt(drop) != null)
                throw new InvalidOperationException("角色或家具正在使用中。");
            if (fishing) drop = CastLine(actor, drop);
            rest = new(actor, drop, activity, chat) { Elapsed = restored ?? Resume(actor, drop) };
            active.Add(actor, rest);
            if (rest.FromAi) SaveProgress(rest);
        }
        try
        {
            if (atBasin) _ = RepeatMotionAsync(chat!, drop, wash, Active, () => Interrupt(actor, rest, "桌宠动作被打断"));
            if (chat != null && washing == false && await TryPoseAsync(chat, rest) == false)
                await platform.PlayMotionAsync(actor, activity.Motions);
        }
        catch
        {
            Interrupt(actor, rest);
            throw;
        }
        platform.RefreshDescriptions();
        Audio.Effect(drop.WorldId, fishing || InteractionRules.Washing.ContainsKey(drop.Name) ? "splash" : "cushion");
        if (fishing) return $"已下竿，需在场{Duration(activity.Seconds - rest.Elapsed)}，离开暂停。";
        if (activity.IsTimed) return $"开始{activity.Action}，{Duration(activity.Seconds - rest.Elapsed)}后自动结束。";
        string state = activity == InteractionRules.Sleep ? "已躺下睡觉" : "已坐下休息";
        return $"{state}，精力满后仍会继续。可聊天，想起身时调用 GetUp。";

        bool Active()
        {
            lock (active) return rest.Leaving == false && IsCurrent(rest);
        }
    }

    internal async Task<string> GetUpAsync(string actor, bool fromAi = true)
    {
        Rest rest = await LeaveAsync(actor) ?? throw new InvalidOperationException("当前没有使用家具。");
        if (fromAi && rest.FromAi && rest.EndPose == null) await platform.PlayMotionAsync(actor, "起身", "站起", "stand");
        return rest.Activity.IsTimed ? rest.Activity.Interrupted : "已起身。";
    }

    internal Task StopRestAsync(string actor) => LeaveAsync(actor);

    async Task<Rest?> LeaveAsync(string actor)
    {
        Rest? rest;
        lock (active)
        {
            rest = active.GetValueOrDefault(actor) as Rest;
            if (rest == null || rest.Leaving) return null;
            rest.Leaving = true;
            if (rest.FromAi) platform.SaveActivity(actor, null);
        }
        await FinishRestAsync(actor, rest);
        return rest;
    }

    async Task FinishRestAsync(string actor, Rest rest)
    {
        // 起身动画仍在绘制整件家具，播完再还给桌面。
        try
        {
            if (rest.EndPose != null) await rest.EndPose();
        }
        finally { Interrupt(actor, rest); }
    }

    void Interrupt(string actor, Rest rest, string? reason = null)
    {
        if (RemoveRest(actor, rest, reason, rest.Activity == InteractionRules.Fishing)) platform.RefreshDescriptions();
    }

    bool RemoveRest(string actor, Rest rest, string? reason, bool pause)
    {
        lock (active)
        {
            if (IsCurrent(rest) == false) return false;
            if (rest.FromAi && rest.Leaving == false) platform.SaveActivity(actor, null);
            if (pause) Pause(actor, rest.Target, rest.Elapsed);
            active.Remove(actor);
        }
        if (reason != null && rest.FromAi && rest.Leaving == false && Ready)
            ActivityCompleted?.Invoke(actor, $"{reason}，{rest.Activity.Interrupted}");
        return true;
    }

    internal void CheckRest()
    {
        Rest[] occupants;
        lock (active) occupants = active.Values.OfType<Rest>().ToArray();
        if (occupants.Length == 0) return;
        IReadOnlyList<WorldDrop> drops = platform.Drops;
        foreach (Rest rest in occupants)
        {
            string actor = rest.Actor;
            WorldDrop furniture = rest.Target;
            bool enabled = IsEnabled(actor);
            WorldDrop? current = drops.FirstOrDefault(drop => drop.Id == furniture.Id);
            bool present = current == furniture;
            string? reason = enabled ? InterruptionReason(actor, furniture, current, present, rest.Activity.RequiredTool) : null;
            if (enabled && reason == null) continue;
            bool pause = rest.Leaving == false && (rest.Activity == InteractionRules.Fishing || present);
            if (RemoveRest(actor, rest, reason, pause) == false) continue;
            if (rest.Leaving == false && rest.EndPose != null) _ = EndInterruptedPoseAsync(rest.EndPose);
        }

        static async Task EndInterruptedPoseAsync(Func<Task> end)
        {
            try { await end(); }
            catch (Exception error) { AlifeLog.LogError(error); }
        }
    }

    internal async Task AdvanceRestAsync(int seconds)
    {
        Interlocked.Add(ref lastRest, seconds);
        Rest[] occupants;
        lock (active) occupants = active.Values.OfType<Rest>().ToArray();
        foreach (Rest rest in occupants) await AdvanceRestAsync(rest, seconds);
    }

    async Task AdvanceRestAsync(Rest rest, int seconds, bool assist = false)
    {
        string actor = rest.Actor;
        FurnitureActivity activity = rest.Activity;
        bool fishing = activity == InteractionRules.Fishing;
        if (fishing || rest.Elapsed + seconds >= rest.Seconds)
        {
            await platform.LocateAsync(actor);
            CheckRest();
        }
        lock (active)
        {
            if (rest.Leaving || IsCurrent(rest) == false) return;
            int elapsed = rest.Elapsed + seconds;
            if (assist || fishing) elapsed = Math.Min(elapsed, rest.Seconds);
            bool due = elapsed >= rest.Seconds;
            if (fishing == false)
            {
                if (rest.Chat != null)
                {
                    LifeSimulationService role = rest.Chat.Container.Instances.OfType<LifeSimulationService>().Single();
                    platform.SettleRest(actor, rest.Target, activity, elapsed, rest.CheckedAt, role.Configuration);
                }
                else if (due) platform.ChangeNeeds(actor, activity.GainFor(elapsed, platform.GetCharacter(actor).Needs));
            }
            if (due == false || activity.IsTimed == false)
            {
                bool checkpoint = fishing && rest.Elapsed / 30 != elapsed / 30;
                rest.Elapsed = elapsed % rest.Seconds;
                if (rest.FromAi && (assist || checkpoint)) SaveProgress(rest);
                if (assist) platform.RefreshDescriptions();
                return;
            }
            rest.Leaving = true;
            if (fishing)
            {
                try
                {
                    CompleteFishing(actor, rest.Target, rest.CostTo(elapsed));
                    if (rest.FromAi) platform.SaveActivity(actor, null);
                    rest.Elapsed = 0;
                }
                catch (InvalidOperationException error)
                {
                    rest.Leaving = false;
                    Interrupt(actor, rest, error.Message);
                }
            }
        }
        await FinishRestAsync(actor, rest);
        if (fishing) return;
        if (rest.FromAi && rest.EndPose == null) await platform.PlayMotionAsync(actor, "起身", "站起", "stand");
        ActivityCompleted?.Invoke(actor, $"{activity.Action}已结束，当前清洁 {platform.GetCharacter(actor).Needs.Cleanliness}/100。");
    }
}
