using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.FunctionCaller;

namespace Alife.Function.DeskPet;

public sealed partial class VideoDeskPet
{
    sealed record Performance(string Name, VideoDeskPet[] Cast, int[] Slots)
    {
        public string Option => Name + "（" + string.Join("、", Cast.Select(actor => actor.Character.Name)) + "）";
    }

    sealed class Part(string key, VideoDeskPetPack.Slot slot)
    {
        public readonly string Key = key;
        public readonly VideoDeskPetPack.Slot Slot = slot;
        public readonly TaskCompletionSource<double> Duration = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Ended;
    }

    sealed class Invitation(Performance show, VideoDeskPet host)
    {
        public readonly int Id = Interlocked.Increment(ref nextId);
        public readonly Performance Show = show;
        public readonly Dictionary<VideoDeskPet, Part> Parts = show.Cast.Select((actor, i) =>
            (actor, number: show.Slots[i])).ToDictionary(item => item.actor, item =>
                new Part($"/{show.Name}/{item.number}", item.actor.pack!.Performances[show.Name].Slots[item.number]));
        public readonly HashSet<VideoDeskPet> Waiting = new(show.Cast.Where(actor => actor != host));
        public readonly TaskCompletionSource<string?> Decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public long StartAt;
    }

    static readonly Lock StageGate = new();
    static readonly HashSet<VideoDeskPet> Actors = [];
    static int nextId = Random.Shared.Next(1000, 9000);
    volatile Invitation? invitation;

    internal bool HasPerformances => pack!.Performances.Count != 0;

    internal string[] PerformanceOptions()
    {
        lock (StageGate) return Performances().Select(show => show.Option).ToArray();
    }

    IEnumerable<Performance> Performances()
    {
        if (Actors.Contains(this) == false) yield break;
        foreach ((string name, VideoDeskPetPack.Performance script) in pack!.Performances)
        {
            VideoDeskPet[] others = Actors.Where(actor => actor != this &&
                actor.pack!.Performances.TryGetValue(name, out VideoDeskPetPack.Performance? other) &&
                other.Count == script.Count).OrderBy(actor => actor.Character.Name, StringComparer.Ordinal).ToArray();
            if (others.Length < script.Count - 1) continue;
            VideoDeskPet[] cast = new VideoDeskPet[script.Count];
            cast[0] = this;
            foreach (Performance show in Choose(1, 0)) yield return show;

            IEnumerable<Performance> Choose(int index, int start)
            {
                if (index == cast.Length)
                {
                    VideoDeskPet[] members = cast.OrderBy(actor => actor.Character.Name, StringComparer.Ordinal).ToArray();
                    Vector2[] centers = members.Select(actor => actor.Feet()).ToArray();
                    float scale = members.Average(actor => (float)actor.dimensions.Height / actor.pack!.Size.Height);
                    int[]? slots = AssignSlots(members.Select(actor => actor.pack!.Performances[name]).ToArray(), centers, scale);
                    if (slots != null) yield return new(name, members, slots);
                    yield break;
                }
                for (int i = start; i <= others.Length - (cast.Length - index); i++)
                {
                    cast[index] = others[i];
                    foreach (Performance show in Choose(index + 1, i + 1)) yield return show;
                }
            }
        }
    }

    Vector2 Feet()
    {
        lock (gate) return physics!.Position + new Vector2(dimensions.Width / 2f, dimensions.Height);
    }

