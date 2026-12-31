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
using Microsoft.Extensions.Logging;

namespace Alife.Function.DeskPet;

public sealed partial class VideoDeskPet
{
    sealed record Performance(string Name, VideoDeskPet[] Cast)
    {
        public float Scale => Cast.Min(actor => (float)actor.layout.Dimensions.Height / actor.pack!.Size.Height);
        public Vector2[] Feet => Cast.Select(actor => actor.Feet).ToArray();
        public string Option => Name + "（" + string.Join("、", Cast.Select(actor => actor.Character.Name)) + "）";
    }

    sealed class Part(int number, string key, VideoDeskPetPack.Slot slot)
    {
        public readonly int Number = number;
        public readonly string Key = key;
        public readonly VideoDeskPetPack.Slot Slot = slot;
        public volatile bool Ended;
    }

    sealed class Invitation(Performance show, VideoDeskPet host)
    {
        public readonly int Id = Interlocked.Increment(ref nextId);
        public readonly Performance Show = show;
        public readonly HashSet<VideoDeskPet> Waiting = new(show.Cast.Where(actor => actor != host));
        public readonly TaskCompletionSource<string?> Decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile Dictionary<VideoDeskPet, Part>? Parts;
    }

    static readonly Lock StageGate = new();
    static readonly HashSet<VideoDeskPet> Actors = [];
    static int nextId = Random.Shared.Next(1000, 9000);
    volatile Invitation? invitation;
    StageClip? stageClip;

    Vector2 Feet
    {
        get { lock (gate) return layout.Physics.Position + layout.FootOffset; }
    }

    static (double Duration, int Width, int Height) CheckPerformance(VideoDeskPet actor, Part part)
    {
        using WebmClip clip = WebmClip.Open(actor.pack!.Animations[part.Key], null);
        clip.CheckAlpha();
        return (clip.Info.Duration.TotalSeconds, clip.Info.Width, clip.Info.Height);
    }

