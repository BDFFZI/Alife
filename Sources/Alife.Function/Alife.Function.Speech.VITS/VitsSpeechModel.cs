using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Foundation;
using SherpaOnnx;
using Microsoft.Extensions.Logging;

namespace Alife.Function.Speech.VITS;

[Module("VITS语音合成", "基于 sherpa-onnx 的跨平台本地离线语音合成", defaultCategory: "Alife 官方/模型接入/语音模型", EditorUI = typeof(VitsSpeechModelUI))]
public class VitsSpeechModel(ILogger<VitsSpeechModel> logger) : ChatBehaviour, ISpeechModel, IConfigurable<VitsSpeechModelConfig>
{
    public static string RuntimeFolder => Path.Combine(AlifePath.RuntimeFolderPath, "VITS");
    public static int InferenceThreads => Math.Max(1, Environment.ProcessorCount);
    public static string GetModelDirectory(VitsSpeechModelConfig config) =>
        string.IsNullOrWhiteSpace(config.ModelDirectory) ? Path.Combine(RuntimeFolder, "onnx") : Path.GetFullPath(config.ModelDirectory);
    public static bool IsModelReady(VitsSpeechModelConfig config) =>
        File.Exists(Path.Combine(GetModelDirectory(config), "alife-paimon.onnx")) &&
        File.Exists(Path.Combine(GetModelDirectory(config), "tokens.txt")) &&
        File.Exists(Path.Combine(GetModelDirectory(config), "lexicon.txt"));

    public VitsSpeechModelConfig Configuration { get; set; } = null!;
    public int SampleRate => synthesizer!.SampleRate;

