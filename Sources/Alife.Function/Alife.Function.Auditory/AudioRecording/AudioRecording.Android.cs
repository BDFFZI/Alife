#if ANDROID
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client.Android;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Android.App;
using Android.Content;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Microsoft.Maui.ApplicationModel;

namespace Alife.Function.Auditory;

public static partial class AudioRecording
{
    [InitializeOnLoad]
    public static void Initialize(PluginSystem pluginSystem)
    {
        string pluginId = typeof(AudioRecording).Assembly.GetName().Name!;
        string pluginDirectory = pluginSystem.PluginContext.GetPluginDirectoryPath(pluginId);
        AudioStream.EchoCancellation.Initialize(pluginDirectory);
    }

    [UninitializeOnUnload]
    public static void Uninitialize()
    {
        AudioStream.PlaybackReference.OnStopped();
        SystemStream.Stop();
        MicrophoneStream.Stop();
        _ = ReleaseSystemPlaybackConsentAsync();
    }

    internal static partial void SetPlaybackReference(float[] pcm)
        => AudioStream.PlaybackReference.OnStarted(pcm);

    internal static partial void ClearPlaybackReference()
        => AudioStream.PlaybackReference.OnStopped();

    static readonly SemaphoreSlim systemPlaybackGate = new(1, 1);
    static MediaProjection? systemPlaybackProjection;
    static IDisposable? systemPlaybackForeground;

    static MediaProjection? SystemPlaybackProjection => Volatile.Read(ref systemPlaybackProjection);

    static async Task EnsureSystemPlaybackConsentAsync(CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(29) == false)
            return;
        if (SystemPlaybackProjection != null)
            return;

        await systemPlaybackGate.WaitAsync(cancellationToken);
        try
        {
            if (SystemPlaybackProjection != null)
                return;

            (MediaProjectionManager manager, Android.App.Result resultCode, Intent? data) =
                await RequestProjectionConsentAsync(cancellationToken);
            if (resultCode != Android.App.Result.Ok || data == null)
                throw new UnauthorizedAccessException($"未授权系统播放采集：{resultCode}，数据{(data == null ? "为空" : "非空")}。");

            IDisposable foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                "Alife 语音识别", microphone: true, mediaProjection: true, cancellationToken);
            MediaProjection projection;
            try
            {
                projection = CreateProjection(manager, resultCode, data);
            }
            catch
            {
                foreground.Dispose();
                throw;
            }