    void OnPerformanceEnded(int id)
    {
        if (invitation is { } show && show.Id == id && show.Parts?.TryGetValue(this, out Part? part) == true)
            part.Ended = true;
    }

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
                    yield return new(name, members);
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

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查询已激活搭档和共同支持的合演，返回可邀请的完整选项。")]
    Task ListPerformances()
    {
        string[] options = PerformanceOptions();
        interactor.Poke(options.Length == 0 ? "没有已激活且支持合演的搭档。" : "合演选项：" + string.Join("、", options));
        return Task.CompletedTask;
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用 ListPerformances 返回的完整选项只发出一次邀请并立即返回；后台等待答复、走位和播放，完成后另行通知结果，无需私聊确认。")]
    Task InvitePerformance(string option)
    {
        string? error = StartPerformance(option, out Invitation? request);
        interactor.Poke(error ?? $"已向{Partners(request!)}发出合演「{request!.Show.Name}」邀请，等待答复；合演结束后会另行通知结果。");
        return Task.CompletedTask;
    }

    [XmlFunction(FunctionMode.OneShot)]
    [Description("仅收到合演邀请时，按自己的意愿答复该编号并立即返回，accept 为 true 同意或 false 拒绝；最终结果由后台合演流程另行通知。")]
    Task ReplyPerformance(int id, bool accept)
    {
        lock (StageGate)
        {
            if (invitation is not { } request || request.Id != id || request.Waiting.Remove(this) == false)
                return Task.CompletedTask;
            if (accept == false)
                request.Decision.TrySetResult($"{Character.Name} 婉拒了合演，未播放。");
            else if (request.Waiting.Count == 0)
                request.Decision.TrySetResult(null);
        }
        return Task.CompletedTask;
    }

    internal async Task<string> RequestPerformance(string option)
    {
        string? error = StartPerformance(option, out Invitation? request);
        return error ?? await request!.Finished.Task;
    }

    string? StartPerformance(string option, out Invitation? request)
    {
        lock (StageGate)
        {
            Performance[] matches = Performances().Where(show => show.Option == option.Trim()).ToArray();
            if (matches.Length != 1)
            {
                request = null;
                return "搭档或合演不匹配，请重新查询。";
            }
            Performance show = matches[0];
            if (show.Cast.Any(actor => actor.invitation != null || actor.presentation?.Visible != true || actor.Available() == false))
            {
                request = null;
                return "有角色正在互动或合演，请稍后再邀请。";
            }
            request = new(show, this);
            foreach (VideoDeskPet actor in show.Cast) actor.invitation = request;
        }
        _ = RunPerformance(request);
        return null;
    }

    async Task RunPerformance(Invitation request)
    {
        string result = "合演异常中断。";
        try
        {
            result = await Perform(request);
        }
        catch (OperationCanceledException)
        {
            result = "合演已取消。";
        }
        catch (Exception e)
        {
            logger.LogError(e, "合演执行失败");
        }
        finally
        {
            lock (StageGate)
            {
                foreach (VideoDeskPet actor in request.Show.Cast)
                {
                    lock (actor.gate)
                    {
                        if (request.Parts?.TryGetValue(actor, out Part? part) == true && actor.playback.Clip == part.Key)
                            actor.playback.Finish(actor.playback.Revision, part.Key, false);
                        actor.movement.End();
                        actor.stageClip = null;
                        actor.invitation = null;
                    }
                }
                request.Finished.TrySetResult(result);
            }
        }
        foreach (VideoDeskPet actor in request.Show.Cast)
        {
            try { actor.NotifyPerformance(result); }
            catch (Exception e) { logger.LogWarning(e, "合演结果通知失败"); }
        }
    }

    void NotifyPerformance(string message) => interactor.Poke(message);

    string Partners(Invitation request) =>
        string.Join("、", request.Show.Cast.Where(actor => actor != this).Select(actor => actor.Character.Name));

    string? AssignParts(Invitation request)
    {
        Performance show = request.Show;
        VideoDeskPet[] cast = show.Cast;
        VideoDeskPetPack.Performance first = cast[0].pack!.Performances[show.Name];
        foreach (VideoDeskPet actor in cast.Skip(1))
        {
            VideoDeskPetPack.Performance script = actor.pack!.Performances[show.Name];
            for (int number = 1; number <= cast.Length; number++)
            {
                VideoDeskPetPack.Slot expected = first.Slots[number];
                VideoDeskPetPack.Slot actual = script.Slots[number];
                if (actual.X != expected.X || actual.Y != expected.Y)
                    return "角色包的合演站位坐标不一致，合演已取消。";
            }
        }

        Vector2[] anchors = new Vector2[cast.Length];
        for (int number = 1; number <= cast.Length; number++)
            anchors[number - 1] = new(first.Slots[number].X, first.Slots[number].Y);
        int[] assignment = StageLayout.AssignSlots(show.Feet, anchors, show.Scale);
        Dictionary<VideoDeskPet, Part> parts = new(cast.Length);
        for (int index = 0; index < cast.Length; index++)
        {
            VideoDeskPet actor = cast[index];
            int number = assignment[index];
            parts[actor] = new Part(number, $"/{show.Name}/{number}", actor.pack!.Performances[show.Name].Slots[number]);
        }
        request.Parts = parts;
        return null;
    }

    async Task<string> Perform(Invitation request)
    {
        Performance performance = request.Show;
        using CancellationTokenSource session = CancellationTokenSource.CreateLinkedTokenSource(
            performance.Cast.Select(actor => actor.DestroyCancellationToken).ToArray());
        CancellationToken token = session.Token;
        try
        {
            foreach (VideoDeskPet actor in performance.Cast)
            {
                if (actor == this) continue;
                actor.ReceiveInvitation($"{Character.Name} 邀请你参加合演「{performance.Option}」。请在 30 秒内自行决定，用 <ReplyPerformance id=\"{request.Id}\" accept=\"true\"/> 同意，或将 accept 改为 false 拒绝。答复一次即可。全员同意后会自动走位和播放，请以系统回传的合演结果为准。");
            }
            string? refusal = await request.Decision.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            if (refusal != null) return refusal;
            if (performance.Cast.Any(actor => actor.Available() == false)) return "角色正在互动，合演已取消。";

            string? assignmentError = AssignParts(request);
            if (assignmentError != null) return assignmentError;
            Dictionary<VideoDeskPet, Part> parts = request.Parts!;
            (double Duration, int Width, int Height)[] checks = await Task.WhenAll(parts.Select(pair =>
                Task.Run(() => CheckPerformance(pair.Key, pair.Value), token)));
            if (checks.Any(check => check.Width != checks[0].Width || check.Height != checks[0].Height))
                return "各站位视频尺寸不一致，合演已取消。";
            if (checks.Max(check => check.Duration) - checks.Min(check => check.Duration) > .05)
                return "各站位视频时长不一致，合演已取消。";
            int width = checks[0].Width, height = checks[0].Height;
            if (parts.Values.Any(part => part.Slot.X > width || part.Slot.Y > height))
                return "合演站位坐标超出视频画布，合演已取消。";

            VideoDeskPetPack.Slot[] slots = performance.Cast.Select(actor => parts[actor].Slot).ToArray();
            StageLayout? stage = StageLayout.Fit(new Size(width, height), performance.Scale, layout.GetArea(), performance.Feet, slots);
            if (stage is null) return "当前桌面没有足够的合演空间。";
            Vector2[] targets = performance.Cast.Select((actor, index) =>
                actor.layout.Physics.ClampPosition(stage.Targets[index] - actor.layout.FootOffset)).ToArray();
            Task[] walks = performance.Cast.Select((actor, index) => actor.WalkTo(targets[index])).ToArray();
            await Task.WhenAll(walks).WaitAsync(token);
            for (int i = 0; i < targets.Length; i++)
                if (performance.Cast[i].Available(targets[i]) == false) return "有角色未到位，合演已取消。";

            long startAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 200;
            List<Task> playing = [];
            foreach ((VideoDeskPet actor, Part part) in parts)
            {
                lock (actor.gate)
                {
                    if (actor.Available() == false) return "角色正在互动，合演已取消。";
                    actor.stageClip = new(part.Key, request.Id, startAt, part.Slot.Mirror, part.Number == 1,
                        width, height, stage.Origin, stage.Size);
                    playing.Add(actor.playback.PlayMotion(part.Key));
                }
            }
            await Task.WhenAll(playing).WaitAsync(TimeSpan.FromSeconds(20), token);
            return parts.Values.All(part => part.Ended)
                ? $"合演成功「{performance.Option}」。全员已同意并到位，桌面动画已完整播放（{checks.Max(check => check.Duration):F1} 秒）。无需再等候、重复邀请或私聊确认。"
                : $"合演「{performance.Option}」中途被打断，未播完。";
        }
        catch (TimeoutException) { return "合演等待超时，已取消。"; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return "合演已取消。"; }
        catch (InvalidDataException e) { return e.Message; }
    }

    void ReceiveInvitation(string message) => interactor.Chat(message);
}
