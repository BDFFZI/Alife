using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.Speech;
using Alife.Function.Speech.BertVITS2;
using Microsoft.Extensions.Logging;

namespace Alife.Function.CharacterPresets;

internal sealed class PresetVoicePreview(ILogger logger, IProgress<(string Step, float? Fraction)> progress) : IAsyncDisposable
{
    public async Task<string> SynthesizeAsync(CharacterPreset preset, CancellationToken selection)
    {
        await gate.WaitAsync(selection);
        try
        {
            selection.ThrowIfCancellationRequested();
            // 切换角色复用同一份模型，只有关闭窗口才取消下载和加载。Android 响应流也在后台线程关闭。
            synthesizer ??= await Task.Run(() => BertVits2Synthesizer.LoadAsync(logger, progress, lifetime.Token), lifetime.Token);
            selection.ThrowIfCancellationRequested();
            synthesizer.SpeakerId = preset.SpeakerId;
            progress.Report(("正在生成试听", null));
            return await synthesizer.EncodeWaveBase64Async(preset.Greeting, selection);
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (lifetime.IsCancellationRequested) return;
        await lifetime.CancelAsync();
        await gate.WaitAsync();
        try
        {
            if (synthesizer != null) await synthesizer.DisposeAsync();
        }
        finally
        {
            lifetime.Dispose();
            gate.Dispose();
        }
    }

    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim gate = new(1, 1);
    BertVits2Synthesizer? synthesizer;
}
