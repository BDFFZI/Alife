using System;
using System.IO;
using System.Threading;
using Alife.Function.Auditory;
using SherpaOnnx;

namespace Alife.Function.AuditoryKeyword.Zipformer;

sealed class SherpaKeywordRecognizer : IAudioRecognizer, IDisposable
{
    public event Action<string>? Recognized;

    public SherpaKeywordRecognizer(KeywordSpotter spotter, string keywordsPath)
    {
        this.spotter = spotter;
        this.keywordsPath = keywordsPath;
        stream = spotter.CreateStream();
    }

    public void AcceptWaveform(float[] samples, int length)
    {
        length = Math.Min(length, samples.Length);
        if (length <= 0)
            return;

        lock (gate)
        {
            if (disposed)
                return;

            int offset = 0;
            while (offset < length)
            {
                int copy = Math.Min(chunk.Length - chunkLength, length - offset);
                Array.Copy(samples, offset, chunk, chunkLength, copy);
                chunkLength += copy;
                offset += copy;
                if (chunkLength < chunk.Length)
                    continue;

                ProcessChunk();
                chunkLength = 0;
            }
        }
    }

    public void Flush()
    {
        lock (gate)
        {
            if (disposed)
                return;
            chunkLength = 0;
            spotter.Reset(stream);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            stream.Dispose();
            spotter.Dispose();
        }

        try
        {
            File.Delete(keywordsPath);
        }
        catch
        {
            // 临时关键词文件删除失败不影响识别器释放。
        }
    }

    const int SampleRate = 16000;
    const int ChunkSampleCount = 1600;
    readonly float[] chunk = new float[ChunkSampleCount];
    readonly KeywordSpotter spotter;
    readonly OnlineStream stream;
    readonly string keywordsPath;
    readonly Lock gate = new();
    int chunkLength;
    bool disposed;

    void ProcessChunk()
    {
        stream.AcceptWaveform(SampleRate, chunk);
        while (spotter.IsReady(stream))
        {
            spotter.Decode(stream);
            KeywordResult result = spotter.GetResult(stream);
            if (string.IsNullOrEmpty(result.Keyword))
                continue;

            spotter.Reset(stream);
            Recognized?.Invoke(result.Keyword);
        }
    }
}
