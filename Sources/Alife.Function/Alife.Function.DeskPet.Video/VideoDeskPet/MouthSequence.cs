using System;
using System.Collections.Concurrent;

namespace Alife.Function.DeskPet;

internal sealed class MouthSequence
{
    public void Enqueue(float[] pcm) => pending.Enqueue(pcm);

    public bool TryUpdate(out int level)
    {
        int previous = current;
        while (pending.TryDequeue(out float[]? pcm))
            current = Advance(pcm);
        level = current;
        return current != previous;
    }

    readonly ConcurrentQueue<float[]> pending = new();
    double reference, strength;
    int current;

    int Advance(float[] pcm)
    {
        if (pcm.Length == 0)
        {
            reference = strength = 0;
            return 0;
        }

        // AudioPlaying 已按播放进度每秒发八块。跨块保留响度参考和开合幅度，不再按整句预读。
        double energy = 0;
        foreach (float sample in pcm) energy += sample * sample;
        double volume = Math.Sqrt(energy / pcm.Length);
        reference = Math.Max(.09, Math.Max(volume, reference * .9));
        if (volume < .023)
        {
            strength = 0;
            return 0;
        }
        strength = .6 * (volume / reference) + .4 * strength;
        return strength switch
        {
            < .35 => 1,
            < .62 => 2,
            < .92 => 3,
            _ => 4
        };
    }
}
