using System;
using System.Collections.Generic;
using Alife.Foundation;
using Alife.Function.Auditory;

namespace Alife.Function.GameCompanion;

/// <summary>
/// 陪玩内部音频分发服务：把所有采样器接到共享声音采集器的系统声音事件上。
/// 通过引用计数管理事件订阅的生命周期。
/// </summary>
public sealed class AudioService : IDisposable
{
    /// <summary>获取共享音频服务（引用计数 +1）。</summary>
    public static AudioService Acquire()
    {
        lock (Gate)
        {
            instance ??= new AudioService();
            refCount++;
            return instance;
        }
    }

    /// <summary>释放引用（引用计数 -1）。归零时停止订阅。</summary>
    public void Release()
    {
        lock (Gate)
        {
            refCount--;
            if (refCount <= 0)
            {
                Stop();
                refCount = 0;
            }
        }
    }

    /// <summary>订阅音频数据。首次订阅时订阅声音采集器。</summary>
    public void AddListener(Action<float[], int> callback)
    {
        lock (Gate)
        {
            listeners.Add(callback);
            if (listeners.Count == 1)
                Start();
        }
    }

    /// <summary>取消订阅。无订阅者时取消声音采集器订阅。</summary>
    public void RemoveListener(Action<float[], int> callback)
    {
        lock (Gate)
        {
            listeners.Remove(callback);
            if (listeners.Count == 0)
                Stop();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Stop();
    }

    static AudioService? instance;
    static int refCount;
    static readonly object Gate = new();

    readonly List<Action<float[], int>> listeners = new();
    bool disposed;

    AudioService()
    {
    }

    void Start()
    {
        try
        {
            AlifeLog.LogInformation("[Companion] AudioService.Start: 订阅系统声音");
            AudioRecording.SystemAudioAvailable += OnWaveformReady;
            AlifeLog.LogInformation("[Companion] AudioService.Start: 已订阅声音采集器");
        }
        catch (Exception ex)
        {
            AlifeLog.LogError(ex);
        }
    }

    void Stop()
    {
        try
        {
            AudioRecording.SystemAudioAvailable -= OnWaveformReady;
        }
        catch (Exception ex)
        {
            AlifeLog.LogError(ex);
        }
    }

    void OnWaveformReady(float[] samples, int count)
    {
        Action<float[], int>[] snapshot;
        lock (Gate)
        {
            if (listeners.Count == 0) return;
            snapshot = listeners.ToArray();
        }
        foreach (Action<float[], int> listener in snapshot)
        {
            try
            {
                listener(samples, count);
            }
            catch (Exception ex)
            {
                AlifeLog.LogError(ex);
            }
        }
    }
}
