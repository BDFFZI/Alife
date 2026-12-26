#if ANDROID
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client.Android;
using Alife.Foundation;
using Alife.Framework;
using Android.App;
using Android.Content;
using Android.Media;
using Android.Media.Audiofx;
using Android.Media.Projection;
using Microsoft.Maui.ApplicationModel;

namespace Alife.Function.Auditory;

public static partial class AudioRecording
{
    [UninitializeOnUnload]
    public static async Task Uninitialize()
    {
        await Unloading.CancelAsync();
        await Task.WhenAll(SystemStream.ShutdownAsync(), MicrophoneStream.ShutdownAsync());
        Unloading.Dispose();
    }

    static readonly CancellationTokenSource Unloading = new();

    sealed partial class AudioStream
    {
        const int CaptureSampleRate = 16000;

        AudioRecord? recorder;
        AcousticEchoCanceler? echoCanceler;
        NoiseSuppressor? noiseSuppressor;
        MediaProjection? projection;
        IDisposable? foreground;
        Task? reader;

        internal async Task ShutdownAsync()
        {
            await operationGate.WaitAsync();
            try
            {
                await StopAsync();
            }
            finally
            {
                operationGate.Release();
            }
        }

        private async partial Task StartAsync(CancellationToken cancellationToken)
        {
            using CancellationTokenSource startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Unloading.Token);
            startup.Token.ThrowIfCancellationRequested();
            PermissionStatus permission = await MainThread.InvokeOnMainThreadAsync(
                () => Permissions.RequestAsync<Permissions.Microphone>());
            if (permission != PermissionStatus.Granted)
                throw new UnauthorizedAccessException("需要麦克风权限才能录音。");

            try
            {
                if (source == RecordingSource.System)
                    await StartProjectionAsync(startup.Token);
                else
                    foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                        "Alife 麦克风录音", microphone: true, mediaProjection: false, startup.Token);

                bool useSystemEchoCancellation = source == RecordingSource.Microphone && AcousticEchoCanceler.IsAvailable;
                int frameBytes = CaptureSampleRate / 100 * sizeof(short);
                int minimumSize = AudioRecord.GetMinBufferSize(CaptureSampleRate, ChannelIn.Mono, Encoding.Pcm16bit);
                int size = Math.Max(minimumSize * 4, frameBytes * 2);
                if (useSystemEchoCancellation && CommunicationAudio.Enable() == false)
                    AlifeLog.LogWarning("通信音频路由设置失败，系统回声消除可能无法消除媒体音。");
                // Android's .NET binding types this mask as ChannelOut even for AudioRecord.
                using AudioFormat.Builder formatBuilder = new();
                formatBuilder.SetSampleRate(CaptureSampleRate);
                formatBuilder.SetChannelMask((ChannelOut)(int)ChannelIn.Mono);
                formatBuilder.SetEncoding(Encoding.Pcm16bit);
                using AudioFormat format = formatBuilder.Build()!;
                using AudioRecord.Builder builder = new();
                builder.SetAudioFormat(format);
                builder.SetBufferSizeInBytes(size);
                if (projection != null)
                {
                    using AudioPlaybackCaptureConfiguration.Builder captureBuilder = new(projection);
                    captureBuilder.AddMatchingUsage(AudioUsageKind.Media);
                    captureBuilder.AddMatchingUsage(AudioUsageKind.Game);
                    captureBuilder.AddMatchingUsage(AudioUsageKind.Unknown);
                    captureBuilder.ExcludeUid(global::Android.OS.Process.MyUid());
                    using AudioPlaybackCaptureConfiguration capture = captureBuilder.Build()!;
                    builder.SetAudioPlaybackCaptureConfig(capture);
                }
                else
                {
                    builder.SetAudioSource(AudioSource.VoiceCommunication);
                }

                AudioRecord createdRecorder = builder.Build()!;
                recorder = createdRecorder;
                if (createdRecorder.State != State.Initialized)
                    throw new InvalidOperationException("Android 录音器初始化失败。");

