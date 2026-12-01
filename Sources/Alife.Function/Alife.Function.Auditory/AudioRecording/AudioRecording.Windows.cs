#if WINDOWS
using System;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Alife.Function.Auditory;

public static partial class AudioRecording
{
    /// <summary>跨平台录音器的 Windows 实现：NAudio 采集扬声器回环或麦克风。</summary>
    sealed partial class AudioStream
    {
        readonly object syncRoot = new();
        IWaveIn? sampler;
        StreamingResampler? resampler;
        float[]? floatInput;
        float[]? floatOutput;

        private partial Task StartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (isRecording)
                throw new InvalidOperationException("录音器已在运行，请先调用 Stop()");

            lock (syncRoot)
            {
                if (isRecording)
                    return Task.CompletedTask;

                IWaveIn created = source == RecordingSource.Microphone
                    ? new WaveInEvent { WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(16000, 1) }
                    : new WasapiLoopbackCapture();
                StreamingResampler? createdResampler = source == RecordingSource.Microphone
                    ? null
                    : new StreamingResampler(created.WaveFormat);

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
            return Task.CompletedTask;
        }

        private partial void Stop()
        {
            IWaveIn? current;
            lock (syncRoot)
            {
                current = sampler;
                sampler = null;
                resampler = null;
                floatInput = null;
                floatOutput = null;
                isRecording = false;
            }

            if (current == null)
                return;

            current.DataAvailable -= OnDataAvailable;
            current.StopRecording();
            current.Dispose();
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
