using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.Speech;

static class SpeechSilenceTrimmer
{
    // 只裁整句首尾。跨块静音等到下一次发声再补回，避免保留模型借出的内存。
    public static async IAsyncEnumerable<ArraySegment<float>> TrimAsync(IAsyncEnumerable<ReadOnlyMemory<float>> source,
        int rate, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        const float Threshold = 0.01f;
        bool started = false;
        int silence = 0;
        // 固定为每秒八块，与视频桌宠帧率一致，同时限制设备与事件队列的预读量。
        float[] buffer = new float[rate / 8];
        int used = 0;
        await foreach (ReadOnlyMemory<float> block in source.WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int first = 0;
            if (started == false)
                while (first < block.Length && Math.Abs(block.Span[first]) <= Threshold) first++;
            int end = block.Length;
            while (end > first && Math.Abs(block.Span[end - 1]) <= Threshold) end--;

            while (first < end)
            {
                started = true;
                if (silence > 0)
                {
                    int count = Math.Min(buffer.Length - used, silence);
                    Array.Clear(buffer, used, count);
                    used += count;
                    silence -= count;
                }
                else
                {
                    int count = Math.Min(buffer.Length - used, end - first);
                    block.Span.Slice(first, count).CopyTo(buffer.AsSpan(used));
                    used += count;
                    first += count;
                }
                if (used == buffer.Length)
                {
                    yield return new ArraySegment<float>(buffer);
                    used = 0;
                }
            }
            silence += block.Length - end;
        }
        if (used > 0) yield return new ArraySegment<float>(buffer, 0, used);
    }
}
