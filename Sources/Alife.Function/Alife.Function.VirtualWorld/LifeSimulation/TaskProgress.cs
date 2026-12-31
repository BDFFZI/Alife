using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record WorldTask(string Id, string Label, long At);

internal abstract record ActivityRule(string Action, int Seconds, bool IsTimed, string? RequiredTool = null,
    int EnergyCost = 0, bool AdvancesOffline = true)
{
    internal int EnergyAt(int elapsed) => elapsed * EnergyCost / Seconds;
}

internal sealed record TaskProgress(int Remaining, int Total, string Ticket, string Icon, [property: JsonIgnore] WorldTask Schedule)
{
    internal int Percent => (Total - Remaining) * 100 / Total;
}

internal sealed partial class SimulationWorld
{
    internal List<WorldTask> GetSceneTasks(IReadOnlyList<WorldDrop> drops)
    {
        List<WorldTask> tasks = [];
        if (Desktop?.Ready != true) return tasks;
        foreach (WorldDrop drop in drops)
        {
            if (drop.Quantity != 1) continue;
            ActivityRule? rule = activities.GetValueOrDefault(drop.Name);
            bool production = drop.Data.Length != 0 && (InteractionRules.Recipes.Contains(drop.Name) || rule == InteractionRules.Fishing);
            TaskProgress? progress = production || rule is WorkSite ? Status(drop, drops).Progress : null;
            progress ??= RestAt(drop)?.Progress;
            if (progress != null) tasks.Add(progress.Schedule);
        }
        tasks.Sort((first, second) => first.At.CompareTo(second.At));
        return tasks;
    }

    // 角色只能占用一个目标。家具和作业共享占用、计时展示和存档，具体收益由各活动结算。
    abstract record RoleActivity(string Actor, WorldDrop Target, ActivityRule Rule, bool FromAi)
    {
        public string? Ticket { get; } = FromAi && Rule.IsTimed ? Guid.NewGuid().ToString("N") : null;
        public int Seconds => Rule.Seconds;
        public string Label => this is Work ? Rule.Action + Target.Name : Target.Name + Rule.Action;
        public int Elapsed { get; set; }
        public virtual int CurrentSeconds => Elapsed;
        public int Remaining => Math.Max(0, Seconds - CurrentSeconds);
        public long CheckedAt => Rule.AdvancesOffline ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() : 0;
        public int CostTo(int elapsed) => Rule.EnergyAt(elapsed) - Rule.EnergyAt(Elapsed);
        public abstract Task AssistAsync(SimulationWorld world);
    }

    readonly Dictionary<string, ActivityRule> activities = new();
    readonly Dictionary<string, RoleActivity> active = new();

    RoleActivity? ActivityAt(WorldDrop drop)
    {
        foreach (RoleActivity activity in active.Values)
            if (activity.Target.Id == drop.Id) return activity;
        return null;
    }
    bool IsCurrent(RoleActivity activity) => ReferenceEquals(active.GetValueOrDefault(activity.Actor), activity);

    TaskProgress? ProgressOf(RoleActivity activity)
    {
        if (activity.Ticket == null || activity is Rest { Leaving: true }) return null;
        int remaining = activity.Remaining;
        long now = activity is Rest ? Volatile.Read(ref lastRest) : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return Progress(activity.Target, activity.Label, activity.Rule.RequiredTool, activity.Ticket, remaining, activity.Seconds, now);
    }

    TaskProgress Progress(WorldDrop target, string label, string? tool, string ticket, int remaining, int total, long now) =>
        new(remaining, total, ticket, ItemIcon(tool ?? target.Name), new(target.Id, label, now + remaining));

    void SaveProgress(RoleActivity activity) =>
        platform.SaveActivity(activity.Actor, new(activity.Target, activity.Elapsed, activity.CheckedAt));

    sealed record PausedActivity(string Id, string Name, int Elapsed);
    const string PausedPath = "LifeSimulation/PausedActivities";
    readonly Dictionary<string, PausedActivity> paused;

    string? InterruptionReason(string actor, WorldDrop target, WorldDrop? current, bool matches, string? tool)
    {
        if (current == null) return $"{target.Name}已被收起";
        if (current.WorldId != target.WorldId || current.X != target.X || current.Y != target.Y)
            return $"{target.Name}已被移动";
        if (matches == false) return $"{target.Name}已变化";
        if (tool != null && platform.GetCharacter(actor).StackCount(tool) == 0) return $"缺少{tool}";
        return platform.IsNear(actor, target.WorldId, target.X, target.Y) ? null : $"你已离开{target.Name}";
    }

    // 已下饵的钓线留在各自钓点，不能被同一角色的其他作业覆盖。
    string PauseKey(string actor, WorldDrop drop) =>
        activities.GetValueOrDefault(drop.Name) == InteractionRules.Fishing ? drop.Id : actor;

    void Pause(string actor, WorldDrop drop, int elapsed)
    {
        if (elapsed <= 0) return;
        lock (paused)
        {
            paused[PauseKey(actor, drop)] = new(drop.Id, drop.Name, elapsed);
            storage.SetObject(PausedPath, paused);
        }
    }

    int Resume(string actor, WorldDrop drop)
    {
        lock (paused)
        {
            string key = PauseKey(actor, drop);
            if (paused.TryGetValue(key, out PausedActivity? task) == false ||
                task.Id != drop.Id || task.Name != drop.Name)
                return key == actor ? 0 : InteractionRules.Fishing.Seconds - JsonSerializer.Deserialize<Production>(drop.Data)!.RemainingSeconds;
            paused.Remove(key);
            storage.SetObject(PausedPath, paused);
            return task.Elapsed;
        }
    }

    internal async Task SuspendAsync(string actor)
    {
        Rest? rest;
        lock (active)
        {
            if (active.GetValueOrDefault(actor) is not RoleActivity activity || activity is Rest { Leaving: true }) return;
            rest = activity as Rest;
            if (rest is { FromAi: false }) Pause(actor, activity.Target, activity.Elapsed);
            else if (IsEnabled(actor)) SaveProgress(activity);
            else platform.SaveActivity(actor, null);
            active.Remove(actor);
        }
        if (rest?.EndPose != null) await rest.EndPose();
        platform.RefreshDescriptions();
    }

    internal async Task AssistAsync(WorldDrop drop, string ticket)
    {
        if (drop.Quantity != 1 || drop.WorldId != platform.Scene) return;
        RoleActivity? activity;
        lock (active) activity = ActivityAt(drop);
        if (activity != null)
        {
            if (activity.Ticket == ticket) await activity.AssistAsync(this);
            return;
        }
        IReadOnlyList<WorldDrop> drops = platform.Drops;
        TaskProgress? task = Status(drop, drops).Progress;
        if (task?.Ticket == ticket) items[drop.Name].Advance!.Invoke(drop, drops, AssistSeconds(task.Total));
    }

    static int AssistSeconds(int total) => total / 5;
}
