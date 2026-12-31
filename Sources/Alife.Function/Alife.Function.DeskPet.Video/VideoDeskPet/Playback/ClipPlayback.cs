using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Alife.Function.DeskPet;

// 由 VideoDeskPet 的 gate 保护。点播逐个完成，自动反馈只保留最后一次。
internal sealed class ClipPlayback
{
    public string? Clip { get; private set; }
    public int Revision { get; private set; }
    public bool? TargetMirror => motions.TryPeek(out Motion first) && Clip == first.Name ? first.Mirror : null;

    public Task PlayMotion(string name, bool? targetMirror = null)
    {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (motions.Count == 0)
        {
            pendingFunction = null;
            // 函数反馈可以让位，正在播放的交互要等到片尾。
            if (Clip is null || Clip.StartsWith('@')) Select(name);
        }
        motions.Enqueue(new(name, done, targetMirror));
        return done.Task;
    }

    public void PlayFunction(string key)
    {
        if (Clip is null) Select(key);
        else if (Clip != key) pendingFunction = key;
    }

    public bool Finish(int revision, string? name, bool failed)
    {
        if (revision != Revision || Clip != name) return false;

        bool wasMotion = motions.TryPeek(out Motion motion) && motion.Name == name;
        if (wasMotion)
        {
            motions.Dequeue();
            if (failed) motion.Done.SetException(new InvalidDataException($"桌宠动作“{name}”播放失败。"));
            else motion.Done.SetResult();
        }
        SelectNext();
        return wasMotion;
    }

    public void CancelMotions(Dictionary<string, string> options)
    {
        ReleaseMotions(options);
        if (Clip is not null && options.ContainsKey(Clip)) SelectNext();
    }

    public void Interrupt(string? replacement = null)
    {
        ReleaseMotions();
        pendingFunction = null;
        Select(replacement);
    }

    readonly record struct Motion(string Name, TaskCompletionSource Done, bool? Mirror);
    readonly Queue<Motion> motions = new();
    string? pendingFunction;

    void SelectNext()
    {
        if (motions.Count > 0) Select(motions.Peek().Name);
        else
        {
            Select(pendingFunction);
            pendingFunction = null;
        }
    }

    void ReleaseMotions(Dictionary<string, string>? options = null)
    {
        for (int remaining = motions.Count; remaining > 0; remaining--)
        {
            Motion motion = motions.Dequeue();
            if (options != null && options.ContainsKey(motion.Name) == false) motions.Enqueue(motion);
            else if (motion.Mirror.HasValue) motion.Done.SetCanceled();
            else motion.Done.SetResult();
        }
    }

    void Select(string? clip)
    {
        Clip = clip;
        Revision++;
    }
}
