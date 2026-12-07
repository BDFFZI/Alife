#if WINDOWS
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Function.AIModelUtility;
using NAudio.Wave;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Media.Render;

namespace Alife.Function.Auditory;

public static partial class AudioRecording
{
    internal static partial void SetPlaybackReference(float[] pcm)
    {
    }

    internal static partial void ClearPlaybackReference()
    {
    }

    /// <summary>跨平台录音器的 Windows 实现：AudioGraph 采集麦克风（系统语音处理含 AEC），NAudio 采集扬声器回环。</summary>
    sealed partial class AudioStream
    {
        readonly object syncRoot = new();
        IWaveIn? sampler;
        AudioGraph? graph;
        AudioDeviceInputNode? inputNode;
        AudioFrameOutputNode? outputNode;
        StreamingResampler? resampler;
        float[]? floatInput;
        float[]? floatOutput;
        int firstFrameLogged;

        private async partial Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isRecording)
                throw new InvalidOperationException("录音器已在运行，请先调用 Stop()");

            if (source == RecordingSource.Microphone)
            {
                await StartMicrophoneAsync();
                return;
            }

            StartSystemAudio();
        }

        async Task StartMicrophoneAsync()
        {
            AudioGraphSettings settings = new(AudioRenderCategory.Speech) {
                EncodingProperties = AudioEncodingProperties.CreatePcm(16000, 1, 32)
            };
            settings.EncodingProperties.Subtype = MediaEncodingSubtypes.Float;

            CreateAudioGraphResult graphResult = await AudioGraph.CreateAsync(settings);
            if (graphResult.Status != AudioGraphCreationStatus.Success)
                throw new InvalidOperationException($"AudioGraph 创建失败：{graphResult.Status}");

            AudioGraph createdGraph = graphResult.Graph;
            AudioFrameOutputNode createdOutput = createdGraph.CreateFrameOutputNode(createdGraph.EncodingProperties);
            AudioDeviceInputNode? createdInput = null;
            try
            {
                CreateAudioDeviceInputNodeResult inputResult = await createdGraph.CreateDeviceInputNodeAsync(MediaCategory.Speech);
                if (inputResult.Status != AudioDeviceNodeCreationStatus.Success)
                    throw new InvalidOperationException($"麦克风节点创建失败：{inputResult.Status}");

                createdInput = inputResult.DeviceInputNode;
                createdInput.AddOutgoingConnection(createdOutput);
                createdGraph.QuantumStarted += OnQuantumStarted;
                createdGraph.UnrecoverableErrorOccurred += OnUnrecoverableErrorOccurred;
                Interlocked.Exchange(ref firstFrameLogged, 0);
                createdGraph.Start();
                AlifeLog.LogInformation($"麦克风采集：AudioGraph {createdGraph.EncodingProperties.SampleRate} Hz，{createdGraph.EncodingProperties.ChannelCount} 声道，MediaCategory.Speech。");

                lock (syncRoot)
                {
                    graph = createdGraph;
                    inputNode = createdInput;
                    outputNode = createdOutput;
                    isRecording = true;
                }
            }
            catch
            {
                createdGraph.QuantumStarted -= OnQuantumStarted;
                createdGraph.UnrecoverableErrorOccurred -= OnUnrecoverableErrorOccurred;
                createdInput?.Dispose();
                createdOutput.Dispose();
                createdGraph.Dispose();
                throw;
            }
        }

        void StartSystemAudio()
        {
            lock (syncRoot)
            {
                if (isRecording)
                    return;

                WasapiLoopbackCapture created = new();
                StreamingResampler createdResampler = new(created.WaveFormat.SampleRate, created.WaveFormat.Channels);

                try
                {
                    created.DataAvailable += OnDataAvailable;
                    created.StartRecording();
                }
                catch
                {
                    created.DataAvailable -= OnDataAvailable;
                    created.Dispose();
                    throw;
                }

                sampler = created;
                resampler = createdResampler;
                floatInput = null;
                floatOutput = null;
                isRecording = true;
            }
        }

        internal partial void Stop()
        {
            IWaveIn? currentSampler;
            AudioGraph? currentGraph;
            AudioDeviceInputNode? currentInput;
            AudioFrameOutputNode? currentOutput;
            lock (syncRoot)
            {
                if (isRecording == false && sampler == null && graph == null)
                    return;

                currentSampler = sampler;
                currentGraph = graph;
                currentInput = inputNode;
                currentOutput = outputNode;
                sampler = null;
                graph = null;
                inputNode = null;
                outputNode = null;
                resampler = null;
                floatInput = null;
                floatOutput = null;
                isRecording = false;
            }

            if (currentSampler != null)
            {
                currentSampler.DataAvailable -= OnDataAvailable;
                currentSampler.StopRecording();
                currentSampler.Dispose();
            }

            if (currentGraph != null)
            {
                currentGraph.QuantumStarted -= OnQuantumStarted;
                currentGraph.UnrecoverableErrorOccurred -= OnUnrecoverableErrorOccurred;
                currentGraph.Stop();
            }
            currentOutput?.Dispose();
            currentInput?.Dispose();
            currentGraph?.Dispose();
        }

        unsafe void OnQuantumStarted(AudioGraph sender, object args)
        {
            AudioFrameOutputNode? currentOutput;
            lock (syncRoot)
                currentOutput = outputNode;
            if (currentOutput == null)
                return;

            using AudioFrame frame = currentOutput.GetFrame();
            using AudioBuffer buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
            using var reference = buffer.CreateReference();

            IntPtr unknown = ((WinRT.IWinRTObject)reference).NativeObject.ThisPtr;
            Guid iid = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");
            if (Marshal.QueryInterface(unknown, in iid, out IntPtr ptr) != 0)
                return;

            try
            {
                void** vtable = *(void***)ptr;
                delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, int> getBuffer =
                    (delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, int>)vtable[3];
                byte* data;
                uint capacity;
                getBuffer(ptr, &data, &capacity);

                int sampleCount = (int)(capacity / sizeof(float));
                if (sampleCount <= 0)
                    return;

                float[] samples = new float[sampleCount];
                fixed (float* destination = samples)
                    Buffer.MemoryCopy(data, destination, capacity, capacity);
                if (Interlocked.Exchange(ref firstFrameLogged, 1) == 0)
                    AlifeLog.LogInformation($"AudioGraph 首帧：{sampleCount} 采样。");
                ThreadPool.QueueUserWorkItem(_ => {
                    if (isRecording)
                        WaveformReady?.Invoke(samples, sampleCount);
                });
            }
            finally
            {
                Marshal.Release(ptr);
            }
        }

        void OnUnrecoverableErrorOccurred(AudioGraph sender, AudioGraphUnrecoverableErrorOccurredEventArgs args)
        {
            AlifeLog.LogError(new InvalidOperationException($"AudioGraph 不可恢复错误：{args.Error}"));
            _ = Task.Run(Stop);
        }

        void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded <= 0)
                return;

            float[] samples;
            int sampleCount;
            lock (syncRoot)
            {
                if (sampler == null)
                    return;

                //字节 → float（复用缓冲，避免分配）
                sampleCount = e.BytesRecorded / 4;
                if (floatInput == null || floatInput.Length < sampleCount)
                    floatInput = new float[sampleCount];
                Buffer.BlockCopy(e.Buffer, 0, floatInput, 0, e.BytesRecorded);

                if (resampler != null)
                {
                    if (floatOutput == null || floatOutput.Length < sampleCount)
                        floatOutput = new float[sampleCount];
                    int converted = resampler.Process(floatInput, sampleCount, floatOutput);
                    samples = floatOutput;
                    sampleCount = converted;
                }
                else
                {
                    samples = floatInput;
                }
            }

            if (sampleCount > 0)
                WaveformReady?.Invoke(samples, sampleCount);
        }
    }
}

#endif
