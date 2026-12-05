#if !ANDROID
using System;
using System.Collections.Generic;
using Alife.Function.AIModelUtility;
using NAudio.Wave;

namespace Alife.Function.Speech;

public class SpeechSilenceTrimmer : ISampleProvider
{
    public WaveFormat WaveFormat { get; }
    readonly float[] samples;
    int position;

    public SpeechSilenceTrimmer(ISampleProvider source, float threshold = 0.01f)
    {
        WaveFormat = source.WaveFormat;
        var allSamples = new List<float>();
        float[] tempBuffer = new float[WaveFormat.SampleRate];
        int read;
        while ((read = source.Read(tempBuffer, 0, tempBuffer.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
                allSamples.Add(tempBuffer[i]);
        }

        int start = 0;
        while (start < allSamples.Count && Math.Abs(allSamples[start]) <= threshold)
            start++;

        int end = allSamples.Count - 1;
        while (end > start && Math.Abs(allSamples[end]) <= threshold)
            end--;

        if (start <= end)
        {
            int length = end - start + 1;
            samples = new float[length];
            allSamples.CopyTo(start, samples, 0, length);
        }
        else
        {
            samples = Array.Empty<float>();
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int available = samples.Length - position;
        int toCopy = Math.Min(available, count);
        if (toCopy > 0)
        {
            samples.AsSpan(position, toCopy).CopyTo(buffer.AsSpan(offset, toCopy));
            position += toCopy;
        }
        return toCopy;
    }

    /// <summary>把裁剪后的音频转换为 16kHz 单声道 PCM。</summary>
    public float[] GetMono16KPcm()
    {
        if (samples.Length == 0)
            return Array.Empty<float>();

        if (WaveFormat.SampleRate == 16000 && WaveFormat.Channels == 1)
            return samples;

        float[] output = new float[
            checked((int)Math.Ceiling(samples.Length * 16000.0 / (WaveFormat.SampleRate * WaveFormat.Channels))) + 2];
        StreamingResampler resampler = new(WaveFormat.SampleRate, WaveFormat.Channels);
        int count = resampler.Process(samples, samples.Length, output);
        Array.Resize(ref output, count);
        return output;
    }
}
#endif