                if (source == RecordingSource.Microphone)
                {
                    if (useSystemEchoCancellation)
                    {
                        echoCanceler = AcousticEchoCanceler.Create(createdRecorder.AudioSessionId);
                        EnableEffect(echoCanceler, "系统回声消除");
                    }
                    noiseSuppressor = NoiseSuppressor.Create(createdRecorder.AudioSessionId);
                    EnableEffect(noiseSuppressor, "降噪");
                }
                createdRecorder.StartRecording();
                if (createdRecorder.RecordingState != RecordState.Recording) throw new InvalidOperationException("Android 拒绝启动录音。");
                isRecording = true;
                reader = Task.Run(() => ReadLoop(createdRecorder));
                _ = StopAfterReadAsync(reader);
            }
            catch
            {
                await StopAsync();
                throw;
            }

            static void EnableEffect(AudioEffect? effect, string name)
            {
                if (effect == null)
                    return;
                AudioEffectStatus status = effect.SetEnabled(true);
                if (status != AudioEffectStatus.Success || effect.Enabled == false)
                    AlifeLog.LogWarning($"{name}启用失败：返回 {status}，Enabled={effect.Enabled}。");
            }
        }

        async Task StartProjectionAsync(CancellationToken cancellationToken)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29) == false)
                throw new PlatformNotSupportedException("系统音频采集需要 Android 10 或更高版本。");

            MediaProjectionManager manager = (MediaProjectionManager)Application.Context.GetSystemService(Context.MediaProjectionService)!;
            using Intent intent = manager.CreateScreenCaptureIntent();
            (Result resultCode, Intent? data) = await AndroidAlifePlatform.RequestActivityResultAsync(intent, cancellationToken);
            if (resultCode != Result.Ok || data == null)
                throw new UnauthorizedAccessException("未授权系统音频采集。");

            using (data)
            {
                // 用户确认系统弹窗时，发起采集的角色可能已经停用。
                lock (gate)
                {
                    if (subscriberCount == 0)
                        throw new OperationCanceledException("系统声音监听已关闭。");
                }
                foreground = await AndroidAlifePlatform.AcquireForegroundServiceAsync(
                    "Alife 系统音频采集", microphone: false, mediaProjection: true, cancellationToken);
                projection = manager.GetMediaProjection((int)resultCode, data)
                    ?? throw new InvalidOperationException("系统音频授权已失效。");
            }
        }

        private async partial Task StopAsync()
        {
            isRecording = false;
            try
            {
                if (recorder?.RecordingState == RecordState.Recording)
                    recorder.Stop();
                if (reader != null)
                    await reader;
            }
            finally
            {
                reader = null;
                projection?.Stop();
                projection?.Dispose();
                projection = null;
                noiseSuppressor?.Release();
                noiseSuppressor?.Dispose();
                noiseSuppressor = null;
                echoCanceler?.Release();
                echoCanceler?.Dispose();
                echoCanceler = null;
                recorder?.Release();
                recorder?.Dispose();
                recorder = null;
                foreground?.Dispose();
                foreground = null;
                if (source == RecordingSource.Microphone)
                    CommunicationAudio.Disable();
            }
        }

        async Task StopAfterReadAsync(Task currentReader)
        {
            await currentReader;
            await operationGate.WaitAsync();
            try
            {
                if (reader == currentReader)
                    await StopAsync();
            }
            finally
            {
                operationGate.Release();
            }
        }

        void ReadLoop(AudioRecord currentRecorder)
        {
            short[] pcm = new short[CaptureSampleRate / 100];
            float[] samples = new float[pcm.Length];
            try
            {
                while (isRecording)
                {
                    int count = currentRecorder.Read(pcm, 0, pcm.Length);
                    if (isRecording == false) break;
                    if (count < 0) throw new InvalidOperationException($"Android 音频读取失败: {count}");
                    if (count == 0) continue;
                    for (int index = 0; index < count; index++)
                        samples[index] = pcm[index] / 32768f;
                    WaveformReady?.Invoke(samples, count);
                }
            }
            catch (Exception ex)
            {
                if (isRecording)
                    AlifeLog.LogError(ex);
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
                            || HasHeadset(manager.GetDevices(GetDevicesTargets.Outputs)!))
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
                    else if (HasHeadset(manager.GetDevices(GetDevicesTargets.Outputs)!))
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
    }
}
#endif
