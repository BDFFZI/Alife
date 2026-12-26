using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;

namespace Alife.Function.Auditory;

enum RecordingSource
{
    System,
    Microphone
}

/// <summary>
/// 音频录制：进程内共享音频的采集入口，也是跨平台录音实现。
/// Windows 采集扬声器回环/麦克风，Android 采集系统音频/麦克风，统一输出 16kHz 单声道 float 波形。
/// 系统声音与麦克风分别按订阅者数量启停。
/// </summary>
public static partial class AudioRecording
{
    public static event Action<float[], int>? SystemAudioAvailable { add => SystemStream.Add(value); remove => SystemStream.Remove(value); }
    public static event Action<float[], int>? MicrophoneAudioAvailable { add => MicrophoneStream.Add(value); remove => MicrophoneStream.Remove(value); }

    public static Task EnsureSystemAudioAvailableAsync(CancellationToken cancellationToken = default)
        => SystemStream.EnsureAvailableAsync(cancellationToken);

    public static Task EnsureMicrophoneAvailableAsync(CancellationToken cancellationToken = default)
        => MicrophoneStream.EnsureAvailableAsync(cancellationToken);

    sealed partial class AudioStream
    {
        public AudioStream(RecordingSource source)
        {
            this.source = source;
            WaveformReady += Publish;
        }

        public void Add(Action<float[], int>? handler)
        {
            if (handler == null)
                return;

            lock (gate)
            {
                handlers += handler;
                if (++subscriberCount == 1 || pendingApply == null || pendingApply.IsCompleted)
                    pendingApply = Task.Run(ApplyAsync);
            }
        }

        public void Remove(Action<float[], int>? handler)
        {
            if (handler == null)
                return;

            lock (gate)
            {
                if (handlers == null)
                    return;

                Action<float[], int>? next = (Action<float[], int>?)Delegate.Remove(handlers, handler);
                if (ReferenceEquals(handlers, next))
                    return;

                handlers = next;
                if (--subscriberCount == 0)
                    pendingApply = Task.Run(ApplyAsync);
            }
        }

        public async Task EnsureAvailableAsync(CancellationToken cancellationToken)
        {
            Task<Exception?>? pending;
            lock (gate)
                pending = pendingApply;
            if (pending != null)
            {
                Exception? error = await pending.WaitAsync(cancellationToken);
                if (error != null)
                {
                    lock (gate)
                    {
                        if (pendingApply == pending)
                            pendingApply = null;
                    }
                    ExceptionDispatchInfo.Throw(error);
                }
            }

            if (IsRecording)
                return;

            await operationGate.WaitAsync(cancellationToken);
            try
            {
                if (IsRecording)
                    return;

                bool shouldRun;
                lock (gate)
                    shouldRun = subscriberCount > 0;

                if (shouldRun == false)
                    throw new InvalidOperationException("没有音频订阅者，无法启动采集。");

                await StartAsync(cancellationToken);
            }
            finally
            {
                operationGate.Release();
            }
        }

        readonly RecordingSource source;
        readonly object gate = new();
        readonly SemaphoreSlim operationGate = new(1, 1);
        Action<float[], int>? handlers;
        int subscriberCount;
        Task<Exception?>? pendingApply;

        /// <summary>一帧 16kHz 单声道 float 波形。缓冲会被复用，仅处理前 length 个采样。</summary>
        event Action<float[], int>? WaveformReady;
        volatile bool isRecording;
        bool IsRecording => isRecording;

        async Task<Exception?> ApplyAsync()
        {
            await operationGate.WaitAsync();
            try
            {
                bool shouldRun;
                lock (gate)
                    shouldRun = subscriberCount > 0;

                if (shouldRun)
                {
                    if (IsRecording == false)
                        await StartAsync();
                }
                else if (IsRecording)
                {
                    await StopAsync();
                }
                return null;
            }
            catch (Exception ex)
            {
                AlifeLog.LogError(ex);
                return ex;
            }
            finally
            {
                operationGate.Release();
            }
        }

        void Publish(float[] samples, int count)
        {
            Action<float[], int>? current;
            lock (gate)
                current = handlers;
            if (current == null)
                return;

            Delegate[] invocationList = current.GetInvocationList();
            for (int index = 0; index < invocationList.Length; index++)
            {
                try
                {
                    ((Action<float[], int>)invocationList[index])(samples, count);
                }
                catch (Exception ex)
                {
                    AlifeLog.LogError(ex);
                }
            }
        }

        /// <summary>开始录音。</summary>
        /// <param name="cancellationToken">取消启动（主要供 Android 权限流程使用）。</param>
        private partial Task StartAsync(CancellationToken cancellationToken = default);
        private partial Task StopAsync();
    }

    static readonly AudioStream SystemStream = new(RecordingSource.System);
    static readonly AudioStream MicrophoneStream = new(RecordingSource.Microphone);
}
