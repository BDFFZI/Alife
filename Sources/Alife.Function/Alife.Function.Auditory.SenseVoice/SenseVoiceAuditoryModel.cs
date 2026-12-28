using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SherpaOnnx;
using Alife.Framework;
using Alife.Function.AIModelUtility;

namespace Alife.Function.Auditory.SenseVoice;

[Module("SenseVoice语音识别",
    "基于SenseVoice的本地语音识别引擎",
    defaultCategory: "Alife 官方/模型接入/听觉模型",
    EditorUI = typeof(SenseVoiceAuditoryModelUI))]
public class SenseVoiceAuditoryModel(IAlifeApplication alifeApplication) :
    ChatBehaviour,
    IConfigurable<SenseVoiceAuditoryModelConfig>,
    IAuditoryModel
{
    public static bool ModelsExists
    {
        get
        {
            string senseVoicePath = Path.Combine(ModelDownloader.ModelScopeModelPath, SenseVoiceId.Replace(".", "___"));
            string vadPath = Path.Combine(ModelDownloader.ModelScopeModelPath, VadId.Replace(".", "___"));
            return File.Exists(Path.Combine(senseVoicePath, "model.int8.onnx"))
                   && File.Exists(Path.Combine(senseVoicePath, "tokens.txt"))
                   && File.Exists(Path.Combine(vadPath, "silero_vad.onnx"));
        }
    }

    public SenseVoiceAuditoryModelConfig Configuration { get; set; } = null!;

    public IAudioRecognizer CreateAudioRecognizer() => new SenseVoiceAudioRecognizer(
        recognizer ?? throw new InvalidOperationException("SenseVoice 模型尚未加载或已释放。"), vadConfig);
    public void DestroyAudioRecognizer(IAudioRecognizer audioRecognizer)
    {
        ((SenseVoiceAudioRecognizer)audioRecognizer).Dispose();
    }

    const string SenseVoiceId = "pengzhendong/sherpa-onnx-sense-voice-zh-en-ja-ko-yue";
    const string VadId = "pengzhendong/silero-vad";
    static readonly Dictionary<(string Language, bool Normalize), (OfflineRecognizer Recognizer, int Users)> Models = new();
    (string Language, bool Normalize) modelKey;
    OfflineRecognizer? recognizer;
    VadModelConfig vadConfig = new();

    protected override async Task OnAwake()
    {
        await ModelDownloader.EnsureModelExistingAsync(alifeApplication, SenseVoiceId, "tokens.txt", Progress, DestroyCancellationToken);
        string modelFile =
            await ModelDownloader.EnsureModelExistingAsync(alifeApplication, SenseVoiceId, "model.int8.onnx", Progress, DestroyCancellationToken);
        string senseVoicePath = Path.GetDirectoryName(modelFile)!;
        string vadModelPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, VadId, "silero_vad.onnx", Progress, DestroyCancellationToken);

        vadConfig = new VadModelConfig();
        vadConfig.SileroVad.Model = vadModelPath;
        vadConfig.SileroVad.Threshold = Configuration.VadThreshold;
        vadConfig.SileroVad.MinSilenceDuration = Configuration.VadMinSilenceDuration;
        vadConfig.SileroVad.MinSpeechDuration = Configuration.VadMinSpeechDuration;
        vadConfig.SampleRate = 16000;

        modelKey = (Configuration.Language, Configuration.UseInverseTextNormalization);
        lock (Models)
        {
            if (Models.TryGetValue(modelKey, out (OfflineRecognizer Recognizer, int Users) entry) == false)
            {
                OfflineRecognizerConfig config = new();
                config.ModelConfig.SenseVoice.Model = modelFile;
                config.ModelConfig.SenseVoice.Language = modelKey.Language;
                config.ModelConfig.SenseVoice.UseInverseTextNormalization = modelKey.Normalize ? 1 : 0;
                config.ModelConfig.Tokens = Path.Combine(senseVoicePath, "tokens.txt");
                config.ModelConfig.NumThreads = 1;
                config.ModelConfig.Debug = 0;
                Progress?.Report(("正在加载 SenseVoice 语音识别模型", null));
                entry = (new OfflineRecognizer(config), 0);
            }
            recognizer = entry.Recognizer;
            Models[modelKey] = (recognizer, entry.Users + 1);
        }
    }

    protected override Task OnDestroy()
    {
        lock (Models)
        {
            if (recognizer == null) return Task.CompletedTask;
            int users = Models[modelKey].Users - 1;
            if (users == 0)
            {
                Models.Remove(modelKey);
                lock (recognizer) recognizer.Dispose();
            }
            else Models[modelKey] = (recognizer, users);
            recognizer = null;
        }
        return Task.CompletedTask;
    }
}
