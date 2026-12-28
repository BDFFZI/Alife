using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Microsoft.Extensions.Logging;

namespace Alife.Function.Speech.BertVITS2;

[Module("Bert-VITS2 语音合成", "本地中文语音合成，支持 20 种音色和流式播放。首次使用下载约 443 MiB。",
    defaultCategory: "Alife 官方/模型接入/语音模型", EditorUI = typeof(BertVits2SpeechModelUI))]
public class BertVits2SpeechModel(ILogger<BertVits2SpeechModel> logger) :
    ChatBehaviour, ISpeechModel, IConfigurable<BertVits2SpeechModelConfig>
{
    public static IReadOnlyList<string> Speakers => BertVits2Synthesizer.Speakers;
    public int SampleRate => Synthesizer.SampleRate;
    public BertVits2SpeechModelConfig Configuration { get; set; } = null!;

    public IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text, CancellationToken cancellationToken = default)
        => Synthesizer.GenerateSpeechAsync(text, Configuration.SpeakerId, cancellationToken);

    internal BertVits2Synthesizer Synthesizer { get; private set; } = null!;

    protected override async Task OnAwake() =>
        Synthesizer = await BertVits2Synthesizer.LoadAsync(logger, Progress, DestroyCancellationToken);

    protected override Task OnDestroy() => Synthesizer.DisposeAsync().AsTask();
}
