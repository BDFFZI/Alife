using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.Auditory;
using Alife.Function.AIModelUtility;
using SherpaOnnx;

namespace Alife.Function.AuditoryKeyword.Zipformer;

[Module("Zipformer关键词识别",
    "基于 sherpa-onnx Zipformer KWS 的轻量中文关键词检测模型。启用后，听觉服务可在麦克风识别关闭时用唤醒词开启识别；需与听觉模型、听觉能力一起启用。",
    defaultCategory: "Alife 官方/模型接入/关键词监听")]
public class ZipformerAuditoryKeywordModel(IAlifeApplication alifeApplication) :
    ChatBehaviour,
    IAuditoryKeywordModel
{
    public IAudioRecognizer CreateKeywordRecognizer(IReadOnlyList<string> keywords)
    {
        string keywordText = KeywordTokenization.BuildKeywords(keywords);
        if (string.IsNullOrWhiteSpace(keywordText))
            throw new InvalidOperationException("唤醒词必须包含可转换为拼音的中文。");

        string keywordsPath = Path.Combine(AlifePath.TempFolderPath, $"auditory_keywords_{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(keywordsPath, keywordText + "\n");

            KeywordSpotterConfig config = new();
            config.FeatConfig.SampleRate = 16000;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.Transducer.Encoder = encoderPath;
            config.ModelConfig.Transducer.Decoder = decoderPath;
            config.ModelConfig.Transducer.Joiner = joinerPath;
            config.ModelConfig.Tokens = tokensPath;
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.NumThreads = 1;
            config.ModelConfig.Debug = 0;
            config.KeywordsFile = keywordsPath;

            KeywordSpotter spotter = new(config);
            return new SherpaKeywordRecognizer(spotter, keywordsPath);
        }
        catch
        {
            try
            {
                File.Delete(keywordsPath);
            }
            catch
            {
                // 临时关键词文件删除失败不覆盖原始异常。
            }
            throw;
        }
    }

    public void DestroyKeywordRecognizer(IAudioRecognizer keywordRecognizer)
    {
        ((SherpaKeywordRecognizer)keywordRecognizer).Dispose();
    }

    protected override async Task OnAwake()
    {
        Progress?.Report(("正在准备 Zipformer 关键词模型文件", null));
        encoderPath = await ModelDownloader.EnsureModelExistingAsync(
            alifeApplication, ModelId, EncoderFile, Progress, DestroyCancellationToken);
        decoderPath = await ModelDownloader.EnsureModelExistingAsync(
            alifeApplication, ModelId, DecoderFile, Progress, DestroyCancellationToken);
        joinerPath = await ModelDownloader.EnsureModelExistingAsync(
            alifeApplication, ModelId, JoinerFile, Progress, DestroyCancellationToken);
        tokensPath = await ModelDownloader.EnsureModelExistingAsync(
            alifeApplication, ModelId, TokensFile, Progress, DestroyCancellationToken);
    }

    const string ModelId = "pkufool/sherpa-onnx-kws-zipformer-wenetspeech-3.3M-2024-01-01";
    const string EncoderFile = "encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx";
    const string DecoderFile = "decoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx";
    const string JoinerFile = "joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx";
    const string TokensFile = "tokens.txt";
    string encoderPath = null!;
    string decoderPath = null!;
    string joinerPath = null!;
    string tokensPath = null!;
}
