using System;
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

    internal static partial void SetPlaybackReference(float[] pcm);

    internal static partial void ClearPlaybackReference();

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
                subscriberCount++;
            }
            Task apply = Task.Run(ApplyAsync);
            lock (gate)
                pendingApply = apply;
        }

        public void Remove(Action<float[], int>? handler)
        {
            if (handler == null)
                return;

            bool stop;
            lock (gate)
            {
                if (handlers == null)
                    return;

                Action<float[], int>? next = (Action<float[], int>?)Delegate.Remove(handlers, handler);
                if (ReferenceEquals(handlers, next))
                    return;

                handlers = next;
                stop = --subscriberCount == 0;
            }

            if (stop)
            {
                Task apply = Task.Run(ApplyAsync);
                lock (gate)
                    pendingApply = apply;
            }
        }

        public async Task EnsureAvailableAsync(CancellationToken cancellationToken)
        {
            Task? pending;
            lock (gate)
                pending = pendingApply;
            if (pending != null)
                await pending.WaitAsync(cancellationToken);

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
        Task? pendingApply;

        /// <summary>一帧 16kHz 单声道 float 波形。缓冲会被复用，仅处理前 length 个采样。</summary>
        event Action<float[], int>? WaveformReady;
        volatile bool isRecording;
        bool IsRecording => isRecording;

        async Task ApplyAsync()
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
                    Stop();
                }
            }
            catch (Exception ex)
            {
                AlifeLog.LogError(ex);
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
        internal partial void Stop();
    }

    static readonly AudioStream SystemStream = new(RecordingSource.System);
    static readonly AudioStream MicrophoneStream = new(RecordingSource.Microphone);
}
