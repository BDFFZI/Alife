using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.Auditory;

namespace Alife.Function.ChatWindowEnhancement;

/// <summary>
/// 对话语音输入使用的临时识别会话：录音复用共享麦克风流，识别器由听觉模型按会话创建。
/// </summary>
internal sealed class ChatVoiceInput(Func<IAuditoryModel?> resolveModel) : IAsyncDisposable
{
    public bool IsAvailable => resolveModel() != null;

    public event Action<string>? Recognized;

    public async Task StartAsync()
    {
        IAuditoryModel? model = resolveModel();
        if (model == null)
            throw new InvalidOperationException("未启用听觉模型，请先安装并启用语音识别模型。");

        await gate.WaitAsync();
        try
        {
            if (session != null)
                return;

            IAudioRecognizer recognizer = model.CreateAudioRecognizer();
            VoiceSession created = new(recognizer, text => Recognized?.Invoke(text));
            recognizer.Recognized += created.OnRecognized;
            AudioRecording.MicrophoneAudioAvailable += created.OnWaveform;
            try
            {
                await AudioRecording.EnsureMicrophoneAvailableAsync();
            }
            catch
            {
                AudioRecording.MicrophoneAudioAvailable -= created.OnWaveform;
                recognizer.Recognized -= created.OnRecognized;
                model.DestroyAudioRecognizer(recognizer);
                throw;
            }
            session = new ActiveSession(created, model);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<string> StopAsync()
    {
        await gate.WaitAsync();
        try
        {
            ActiveSession? current = session;
            if (current == null)
                return "";

            session = null;
            AudioRecording.MicrophoneAudioAvailable -= current.Voice.OnWaveform;
            return await Task.Run(() => current.Voice.Complete(current.Model));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task CancelAsync()
    {
        await gate.WaitAsync();
        try
        {
            ActiveSession? current = session;
            if (current == null)
                return;

            session = null;
            AudioRecording.MicrophoneAudioAvailable -= current.Voice.OnWaveform;
            current.Voice.Cancel(current.Model);
        }
        finally
        {
            gate.Release();
        }
    }

    public ValueTask DisposeAsync() => new(CancelAsync());

    readonly SemaphoreSlim gate = new(1, 1);
    ActiveSession? session;

    sealed record ActiveSession(VoiceSession Voice, IAuditoryModel Model);

    sealed class VoiceSession(IAudioRecognizer recognizer, Action<string> recognized)
    {
        public void OnWaveform(float[] samples, int count)
        {
            lock (syncRoot)
            {
                if (active == false)
                    return;
                recognizer.AcceptWaveform(samples, count);
            }
        }

        public string Complete(IAuditoryModel model)
        {
            try
            {
                lock (syncRoot)
                {
                    if (active == false)
                        return "";
                    active = false;
                    recognizer.Flush();
                }
            }
            finally
            {
                recognizer.Recognized -= OnRecognized;
                model.DestroyAudioRecognizer(recognizer);
            }

            lock (textLock)
            {
                string value = text.ToString().Trim();
                text.Clear();
                return value;
            }
        }

        public void Cancel(IAuditoryModel model)
        {
            lock (syncRoot)
                active = false;
            recognizer.Recognized -= OnRecognized;
            model.DestroyAudioRecognizer(recognizer);
        }

        public void OnRecognized(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            lock (textLock)
            {
                if (text.Length > 0 && char.IsAsciiLetterOrDigit(text[^1]) && char.IsAsciiLetterOrDigit(value[0]))
                    text.Append(' ');
                text.Append(value);
            }

            recognized(value);
        }

        readonly object syncRoot = new();
        readonly object textLock = new();
        readonly StringBuilder text = new();
        bool active = true;
    }
}