    internal static int[]? AssignSlots(VideoDeskPetPack.Performance[] scripts, Vector2[] centers, float scale)
    {
        int count = scripts.Length;
        Dictionary<int, Vector2> offsets = new();
        foreach (VideoDeskPetPack.Performance script in scripts)
        {
            if (script.Count != count) return null;
            foreach ((int number, VideoDeskPetPack.Slot slot) in script.Slots)
            {
                Vector2 offset = new(slot.X, slot.Y);
                if (offsets.TryAdd(number, offset) == false && offsets[number] != offset) return null;
            }
        }
        if (offsets.Count != count) return null;
        Vector2 origin = (centers.Aggregate(Vector2.Add) - offsets.Values.Aggregate(Vector2.Add) * scale) / count;
        int[] chosen = new int[count];
        bool[] used = new bool[count + 1];
        int[]? best = null;
        float shortest = float.PositiveInfinity;
        Search(0, 0);
        return best;

        void Search(int index, float distance)
        {
            if (distance >= shortest) return;
            if (index == count)
            {
                shortest = distance;
                best = [.. chosen];
                return;
            }
            foreach (int number in scripts[index].Slots.Keys)
            {
                if (used[number]) continue;
                chosen[index] = number;
                used[number] = true;
                Search(index + 1, distance + Vector2.Distance(centers[index], origin + offsets[number] * scale));
                used[number] = false;
            }
        }
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查询已激活搭档和共同支持的合演，返回可邀请的完整选项。")]
    Task ListPerformances()
    {
        string[] options = PerformanceOptions();
        interactor.Poke(options.Length == 0 ? "没有已激活且支持合演的搭档。" : "合演选项：" + string.Join("、", options));
        return Task.CompletedTask;
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用 ListPerformances 返回的完整选项发出一次邀请。系统自动通知搭档、走位、播放并回传最终结果，无需私聊确认。")]
    async Task InvitePerformance(string option, CancellationToken cancellationToken)
    {
        string result = await RequestPerformance(option, cancellationToken);
        interactor.Poke(result);
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("仅收到合演邀请时，按自己的意愿答复该编号，accept 为 true 同意或 false 拒绝。")]
    async Task ReplyPerformance(int id, bool accept)
    {
        Task<string> result;
        lock (StageGate)
        {
            if (invitation is not { } request || request.Id != id || request.Waiting.Remove(this) == false)
                return;
            if (accept == false)
            {
                request.Decision.TrySetResult($"{Character.Name} 婉拒了合演，未播放。");
                return;
            }
            if (request.Waiting.Count == 0) request.Decision.TrySetResult(null);
            result = request.Finished.Task;
        }
        interactor.Poke(await result);
    }

    internal async Task<string> RequestPerformance(string option, CancellationToken cancellationToken = default)
    {
        Invitation request;
        lock (StageGate)
        {
            Performance[] matches = Performances().Where(show => show.Option == option.Trim()).ToArray();
            if (matches.Length != 1) return "搭档或合演不匹配，请重新查询。";
            Performance show = matches[0];
            if (show.Cast.Any(actor => actor.invitation != null || actor.Available() == false))
                return "有角色正在互动或合演，请稍后再邀请。";
            request = new(show, this);
            foreach (VideoDeskPet actor in show.Cast) actor.invitation = request;
        }

        string result = "合演异常中断。";
        try
        {
            result = await Perform(request, cancellationToken);
            return result;
        }
        finally
        {
            lock (StageGate)
            {
                foreach (VideoDeskPet actor in request.Show.Cast)
                {
                    lock (actor.gate)
                    {
                        if (actor.playback.Clip == request.Parts[actor].Key)
                            actor.playback.Finish(actor.playback.Revision, request.Parts[actor].Key, false);
                        actor.EndMove();
                        actor.invitation = null;
                    }
                }
                request.Finished.SetResult(result);
            }
        }
    }

    async Task<string> Perform(Invitation request, CancellationToken cancellationToken)
    {
        Performance performance = request.Show;
        using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(
            [cancellationToken, .. performance.Cast.Select(actor => actor.DestroyCancellationToken)]);
        CancellationToken token = session.Token;
        try
        {
            foreach ((VideoDeskPet actor, Part part) in request.Parts)
                await actor.Send(new { type = "check", request.Id, video = actor.pack!.Animations[part.Key].VideoUri });
            double[] durations = await Task.WhenAll(request.Parts.Values.Select(part => part.Duration.Task))
                .WaitAsync(TimeSpan.FromSeconds(7), token);
            if (durations.Min() <= 0) return "合演视频不可用，请检查尺寸、时长和编码。";
            if (durations.Max() - durations.Min() > .05) return "各站位视频时长不一致，合演已取消。";
            foreach (VideoDeskPet actor in performance.Cast)
            {
                if (actor == this) continue;
                actor.ReceiveInvitation($"{Character.Name} 邀请你参加合演「{performance.Option}」。请在 30 秒内自行决定，用 <ReplyPerformance id=\"{request.Id}\" accept=\"true\"/> 同意，或将 accept 改为 false 拒绝。答复一次即可。全员同意后会自动走位和播放，请以系统回传的合演结果为准。");
            }
            string? refusal = await request.Decision.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            if (refusal != null) return refusal;
            if (performance.Cast.Any(actor => actor.Available() == false)) return "角色正在互动，合演已取消。";

            Vector2[]? targets = PlanPositions(request);
            if (targets is null) return "当前桌面没有足够的合演空间。";
            Task[] walks = performance.Cast.Select((actor, slot) => actor.WalkTo(targets[slot])).ToArray();
            await Task.WhenAll(walks).WaitAsync(token);
            for (int i = 0; i < targets.Length; i++)
                if (performance.Cast[i].Available(targets[i]) == false) return "有角色未到位，合演已取消。";

            request.StartAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 200;
            List<Task> playing = [];
            foreach ((VideoDeskPet actor, Part part) in request.Parts)
            {
                lock (actor.gate)
                {
                    if (actor.Available() == false) return "角色正在互动，合演已取消。";
                    playing.Add(actor.playback.PlayMotion(part.Key));
                }
            }
            await Task.WhenAll(playing).WaitAsync(TimeSpan.FromSeconds(20), token);
            return request.Parts.Values.All(part => part.Ended)
                ? $"合演成功「{performance.Option}」。全员已同意并到位，桌面动画已完整播放（{durations.Max():F1} 秒）。无需再等候、重复邀请或私聊确认。"
                : $"合演「{performance.Option}」中途被打断，未播完。";
        }
        catch (TimeoutException) { return "合演等待超时，已取消。"; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return "合演已取消。"; }
        catch (InvalidDataException e) { return e.Message; }
    }

    void ReceiveInvitation(string message) => interactor.Chat(message);

    bool Available(Vector2? target = null)
    {
        lock (gate) return loop is { IsCompleted: false } && physics!.IsResting && composerOpen == false &&
            moving is null && playback.Clip is null && (target == null || Vector2.DistanceSquared(physics.Position, target.Value) < 1);
    }

    Vector2[]? PlanPositions(Invitation request)
    {
        VideoDeskPet[] cast = request.Show.Cast;
        float scale = cast.Average(actor => (float)actor.dimensions.Height / actor.pack!.Size.Height);
        Vector2 lower = new(float.NegativeInfinity), upper = new(float.PositiveInfinity);
        Vector2 origin = Vector2.Zero;
        Vector2[] targets = new Vector2[cast.Length];
        for (int i = 0; i < cast.Length; i++)
        {
            VideoDeskPet actor = cast[i];
            VideoDeskPetPack.Slot slot = request.Parts[actor].Slot;
            Vector2 offset = new Vector2(slot.X, slot.Y) * scale;
            origin += actor.Feet() - offset;
            targets[i] = offset - new Vector2(actor.dimensions.Width / 2f, actor.dimensions.Height);
            RectangleF area = actor.GetArea();
            lower = Vector2.Max(lower, new Vector2(area.Left, area.Top) - targets[i]);
            upper = Vector2.Min(upper, new Vector2(area.Right - actor.dimensions.Width, area.Bottom - actor.dimensions.Height) - targets[i]);
        }
        if (lower.X > upper.X || lower.Y > upper.Y) return null;
        origin = Vector2.Clamp(origin / cast.Length, lower, upper);
        for (int i = 0; i < targets.Length; i++) targets[i] += origin;
        return targets;
    }

    Task WalkTo(Vector2 target)
    {
        lock (gate)
        {
            Vector2 start = physics!.Position;
            float distance = Vector2.Distance(start, target);
            if (distance < 1 || physics.IsResting == false) return Task.CompletedTask;
            TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            moving = new(start, target, System.Diagnostics.Stopwatch.GetTimestamp(), Math.Clamp(distance / (dimensions.Width * .9), .15, 5), done);
            return done.Task;
        }
    }
}

