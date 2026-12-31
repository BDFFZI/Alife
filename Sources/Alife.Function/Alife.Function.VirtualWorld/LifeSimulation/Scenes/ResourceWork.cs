using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    sealed record WorkSite(string Action, string Tool, int Seconds, OnSiteMotion Motion, string Sound,
        Func<WorldDrop, int> InitialSeconds, Func<string, WorldDrop, int, string> Finish)
        : ActivityRule(Action, Seconds, true, Tool, Seconds / 60, AdvancesOffline: false);

    sealed record Work(string Actor, WorldDrop Target, WorkSite Site)
        : RoleActivity(Actor, Target, Site, true)
    {
        public long Started { get; set; }
        public override int CurrentSeconds => Math.Max(Elapsed, ElapsedAt(Environment.TickCount64));
        public int ElapsedAt(long now) => (int)((now - Started) / 1000);
        public override Task AssistAsync(SimulationWorld world) => world.AdvanceWorkAsync(this, Environment.TickCount64, true);

        public static bool Matches(WorldDrop target, WorldDrop drop) => drop.Id == target.Id && drop.Name == target.Name &&
            drop.WorldId == target.WorldId && drop.X == target.X && drop.Y == target.Y && drop.Quantity == target.Quantity;
    }

    internal OnSiteMotion? WorkMotion(string name, string tool)
    {
        if (tool == Shovel && (name == "树桩" || nodes.GetValueOrDefault(name)?.Tool == Shovel))
            return new(nameof(LifeSimulationService.Dig), .7f);
        return activities.GetValueOrDefault(name) is WorkSite site && site.Tool == tool ? site.Motion : null;
    }

    void RegisterWork(string name, WorkSite site, Func<string, WorldDrop, string?, string> interact,
        Func<WorldDrop, EntityProfile?, string> describe)
    {
        activities.Add(name, site);
        RegisterInteraction(name, "资源作业", (actor, drop, item) => {
            lock (active)
            {
                if (ActivityAt(drop) != null) throw new InvalidOperationException("正在作业，来回划动可助力。");
                return Task.FromResult(interact(actor, drop, item));
            }
        }, (drop, _, profile) => {
            lock (active)
            {
                if (ActivityAt(drop) is Work job && Work.Matches(job.Target, drop))
                {
                    TaskProgress progress = ProgressOf(job)!;
                    profile?.Details.Add(new("作业", $"{job.Actor} · {site.Action}"));
                    return new($"{job.Actor}正在{site.Action} · {progress.Percent}% · 还需{Duration(progress.Remaining)}", Progress: progress);
                }
            }
            if (profile?.PlayerActions != null)
            {
                profile.Details.Add(new("用时", Duration(site.Seconds)));
                profile.Details.Add(new("消耗", $"精力 −{site.EnergyCost}"));
                lock (paused)
                    foreach ((string actor, PausedActivity task) in paused)
                        if (task.Id == drop.Id && task.Name == name)
                            profile.Details.Add(new("已暂停", $"{actor} · {task.Elapsed * 100 / site.Seconds}%"));
            }
            return new(describe(drop, profile));
        });
    }

    internal void CheckWork(string actor, WorldDrop drop)
    {
        lock (active)
        {
            if (active.GetValueOrDefault(actor) is Work) throw new InvalidOperationException("正在作业，请等完成。");
            if (ActivityAt(drop) != null) throw new InvalidOperationException("已有角色在此作业。");
            InteractionRules.RequireHeavyWork(platform.GetCharacter(actor).Needs);
        }
    }

    internal void StartWork(ChatActivity chat, WorldDrop drop, int? restored = null)
    {
        string actor = chat.Character.Name;
        WorkSite site = (WorkSite)activities[drop.Name];
        Work job = new(actor, drop, site);
        lock (active)
        {
            CheckWork(actor, drop);
            if (active.ContainsKey(actor)) throw new InvalidOperationException("角色仍在使用家具。");
            if (platform.Drops.Contains(drop) == false) throw new InvalidOperationException("目标已变化。");
            if (platform.IsNear(actor, drop.WorldId, drop.X, drop.Y) == false || platform.GetCharacter(actor).StackCount(site.Tool) == 0)
                throw new InvalidOperationException("角色已离开或缺少工具。");
            job.Elapsed = Math.Max(site.InitialSeconds(drop), restored ?? Resume(actor, drop));
            job.Started = Environment.TickCount64 - job.Elapsed * 1000L;
            active.Add(actor, job);
            SaveProgress(job);
        }
        Play(drop, "mine", sound: site.Sound);
        platform.RefreshDescriptions();
        _ = RepeatMotionAsync(chat, drop, site.Motion, Active, () => StopWork(job, "动作被打断。"));

        bool Active()
        {
            lock (active) return IsCurrent(job) && platform.Drops.Any(d => Work.Matches(drop, d))
                && platform.GetCharacter(actor).StackCount(site.Tool) > 0;
        }
    }

    internal void StopWork(string actor)
    {
        Work? job;
        lock (active) job = active.GetValueOrDefault(actor) as Work;
        if (job != null) StopWork(job);
    }

    void StopWork(Work job, string? reason = null)
    {
        lock (active)
        {
            if (IsCurrent(job) == false) return;
            Pause(job.Actor, job.Target, job.Elapsed);
            active.Remove(job.Actor);
            platform.SaveActivity(job.Actor, null);
        }
        platform.RefreshDescriptions();
        if (reason != null && Ready && IsEnabled(job.Actor))
            ActivityCompleted?.Invoke(job.Actor, $"{job.Target.Name}作业中断，{reason}");
    }

    internal async Task AdvanceWorkAsync(long now)
    {
        Work[] jobs;
        lock (active) jobs = active.Values.OfType<Work>().ToArray();
        foreach (Work job in jobs) await AdvanceWorkAsync(job, now, false);
    }

    async Task AdvanceWorkAsync(Work job, long now, bool assist)
    {
        string actor = job.Actor;
        if (IsEnabled(actor) == false)
        {
            StopWork(job);
            return;
        }
        string? message = null;
        try
        {
            await platform.LocateAsync(actor);
            lock (active)
            {
                if (IsCurrent(job) == false) return;
                WorldDrop? drop = platform.Drops.FirstOrDefault(d => d.Id == job.Target.Id);
                string? reason = InterruptionReason(actor, job.Target, drop, drop != null && Work.Matches(job.Target, drop), job.Site.Tool);
                if (reason != null) throw new InvalidOperationException($"{reason}。");
                WorldNeeds needs = platform.GetCharacter(actor).Needs;
                InteractionRules.RequireHeavyWork(needs);
                if (assist) job.Started -= AssistSeconds(job.Seconds) * 1000L;
                int affordable = (job.Rule.EnergyAt(job.Elapsed) + needs.Energy) * job.Seconds / job.Rule.EnergyCost;
                int elapsed = Math.Clamp(job.ElapsedAt(now), job.Elapsed, Math.Min(job.Seconds, affordable));
                int cost = job.CostTo(elapsed);
                if (elapsed == job.Seconds)
                {
                    message = job.Site.Finish(actor, drop!, cost);
                    active.Remove(actor);
                    platform.SaveActivity(actor, null);
                }
                else
                {
                    if (assist || cost > 0 || elapsed / 30 != job.Elapsed / 30)
                        platform.SaveActivity(actor, new(job.Target, elapsed), energy: cost);
                    job.Elapsed = elapsed;
                    if (cost == needs.Energy) throw new InvalidOperationException("精力不足，请先休息。");
                }
            }
        }
        catch (InvalidOperationException error)
        {
            StopWork(job, error.Message);
            return;
        }
        if (assist || message != null) platform.RefreshDescriptions();
        if (message != null) ActivityCompleted?.Invoke(actor, message);
    }
}
