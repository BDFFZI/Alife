#if ANDROID
using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client.Android;
using Alife.Foundation;
using Android.App;
using Android.Content;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Microsoft.Maui.ApplicationModel;

namespace Alife.Function.Auditory;

public static partial class AudioRecording
{
    /// <summary>跨平台录音器的 Android 实现：AudioRecord 采集系统播放或麦克风。</summary>
    sealed partial class AudioStream
    {
        sealed class AccessLease : IDisposable
        {
            public AccessLease(MediaProjection? projection, IDisposable foreground)
            {
                this.projection = projection;
                this.foreground = foreground;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) != 0)
                    return;
                projection?.Stop();
                projection?.Dispose();
                foreground.Dispose();
            }

            readonly MediaProjection? projection;
            readonly IDisposable foreground;
            int disposed;
        }

        readonly object sync = new();
        readonly SemaphoreSlim startGate = new(1, 1);
        AudioRecord? recorder;
        AccessLease? access;
        Task? reader;
        Task? stopTask;
        global::Android.Media.Audiofx.AcousticEchoCanceler? echoCanceler;

        private async partial Task StartAsync(CancellationToken cancellationToken)
        {
            await startGate.WaitAsync(cancellationToken);
            try
            {
                if (isRecording)
                    throw new InvalidOperationException("录音器已在运行。");
                Stop();
                Task? pendingStop;
                lock (sync)
                    pendingStop = stopTask;
                if (pendingStop != null)
                    await pendingStop;

                PermissionStatus permission = await MainThread.InvokeOnMainThreadAsync(
                    () => Permissions.RequestAsync<Permissions.Microphone>());
                if (permission != PermissionStatus.Granted)
                    throw new UnauthorizedAccessException("需要麦克风权限才能录音。");

                MediaProjection? projection = null;
                IDisposable? foreground = null;
                AccessLease? lease = null;
                try
                {
                    if (source == RecordingSource.System)
                    {
                        if (OperatingSystem.IsAndroidVersionAtLeast(29) == false)
                            throw new PlatformNotSupportedException("系统音频采集需要 Android 10 或更高版本。");

                        MediaProjectionManager manager = await MainThread.InvokeOnMainThreadAsync(() => {
                            Activity activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? throw new InvalidOperationException("请先打开 Alife 主界面。");
                            return (MediaProjectionManager)activity.GetSystemService(Context.MediaProjectionService)!;
                        });
                        Intent intent = manager.CreateScreenCaptureIntent();
                        (Android.App.Result resultCode, Intent? data) =
                            await AndroidAlifePlatform.RequestActivityResultAsync(intent, cancellationToken);
                        if (resultCode != Android.App.Result.Ok || data == null)
                            throw new UnauthorizedAccessException("未授权系统音频采集。");

                        foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                            "Alife 系统音频采集", microphone: false, mediaProjection: true, cancellationToken);
                        projection = manager.GetMediaProjection((int)resultCode, data)
                                     ?? throw new InvalidOperationException("系统音频授权已失效。");
                    }
                    else
                    {
                        foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                            "Alife 麦克风录音", microphone: true, mediaProjection: false, cancellationToken);
                    }

                    lease = new AccessLease(projection, foreground);
                    lock (sync)
                    {
                        access = lease;
                        int size = Math.Max(64000, AudioRecord.GetMinBufferSize(16000, ChannelIn.Mono, Encoding.Pcm16bit));
                        // Android's .NET binding types this mask as ChannelOut even for AudioRecord.
                        using AudioFormat format = new AudioFormat.Builder().SetSampleRate(16000).SetChannelMask((ChannelOut)(int)ChannelIn.Mono).SetEncoding(Encoding.Pcm16bit).Build()!;
                        using AudioRecord.Builder builder = new AudioRecord.Builder().SetAudioFormat(format).SetBufferSizeInBytes(size);
                        if (source == RecordingSource.System)
                        {
                            using AudioPlaybackCaptureConfiguration capture = new AudioPlaybackCaptureConfiguration.Builder(projection!)
                                .AddMatchingUsage(AudioUsageKind.Media).AddMatchingUsage(AudioUsageKind.Game).AddMatchingUsage(AudioUsageKind.Unknown)
                                .ExcludeUid(global::Android.OS.Process.MyUid()).Build()!;
                            builder.SetAudioPlaybackCaptureConfig(capture);
                        }
                        else builder.SetAudioSource(AudioSource.VoiceRecognition);
                        AudioRecord createdRecorder = builder.Build()!;
                        recorder = createdRecorder;
                        if (createdRecorder.State != State.Initialized) throw new InvalidOperationException("Android 录音器初始化失败。");
                        if (source == RecordingSource.Microphone && global::Android.Media.Audiofx.AcousticEchoCanceler.IsAvailable)
                            echoCanceler = global::Android.Media.Audiofx.AcousticEchoCanceler.Create(createdRecorder.AudioSessionId);
                        echoCanceler?.SetEnabled(true);
                        createdRecorder.StartRecording();
                        if (createdRecorder.RecordingState != RecordState.Recording) throw new InvalidOperationException("Android 拒绝启动录音。");
                        isRecording = true;
                        reader = Task.Run(() => ReadLoop(createdRecorder));
                        _ = StopAfterReadAsync(reader);
                    }
                }
                catch
                {
                    lock (sync)
                        access = null;
                    lease?.Dispose();
                    if (lease == null)
                    {
                        projection?.Stop();
                        projection?.Dispose();
                        foreground?.Dispose();
                    }
                    Stop();
                    throw;
                }
            }
            finally { startGate.Release(); }
        }

        private partial void Stop()
        {
            AudioRecord? currentRecorder;
            Task? currentReader;
            global::Android.Media.Audiofx.AcousticEchoCanceler? currentEchoCanceler;
            AccessLease? currentAccess;
            lock (sync)
            {
                if (recorder == null && reader == null && echoCanceler == null && access == null)
                    return;

                isRecording = false;
                currentRecorder = recorder;
                currentReader = reader;
                currentEchoCanceler = echoCanceler;
                currentAccess = access;
                recorder = null;
                reader = null;
                echoCanceler = null;
                access = null;
            }

            if (currentRecorder?.RecordingState == RecordState.Recording)
                currentRecorder.Stop();

            Task cleanup = CleanupAsync(currentReader, currentRecorder, currentEchoCanceler, currentAccess);
            lock (sync)
                stopTask = cleanup;
        }

        async Task StopAfterReadAsync(Task currentReader)
        {
            await currentReader.ConfigureAwait(false);
            bool shouldStop;
            lock (sync)
                shouldStop = ReferenceEquals(reader, currentReader);
            if (shouldStop)
                Stop();
        }

        static async Task CleanupAsync(
            Task? currentReader,
            AudioRecord? currentRecorder,
            global::Android.Media.Audiofx.AcousticEchoCanceler? currentEchoCanceler,
            AccessLease? currentAccess)
        {
            if (currentReader != null && currentReader.Id != Task.CurrentId)
            {
                try
                {
                    await currentReader.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    AlifeLog.LogError(ex);
                }
            }

            currentEchoCanceler?.Release();
            currentEchoCanceler?.Dispose();
            currentRecorder?.Release();
            currentRecorder?.Dispose();
            currentAccess?.Dispose();
        }

        void ReadLoop(AudioRecord currentRecorder)
        {
            try
            {
                short[] pcm = new short[1600];
                float[] samples = new float[pcm.Length];
                while (isRecording)
                {
                    int count = currentRecorder.Read(pcm, 0, pcm.Length);
                    if (isRecording == false) break;
                    if (count < 0) throw new InvalidOperationException($"Android 音频读取失败: {count}");
                    if (count == 0) continue;
                    for (int i = 0; i < count; i++) samples[i] = pcm[i] / 32768f;
                    WaveformReady?.Invoke(samples, count);
                }
            }
            catch (Exception e)
            {
                if (isRecording)
                    AlifeLog.LogError(e);
            }
            finally { isRecording = false; }
        }
    }
}

#endif
