using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.Speech;
using Microsoft.Extensions.Logging;

namespace Alife.Function.CharacterPresets;

internal sealed class PresetVoicePreview(ILoggerFactory loggerFactory) : IAsyncDisposable
{
    public event Action<(string Step, float? Fraction)>? ProgressChanged;

    public async Task<string?> SynthesizeAsync(CharacterPreset preset, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        PreviewSession? current = session;
        if (current is null || current.ModelType != preset.Voice.Model)
        {
            await ReleaseAsync();
            cancellationToken.ThrowIfCancellationRequested();
            current = CreateSession(preset);
        }
        await current.Loading.WaitAsync(cancellationToken);
        if (current.Model.IsAwaked == false)
        {
            await ReleaseAsync();
            return null;
        }
        ((IConfigurable)current.Model).Configuration = preset.Voice.Configuration;
        ProgressChanged?.Invoke(("正在生成试听", null));
        return await ((ISpeechModel)current.Model).EncodeWaveBase64Async(preset.Greeting, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        await ReleaseAsync();
    }

    PreviewSession CreateSession(CharacterPreset preset)
    {
        PreviewSession created = new(preset.Voice.CreatePreview(loggerFactory), preset.Voice.Model);
        session = created;
        Progress<(string Step, float? Fraction)> progress = new(value => {
            if (ReferenceEquals(session, created) == false) return;
            ProgressChanged?.Invoke(value);
        });
        // 下载取消/释放必须在线程池收尾，避免 Android 在 UI 同步上下文关闭响应流。
        created.Loading = Task.Run(() => created.Model.AwakeAsync(new AwakeContext { Progress = progress }));
        return created;
    }

    Task ReleaseAsync()
    {
        if (releaseTask is null || releaseTask.IsCompleted)
            releaseTask = ReleaseAsyncCore();
        return releaseTask;
    }

    async Task ReleaseAsyncCore()
    {
        PreviewSession? current = session;
        session = null;
        if (current is null) return;
        bool wasAwaked = current.Model.IsAwaked;
        await current.Model.DisposeAsync();
        if (current.Loading.IsCompleted == false) await current.Loading;
        if (wasAwaked == false && current.Model.IsAwaked) await current.Model.DisposeAsync();
    }

    PreviewSession? session;
    Task? releaseTask;
    bool disposed;

    sealed class PreviewSession(ChatBehaviour model, Type modelType)
    {
        public ChatBehaviour Model { get; } = model;
        public Type ModelType { get; } = modelType;
        public Task Loading { get; set; } = Task.CompletedTask;
    }
}