    public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        if (text.Length > 4000) throw new ArgumentException("合成文字不能超过 4000 字符。", nameof(text));
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, DestroyCancellationToken);
        CancellationToken token = linked.Token;
        await gate.WaitAsync(token);
        float[] samples;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            await EnsureModelAsync(token);
            EngineSettings settings = GetSettings();
            int speaker = Configuration.SpeakerId;
            string normalized = NormalizeText(text);
            FileInfo model = new(Path.Combine(settings.Directory, "alife-paimon.onnx"));
            samples = await Task.Run(() => {
                InitializeModel(settings, model);
                token.ThrowIfCancellationRequested();
                if (speaker >= synthesizer!.NumSpeakers)
                    throw new ArgumentOutOfRangeException(nameof(Configuration.SpeakerId), $"说话人 ID 应为 0–{synthesizer.NumSpeakers - 1}。");
                if (lastSpeech is { } cached && cached.Speaker == speaker && cached.Text == normalized)
                    return cached.Samples;

                OfflineTtsGeneratedAudio audio = synthesizer.GenerateWithCallback(normalized, 1, speaker,
                    (_, _) => token.IsCancellationRequested ? 0 : 1);
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (audio.NumSamples <= 0 || audio.SampleRate != SampleRate)
                        throw new InvalidDataException("VITS 未生成有效音频。");
                    float[] pcm = audio.Samples;
                    lastSpeech = (speaker, normalized, pcm);
                    return pcm;
                }
                finally { audio.Dispose(); }
            }, token);
        }
        finally { gate.Release(); }

        token.ThrowIfCancellationRequested();
        yield return samples;
    }

    record EngineSettings(string Directory, float NoiseScale, float NoiseScaleW, float LengthScale, int WorkerThreads);

    readonly SemaphoreSlim gate = new(1, 1);
    OfflineTts? synthesizer;
    EngineSettings? loadedSettings;
    DateTime loadedModelTime;
    bool disposed;
    (int Speaker, string Text, float[] Samples)? lastSpeech;

    protected override async Task OnAwake()
    {
        CancellationToken ct = DestroyCancellationToken;
        await gate.WaitAsync(ct);
        try
        {
            await EnsureModelAsync(ct);
            Progress?.Report(("正在加载 VITS 语音模型", null));
            EngineSettings settings = GetSettings();
            FileInfo model = new(Path.Combine(settings.Directory, "alife-paimon.onnx"));
            await Task.Run(() => {
                ct.ThrowIfCancellationRequested();
                InitializeModel(settings, model);
                ct.ThrowIfCancellationRequested();
                if (Configuration.SpeakerId >= synthesizer!.NumSpeakers)
                    throw new ArgumentOutOfRangeException(nameof(Configuration.SpeakerId), $"说话人 ID 应为 0–{synthesizer.NumSpeakers - 1}。");
            }, CancellationToken.None);
        }
        catch
        {
            // Awake 失败时框架不会调用 OnDestroy，释放已创建的原生模型。
            synthesizer?.Dispose();
            synthesizer = null;
            throw;
        }
        finally { gate.Release(); }
    }
    protected override async Task OnDestroy()
    {
        await gate.WaitAsync();
        try
        {
            disposed = true;
            lastSpeech = null;
            synthesizer?.Dispose();
            synthesizer = null;
        }
        finally { gate.Release(); }
    }

    EngineSettings GetSettings()
    {
        var settings = new EngineSettings(GetModelDirectory(Configuration), Configuration.NoiseScale,
            Configuration.NoiseScaleW, Configuration.LengthScale, InferenceThreads);
        if (!float.IsFinite(settings.NoiseScale) || settings.NoiseScale < 0 ||
            !float.IsFinite(settings.NoiseScaleW) || settings.NoiseScaleW < 0 ||
            !float.IsFinite(settings.LengthScale) || settings.LengthScale <= 0 ||
            settings.WorkerThreads < 1 || Configuration.SpeakerId < 0)
            throw new ArgumentException("VITS 合成参数无效。长度规模必须大于 0，噪声参数与说话人 ID 不能小于 0。");
        return settings;
    }

    void InitializeModel(EngineSettings settings, FileInfo model)
    {
        if (synthesizer == null || settings != loadedSettings || loadedModelTime != model.LastWriteTimeUtc)
        {
            lastSpeech = null;
            synthesizer?.Dispose();
            synthesizer = null;
            var config = new OfflineTtsConfig();
            config.Model.Vits.Model = model.FullName;
            config.Model.Vits.Tokens = Path.Combine(settings.Directory, "tokens.txt");
            config.Model.Vits.Lexicon = Path.Combine(settings.Directory, "lexicon.txt");
            config.Model.Vits.NoiseScale = settings.NoiseScale;
            config.Model.Vits.NoiseScaleW = settings.NoiseScaleW;
            config.Model.Vits.LengthScale = settings.LengthScale;
            config.Model.NumThreads = settings.WorkerThreads;
            config.Model.Provider = "cpu";
            config.Model.Debug = 0;
            logger.LogInformation("正在加载 VITS ONNX 模型，推理线程数：{Threads}（全部逻辑核心）", settings.WorkerThreads);
            synthesizer = new OfflineTts(config);
            loadedSettings = settings;
            loadedModelTime = model.LastWriteTimeUtc;
        }
    }

    async Task EnsureModelAsync(CancellationToken cancellationToken)
    {
        if (!IsModelReady(Configuration) && string.IsNullOrWhiteSpace(Configuration.ModelDirectory))
            await SpeechModelDownload.EnsureAsync("VITS", GetModelDirectory(Configuration),
                ["alife-paimon.onnx", "tokens.txt", "lexicon.txt", "speakers_list.txt"],
                "1ABB8FC42B62A2B702E072BCF2625A12703AF1D79C2C089437DEA47C83C373C6", logger, Progress, cancellationToken);
        if (!IsModelReady(Configuration))
            throw new FileNotFoundException($"模型目录不完整：{GetModelDirectory(Configuration)}。需要 alife-paimon.onnx、tokens.txt、lexicon.txt；清空模型目录配置可自动下载官方模型。");
    }

    static string NormalizeText(string text)
    {
        string normalized = text.Replace('，', ',').Replace('。', '.').Replace('！', '!').Replace('？', '?')
            .Replace('；', ',').Replace('：', ',').Replace('、', ',').Replace('—', '-');
        const string digits = "零一二三四五六七八九";
        StringBuilder result = new(normalized.Length * 2);
        foreach (char c in normalized)
        {
            result.Append(c >= '0' && c <= '9' ? digits[c - '0'] : c);
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) result.Append(' ');
        }
        return result.ToString();
    }
}
