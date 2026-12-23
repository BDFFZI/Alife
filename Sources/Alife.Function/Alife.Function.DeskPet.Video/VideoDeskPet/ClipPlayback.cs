using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace Alife.Function.DeskPet;

// 由 VideoDeskPet 的 gate 保护。点播逐个完成，自动反馈只保留最后一次。
internal sealed class ClipPlayback
{
    public string? Clip { get; private set; }
    public int Revision { get; private set; }

    public Task PlayMotion(string name)
    {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (motions.Count == 0)
        {
            pendingFunction = null;
            // 函数反馈可以让位，正在播放的交互要等到片尾。
            if (Clip is null || Clip.StartsWith('@')) Select(name);
        }
        motions.Enqueue((name, done));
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

        bool wasMotion = motions.TryPeek(out (string Name, TaskCompletionSource Done) motion) && motion.Name == name;
        if (wasMotion)
        {
            motions.Dequeue();
            if (failed) motion.Done.SetException(new InvalidDataException($"桌宠动作“{name}”播放失败。"));
            else motion.Done.SetResult();
        }
        if (motions.TryPeek(out (string Name, TaskCompletionSource Done) next))
            Select(next.Name);
        else
        {
            Select(pendingFunction);
            pendingFunction = null;
        }
        return wasMotion;
    }

    public void CancelMotions()
    {
        if (motions.TryPeek(out (string Name, TaskCompletionSource Done) first) && Clip == first.Name)
        {
            pendingFunction = null;
            Select(null);
        }
        ReleaseMotions();
    }

    public void Interrupt(string? replacement = null)
    {
        ReleaseMotions();
        pendingFunction = null;
        Select(replacement);
    }

    readonly Queue<(string Name, TaskCompletionSource Done)> motions = new();
    string? pendingFunction;

    void ReleaseMotions()
    {
        while (motions.TryDequeue(out (string Name, TaskCompletionSource Done) motion))
            motion.Done.SetResult();
    }

    void Select(string? clip)
    {
        Clip = clip;
        Revision++;
    }
}