            systemPlaybackProjection = projection;
            systemPlaybackForeground = foreground;
        }
        finally
        {
            systemPlaybackGate.Release();
        }
    }

    static async Task ReleaseSystemPlaybackConsentAsync()
    {
        await systemPlaybackGate.WaitAsync();
        try
        {
            MediaProjection? projection = systemPlaybackProjection;
            systemPlaybackProjection = null;
            IDisposable? foreground = systemPlaybackForeground;
            systemPlaybackForeground = null;
            projection?.Stop();
            projection?.Dispose();
            foreground?.Dispose();
        }
        finally
        {
            systemPlaybackGate.Release();
        }
    }

    static async Task<(MediaProjectionManager Manager, Android.App.Result ResultCode, Intent? Data)> RequestProjectionConsentAsync(
        CancellationToken cancellationToken)
    {
        MediaProjectionManager manager = await MainThread.InvokeOnMainThreadAsync(() => {
            Android.App.Activity activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity
                ?? throw new InvalidOperationException("请先打开 Alife 主界面。");
            return (MediaProjectionManager)activity.GetSystemService(Context.MediaProjectionService)!;
        });
        Intent intent = manager.CreateScreenCaptureIntent();
        (Android.App.Result resultCode, Intent? data) =
            await AndroidAlifePlatform.RequestActivityResultAsync(intent, cancellationToken);
        return (manager, resultCode, data);
    }

    static MediaProjection CreateProjection(MediaProjectionManager manager, Android.App.Result resultCode, Intent? data)
    {
        if (resultCode != Android.App.Result.Ok || data == null)
            throw new UnauthorizedAccessException($"未授权系统音频采集：{resultCode}，数据{(data == null ? "为空" : "非空")}。");
        return manager.GetMediaProjection((int)resultCode, data)
               ?? throw new InvalidOperationException("系统音频授权已失效。");
    }

    /// <summary>跨平台录音器的 Android 实现：AudioRecord 采集系统播放或麦克风。</summary>
    sealed partial class AudioStream
    {
        const int CaptureSampleRate = 16000;
        const int FrameSampleRate = 16000;
        const int FrameSampleCount = 160;

        sealed class AccessLease : IDisposable
        {
            public AccessLease(IDisposable foreground)
            {
                this.foreground = foreground;
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) != 0)
                    return;
                foreground.Dispose();
            }

            readonly IDisposable foreground;
            int disposed;
        }

        readonly object sync = new();
        readonly SemaphoreSlim startGate = new(1, 1);
        readonly SystemReference systemReference = new();
        AudioRecord? recorder;
        AudioRecord? referenceRecorder;
        AccessLease? access;
        Task? reader;
        Task? referenceReader;
        Task? stopTask;
        volatile bool referenceRunning;
        global::Android.Media.Audiofx.AcousticEchoCanceler? echoCanceler;
        global::Android.Media.Audiofx.NoiseSuppressor? noiseSuppressor;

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

                if (source == RecordingSource.System && OperatingSystem.IsAndroidVersionAtLeast(29) == false)
                    throw new PlatformNotSupportedException("系统音频采集需要 Android 10 或更高版本。");

                try
                {
                    await EnsureSystemPlaybackConsentAsync(cancellationToken);
                }
                catch (Exception ex) when (ex is not System.OperationCanceledException)
                {
                    AlifeLog.LogWarning("系统播放采集不可用，麦克风将使用系统回声消除：" + ex.Message);
                }

                MediaProjection? projection = SystemPlaybackProjection;
                IDisposable? foreground = null;
                AccessLease? lease = null;
                try
                {
                    if (source == RecordingSource.System)
                    {
                        if (projection == null)
                            throw new InvalidOperationException("系统播放采集未授权，无法采集系统音频。");
                        foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                            "Alife 系统音频采集", microphone: false, mediaProjection: true, cancellationToken);
                    }
                    else
                    {
                        if (projection != null && EchoCancellation.IsAvailable == false)
                            projection = null;
                        foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                            "Alife 麦克风录音", microphone: true, mediaProjection: false, cancellationToken);
                    }

                    bool useSoftwareEchoCancellation = source == RecordingSource.Microphone && projection != null;
                    bool useSystemEchoCancellation = source == RecordingSource.Microphone
                                                     && useSoftwareEchoCancellation == false
                                                     && global::Android.Media.Audiofx.AcousticEchoCanceler.IsAvailable;
                    lease = new AccessLease(foreground);
                    lock (sync)
                    {
                        access = lease;
                        int frameBytes = CaptureSampleRate / 100 * sizeof(short);
                        int minimumSize = AudioRecord.GetMinBufferSize(CaptureSampleRate, ChannelIn.Mono, Encoding.Pcm16bit);
                        int size = Math.Max(minimumSize * 4, frameBytes * 2);
                        if (useSystemEchoCancellation && CommunicationAudio.Enable() == false)
                            AlifeLog.LogWarning("通信音频路由设置失败，系统回声消除可能无法消除媒体音。");
                        // Android's .NET binding types this mask as ChannelOut even for AudioRecord.
                        using AudioFormat format = new AudioFormat.Builder().SetSampleRate(CaptureSampleRate).SetChannelMask((ChannelOut)(int)ChannelIn.Mono).SetEncoding(Encoding.Pcm16bit).Build()!;
                        using AudioRecord.Builder builder = new AudioRecord.Builder().SetAudioFormat(format).SetBufferSizeInBytes(size);
                        if (source == RecordingSource.System)
                        {
                            using AudioPlaybackCaptureConfiguration capture = new AudioPlaybackCaptureConfiguration.Builder(projection!)
                                .AddMatchingUsage(AudioUsageKind.Media).AddMatchingUsage(AudioUsageKind.Game).AddMatchingUsage(AudioUsageKind.Unknown)
                                .ExcludeUid(global::Android.OS.Process.MyUid()).Build()!;
                            builder.SetAudioPlaybackCaptureConfig(capture);
                        }
                        // VOICE_COMMUNICATION 在部分设备会自动挂系统 AEC，软件 AEC 需要未预处理的麦克风。
                        else builder.SetAudioSource(useSoftwareEchoCancellation ? AudioSource.Mic : AudioSource.VoiceCommunication);
                        AudioRecord createdRecorder = builder.Build()!;
                        recorder = createdRecorder;
                        if (createdRecorder.State != State.Initialized) throw new InvalidOperationException("Android 录音器初始化失败。");
                        if (source == RecordingSource.Microphone && useSystemEchoCancellation)
                            echoCanceler = global::Android.Media.Audiofx.AcousticEchoCanceler.Create(createdRecorder.AudioSessionId);
                        if (echoCanceler != null)
                        {
                            global::Android.Media.Audiofx.AudioEffectStatus enableResult = echoCanceler.SetEnabled(true);
                            if (enableResult != global::Android.Media.Audiofx.AudioEffectStatus.Success || echoCanceler.Enabled == false)
                                AlifeLog.LogWarning($"系统回声消除启用失败：返回 {enableResult}，Enabled={echoCanceler.Enabled}。");
                        }
                        if (source == RecordingSource.Microphone)
                        {
                            noiseSuppressor = global::Android.Media.Audiofx.NoiseSuppressor.Create(createdRecorder.AudioSessionId);
                            if (noiseSuppressor != null)
                            {
                                global::Android.Media.Audiofx.AudioEffectStatus enableResult = noiseSuppressor.SetEnabled(true);
                                if (enableResult != global::Android.Media.Audiofx.AudioEffectStatus.Success || noiseSuppressor.Enabled == false)
                                    AlifeLog.LogWarning($"降噪启用失败：返回 {enableResult}，Enabled={noiseSuppressor.Enabled}。");
                            }
                        }
                        if (source == RecordingSource.Microphone)
                            AlifeLog.LogInformation($"麦克风采集：{CaptureSampleRate} Hz，回声消除：{(useSoftwareEchoCancellation ? "软件 AEC（系统播放参考）" : useSystemEchoCancellation ? "系统 AEC（通信路由）" : "不可用")}，降噪：{(noiseSuppressor?.Enabled == true ? "已启用" : "未启用")}");
                        createdRecorder.StartRecording();
                        if (createdRecorder.RecordingState != RecordState.Recording) throw new InvalidOperationException("Android 拒绝启动录音。");
                        if (useSoftwareEchoCancellation)
                            StartSystemReference(projection!, size);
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
                        foreground?.Dispose();
                    Stop();
                    throw;
                }
            }
            finally { startGate.Release(); }
        }

        internal partial void Stop()
        {
            AudioRecord? currentRecorder;
            Task? currentReader;
            AudioRecord? currentReferenceRecorder;
            Task? currentReferenceReader;
            global::Android.Media.Audiofx.AcousticEchoCanceler? currentEchoCanceler;
            global::Android.Media.Audiofx.NoiseSuppressor? currentNoiseSuppressor;
            AccessLease? currentAccess;
            lock (sync)
            {
                if (recorder == null && reader == null && echoCanceler == null && noiseSuppressor == null && access == null &&
                    referenceRecorder == null && referenceReader == null)
                    return;

                isRecording = false;
                referenceRunning = false;
                currentRecorder = recorder;
                currentReader = reader;
                currentReferenceRecorder = referenceRecorder;
                currentReferenceReader = referenceReader;
                currentEchoCanceler = echoCanceler;
                currentNoiseSuppressor = noiseSuppressor;
                currentAccess = access;
                recorder = null;
                reader = null;
                referenceRecorder = null;
                referenceReader = null;
                echoCanceler = null;
                noiseSuppressor = null;
                access = null;
            }

            if (currentRecorder?.RecordingState == RecordState.Recording)
                currentRecorder.Stop();
            if (currentReferenceRecorder?.RecordingState == RecordState.Recording)
                currentReferenceRecorder.Stop();

            Task cleanup = CleanupAsync(currentReader, currentRecorder, currentReferenceReader, currentReferenceRecorder, currentEchoCanceler, currentNoiseSuppressor, currentAccess);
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

        async Task CleanupAsync(
            Task? currentReader,
            AudioRecord? currentRecorder,
            Task? currentReferenceReader,
            AudioRecord? currentReferenceRecorder,
            global::Android.Media.Audiofx.AcousticEchoCanceler? currentEchoCanceler,
            global::Android.Media.Audiofx.NoiseSuppressor? currentNoiseSuppressor,
            AccessLease? currentAccess)
        {
            if (currentReferenceReader != null && currentReferenceReader.Id != Task.CurrentId)
            {
                try
                {
                    await currentReferenceReader.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    AlifeLog.LogError(ex);
                }
            }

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

            systemReference.Clear();
            currentReferenceRecorder?.Release();
            currentReferenceRecorder?.Dispose();
            currentNoiseSuppressor?.Release();
            currentNoiseSuppressor?.Dispose();
            currentEchoCanceler?.Release();
            currentEchoCanceler?.Dispose();
            currentRecorder?.Release();
            currentRecorder?.Dispose();
            currentAccess?.Dispose();
            CommunicationAudio.Disable();
        }

        void ReadLoop(AudioRecord currentRecorder)
        {
            StreamingResampler resampler = new(CaptureSampleRate, 1);
            short[] pcm = new short[CaptureSampleRate / 100];
            float[] input = new float[pcm.Length];
            float[] resampled = new float[pcm.Length];
            float[] frame = new float[FrameSampleCount];
            float[] reference = new float[FrameSampleCount];
            float[] output = new float[FrameSampleCount];
            int frameCount = 0;
            EchoCancellation.EchoProcessor? echoProcessor = EchoCancellation.Create(FrameSampleRate, frame, reference, output);
            try
            {
                while (isRecording)
                {
                    int count = currentRecorder.Read(pcm, 0, pcm.Length);
                    if (isRecording == false) break;
                    if (count < 0) throw new InvalidOperationException($"Android 音频读取失败: {count}");
                    if (count == 0) continue;
                    for (int index = 0; index < count; index++)
                        input[index] = pcm[index] / 32768f;
                    int converted = resampler.Process(input, count, resampled);
                    int offset = 0;
                    while (offset < converted)
                    {
                        int copy = Math.Min(FrameSampleCount - frameCount, converted - offset);
                        Array.Copy(resampled, offset, frame, frameCount, copy);
                        frameCount += copy;
                        offset += copy;
                        if (frameCount < FrameSampleCount)
                            continue;

                        if (echoProcessor != null)
                        {
                            // 整机播放覆盖语音、视频与游戏声；采集不可用时回落到语音的精确 PCM。
                            if (systemReference.Read(reference) == false)
                                PlaybackReference.Read(reference);
                            int result = echoProcessor.Process();
                            if (result != 0)
                            {
                                AlifeLog.LogWarning($"软件 AEC 处理失败：{result}，本次录音改为直通。");
                                echoProcessor.Dispose();
                                echoProcessor = null;
                                Array.Copy(frame, output, FrameSampleCount);
                            }
                        }
                        else
                        {
                            Array.Copy(frame, output, FrameSampleCount);
                        }
                        WaveformReady?.Invoke(output, FrameSampleCount);
                        frameCount = 0;
                    }
                }
            }
            catch (Exception e)
            {
                if (isRecording)
                    AlifeLog.LogError(e);
            }
            finally
            {
                echoProcessor?.Dispose();
                isRecording = false;
            }
        }

        /// <summary>
        /// 采集整机播放混音作为软件 AEC 的 far-end 参考，覆盖语音自身、视频与游戏声音；
        /// 采集不可用时读循环回落到 <see cref="PlaybackReference"/> 的语音精确 PCM。
        /// </summary>
        void StartSystemReference(MediaProjection projection, int bufferSize)
        {
            try
            {
                using AudioFormat format = new AudioFormat.Builder()
                    .SetSampleRate(CaptureSampleRate)
                    .SetChannelMask((ChannelOut)(int)ChannelIn.Mono)
                    .SetEncoding(Encoding.Pcm16bit)
                    .Build()!;
                using AudioPlaybackCaptureConfiguration capture = new AudioPlaybackCaptureConfiguration.Builder(projection)
                    .AddMatchingUsage(AudioUsageKind.Media)
                    .AddMatchingUsage(AudioUsageKind.Game)
                    .AddMatchingUsage(AudioUsageKind.Unknown)
                    .Build()!;
                AudioRecord created = new AudioRecord.Builder()
                    .SetAudioFormat(format)
                    .SetBufferSizeInBytes(bufferSize)
                    .SetAudioPlaybackCaptureConfig(capture)
                    .Build()!;
                if (created.State != State.Initialized)
                {
                    created.Release();
                    created.Dispose();
                    AlifeLog.LogWarning("系统播放回声参考初始化失败，已回落到仅语音参考。");
                    return;
                }
                created.StartRecording();
                if (created.RecordingState != RecordState.Recording)
                {
                    created.Release();
                    created.Dispose();
                    AlifeLog.LogWarning("系统播放回声参考启动失败，已回落到仅语音参考。");
                    return;
                }
                referenceRecorder = created;
                referenceRunning = true;
                referenceReader = Task.Run(() => ReferenceReadLoop(created));
                AlifeLog.LogInformation("系统播放回声参考已启用。");
            }
            catch (Exception ex)
            {
                AlifeLog.LogWarning("系统播放回声参考启动失败：" + ex);
            }
        }

        void ReferenceReadLoop(AudioRecord currentRecorder)
        {
            StreamingResampler resampler = new(CaptureSampleRate, 1);
            short[] pcm = new short[CaptureSampleRate / 100];
            float[] input = new float[pcm.Length];
            float[] resampled = new float[pcm.Length];
            float[] frame = new float[FrameSampleCount];
            int frameCount = 0;
            try
            {
                while (referenceRunning)
                {
                    int count = currentRecorder.Read(pcm, 0, pcm.Length);
                    if (referenceRunning == false) break;
                    if (count < 0) break;
                    if (count == 0) continue;
                    for (int index = 0; index < count; index++)
                        input[index] = pcm[index] / 32768f;
                    int converted = resampler.Process(input, count, resampled);
                    int offset = 0;
                    while (offset < converted)
                    {
                        int copy = Math.Min(FrameSampleCount - frameCount, converted - offset);
                        Array.Copy(resampled, offset, frame, frameCount, copy);
                        frameCount += copy;
                        offset += copy;
                        if (frameCount < FrameSampleCount)
                            continue;
                        systemReference.Write(frame, FrameSampleCount);
                        frameCount = 0;
                    }
                }
            }
            catch (Exception ex)
            {
                if (referenceRunning)
                    AlifeLog.LogError(ex);
            }
            finally
            {
                systemReference.Clear();
            }
        }

        /// <summary>
        /// 把音频路由切到通信通道；无耳机时切到外放，有耳机或蓝牙时保留当前通信设备，
        /// 让媒体流进入系统 AEC 的 far-end 参考。停止录音时恢复原模式与路由。
        /// </summary>
        static class CommunicationAudio
        {
            static bool enabled;
            static AudioManager? current;
            static Mode previousMode;

            public static bool Enable()
            {
                if (enabled)
                    return true;

                try
                {
                    AudioManager manager = (AudioManager)Application.Context.GetSystemService(Context.AudioService)!;
                    previousMode = manager.Mode;
                    manager.Mode = Mode.InCommunication;
                    bool success;
                    if (OperatingSystem.IsAndroidVersionAtLeast(31))
                    {
                        if (HasHeadset(manager.AvailableCommunicationDevices)
                            || HasHeadset(manager.GetDevices(GetDevicesTargets.Outputs)))
                        {
                            success = true;
                        }
                        else
                        {
                            success = false;
                            foreach (AudioDeviceInfo device in manager.AvailableCommunicationDevices)
                            {
                                if (device.Type != AudioDeviceType.BuiltinSpeaker)
                                    continue;
                                success = manager.SetCommunicationDevice(device);
                                break;
                            }
                        }
                    }
                    else if (HasHeadset(manager.GetDevices(GetDevicesTargets.Outputs)))
                    {
                        success = true;
                    }
                    else
                    {
                        manager.SpeakerphoneOn = true;
                        success = manager.SpeakerphoneOn;
                    }
                    current = manager;
                    enabled = true;
                    return success;
                }
                catch (Exception ex)
                {
                    AlifeLog.LogWarning("设置通信音频路由失败：" + ex.Message);
                    return false;
                }
            }

            public static void Disable()
            {
                if (enabled == false)
                    return;
                enabled = false;
                try
                {
                    if (OperatingSystem.IsAndroidVersionAtLeast(31))
                        current!.ClearCommunicationDevice();
                    else
                        current!.SpeakerphoneOn = false;
                    current!.Mode = previousMode;
                }
                catch (Exception ex)
                {
                    AlifeLog.LogWarning("恢复通信音频路由失败：" + ex.Message);
                }
                current = null;
            }

            static bool HasHeadset(IEnumerable<AudioDeviceInfo> devices)
            {
                foreach (AudioDeviceInfo device in devices)
                {
                    if (device.Type is AudioDeviceType.BluetoothA2dp
                        or AudioDeviceType.BluetoothSco
                        or AudioDeviceType.BleHeadset
                        or AudioDeviceType.WiredHeadset
                        or AudioDeviceType.WiredHeadphones
                        or AudioDeviceType.UsbHeadset
                        or AudioDeviceType.UsbDevice
                        or AudioDeviceType.BleSpeaker)
                        return true;
                }
                return false;
            }
        }

        internal sealed class SystemReference
        {
            public void Write(float[] samples, int length)
            {
                lock (gate)
                {
                    for (int index = 0; index < length; index++)
                    {
                        buffer[write] = samples[index];
                        write = (write + 1) % buffer.Length;
                    }
                    count = Math.Min(buffer.Length, count + length);
                }
            }

            public bool Read(float[] destination)
            {
                lock (gate)
                {
                    if (count < destination.Length)
                    {
                        Array.Clear(destination, 0, destination.Length);
                        return false;
                    }
                    int start = (write - destination.Length + buffer.Length) % buffer.Length;
                    for (int index = 0; index < destination.Length; index++)
                        destination[index] = buffer[(start + index) % buffer.Length];
                    return true;
                }
            }

            public void Clear()
            {
                lock (gate)
                {
                    write = 0;
                    count = 0;
                }
            }

            readonly object gate = new();
            readonly float[] buffer = new float[FrameSampleRate * 2];
            int write;
            int count;
        }

        internal static class PlaybackReference
        {
            public static void OnStarted(float[] pcm)
            {
                lock (gate)
                {
                    samples = pcm;
                    startedTimestamp = Stopwatch.GetTimestamp();
                    cursor = -1;
                }
            }

            public static void OnStopped()
            {
                lock (gate)
                {
                    samples = null;
                    cursor = -1;
                }
            }

            public static void Read(float[] destination)
            {
                lock (gate)
                {
                    if (samples == null)
                    {
                        Array.Clear(destination, 0, destination.Length);
                        return;
                    }

                    long target = (long)((Stopwatch.GetTimestamp() - startedTimestamp) * FrameSampleRate / (double)Stopwatch.Frequency);
                    if (cursor < 0 || Math.Abs(target - cursor) > FrameSampleRate / 10)
                        cursor = target;

                    long index = cursor;
                    cursor += destination.Length;
                    for (int position = 0; position < destination.Length; position++)
                    {
                        long sample = index + position;
                        destination[position] = sample >= 0 && sample < samples.Length ? samples[(int)sample] : 0f;
                    }
                }
            }

            static readonly object gate = new();
            static float[]? samples;
            static long startedTimestamp;
            static long cursor = -1;
        }

        internal static class EchoCancellation
        {
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            delegate IntPtr EchoCreateDelegate(int sampleRate);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            delegate void EchoDestroyDelegate(IntPtr state);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
            delegate int EchoProcessDelegate(IntPtr state, IntPtr microphone, IntPtr reference, IntPtr output);

            public sealed class EchoProcessor : IDisposable
            {
                public EchoProcessor(int sampleRate, float[] microphone, float[] reference, float[] output)
                {
                    microphoneHandle = GCHandle.Alloc(microphone, GCHandleType.Pinned);
                    referenceHandle = GCHandle.Alloc(reference, GCHandleType.Pinned);
                    outputHandle = GCHandle.Alloc(output, GCHandleType.Pinned);
                    state = create!(sampleRate);
                    if (state == IntPtr.Zero)
                        throw new InvalidOperationException("软件 AEC 创建失败。");
                }

                public int Process()
                    => process!(state, microphoneHandle.AddrOfPinnedObject(), referenceHandle.AddrOfPinnedObject(), outputHandle.AddrOfPinnedObject());

                public void Dispose()
                {
                    if (state != IntPtr.Zero)
                    {
                        destroy!(state);
                        state = IntPtr.Zero;
                    }
                    if (microphoneHandle.IsAllocated)
                        microphoneHandle.Free();
                    if (referenceHandle.IsAllocated)
                        referenceHandle.Free();
                    if (outputHandle.IsAllocated)
                        outputHandle.Free();
                }

                IntPtr state;
                GCHandle microphoneHandle;
                GCHandle referenceHandle;
                GCHandle outputHandle;
            }

            public static bool IsAvailable
            {
                get
                {
                    EnsureLoaded();
                    return loadError == null;
                }
            }

            public static void Initialize(string pluginDirectory)
            {
                EchoCancellation.pluginDirectory = pluginDirectory;
                EnsureLoaded();
            }

            public static EchoProcessor? Create(int sampleRate, float[] microphone, float[] reference, float[] output)
            {
                if (IsAvailable == false)
                    return null;
                try
                {
                    return new EchoProcessor(sampleRate, microphone, reference, output);
                }
                catch (Exception ex)
                {
                    AlifeLog.LogError(ex);
                    return null;
                }
            }

            static void EnsureLoaded()
            {
                lock (loadGate)
                {
                    if (loaded)
                        return;
                    loaded = true;
                    try
                    {
                        if (pluginDirectory == null)
                            throw new InvalidOperationException("AEC 插件目录尚未初始化。");
                        string? abi = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64-v8a" : null;
                        if (abi == null)
                            throw new PlatformNotSupportedException($"软件 AEC 不支持 {RuntimeInformation.ProcessArchitecture}。");

                        string source = Path.Combine(pluginDirectory, "Resources", "Native", abi, "libmetatour_aec3.so");
                        if (File.Exists(source) == false)
                            throw new FileNotFoundException("软件 AEC 原生库不存在。", source);

                        string directory = Path.Combine(Application.Context.FilesDir!.AbsolutePath, "Audio");
                        Directory.CreateDirectory(directory);
                        string version = $"{new FileInfo(source).Length}_{File.GetLastWriteTimeUtc(source).Ticks}";
                        string destination = Path.Combine(directory, $"libmetatour_aec3_{version}.so");
                        if (File.Exists(destination) == false)
                            File.Copy(source, destination);

                        library = NativeLibrary.Load(destination);
                        create = Marshal.GetDelegateForFunctionPointer<EchoCreateDelegate>(NativeLibrary.GetExport(library, "EchoCreate"));
                        destroy = Marshal.GetDelegateForFunctionPointer<EchoDestroyDelegate>(NativeLibrary.GetExport(library, "EchoDestroy"));
                        process = Marshal.GetDelegateForFunctionPointer<EchoProcessDelegate>(NativeLibrary.GetExport(library, "EchoProcess"));
                    }
                    catch (Exception ex)
                    {
                        loadError = ex;
                        AlifeLog.LogError(ex);
                    }
                }
            }

            static readonly object loadGate = new();
            static string? pluginDirectory;
            static bool loaded;
            static IntPtr library;
            static EchoCreateDelegate? create;
            static EchoDestroyDelegate? destroy;
            static EchoProcessDelegate? process;
            static Exception? loadError;
        }
    }
}

#endif
