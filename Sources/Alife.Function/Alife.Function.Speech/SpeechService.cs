using System;
using System.Buffers;
using System.ComponentModel;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Alife.Function.FunctionCaller;
using Microsoft.Extensions.Logging;

namespace Alife.Function.Speech;

[Module("语音说话",
    "为AI增加文字转语音输出的能力。",
    defaultCategory: "Alife 官方/交互方式",
    EditorUI = typeof(SpeechServiceUI))]
[Description("此服务让你获得能将文字以语音形式输出的能力。")]
public class SpeechService(
    XmlFunctionCaller functionService,
    ISpeechModel speechModel,
    ILogger<SpeechService> logger) :
    ChatBehaviour,
    ISpeechService
{
    public event Action? AudioStarted;
    public event Action<SpeechContext>? AudioPlaying;
    public event Action? AudioStopped;

    public bool IsSpeaking => playAudioTask is { IsCompleted: false };

    [XmlFunction(FunctionMode.Content, order: -10, parallel: true)]
    [Description("将文本以语音方式输出（这应该是你默认对外的交互方式）")]
    public async Task Speak(XmlExecutorContext context, CancellationToken cancellationToken)
    {
        if (context.CallMode == CallMode.Closing)
        {
            await playAudioTask;
            return;
        }
        if (context.CallMode != CallMode.Content || string.IsNullOrWhiteSpace(context.Content)) return;

        // 同时只允许一句预取，避免后来的句子先拿到模型，再等待上一句释放播放器。
        await queueGate.WaitAsync(cancellationToken);
        try
        {
            if (DestroyCancellationToken.IsCancellationRequested) return;
            TaskCompletionSource queued = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task previous = playAudioTask;
            string text = context.Content.Trim();
            playAudioTask = Task.Run(() => PlayAsync(previous, text, queued, cancellationToken));
            await queued.Task;
        }
        finally { queueGate.Release(); }
    }

    protected override Task OnAwake()
    {
        XmlHandler xmlHandler = new(this);
        functionService.RegisterHandler(xmlHandler, cancellationToken: DestroyCancellationToken);
        functionService.ChatCalledAsync += OnChatCalledAsync;

        return Task.CompletedTask;
    }

    protected override async Task OnDestroy()
    {
        functionService.ChatCalledAsync -= OnChatCalledAsync;
        await playAudioTask;
    }

    const int PrefetchBlocks = 16; // 语音块固定每秒 8 块，预取 2 秒。
    readonly SemaphoreSlim queueGate = new(1, 1);
    Task playAudioTask = Task.CompletedTask;

    async Task OnChatCalledAsync()
    {
        using (ChatBot.ResourceOccupiedReason.Rent("等待语音结束"))
            await playAudioTask;
    }

    async Task PlayAsync(Task previous, string text, TaskCompletionSource queued, CancellationToken cancellationToken)
    {
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, DestroyCancellationToken);
        CancellationToken token = lifetime.Token;
        bool started = false;
        Channel<(float[] Samples, int Count)> audioChannel = Channel.CreateBounded<(float[] Samples, int Count)>(
            new BoundedChannelOptions(PrefetchBlocks) { SingleReader = true, SingleWriter = true });
        Task? produceTask = null;
        try
        {
            int rate = speechModel.SampleRate;
            produceTask = ProduceAsync();
            // 预取下一句的首块，上一句播放结束前不占用第二个输出设备。
            if (await audioChannel.Reader.WaitToReadAsync(token) == false) return;
            await previous;
            token.ThrowIfCancellationRequested();
            using SpeechPlayer player = new(rate);
            Channel<(long Start, float[] Samples)> events = Channel.CreateBounded<(long, float[])>(8);
            Task progress = PublishAsync();
            try
            {
                StreamingResampler resampler = new(rate, 1);
                float[] converted = new float[2002];
                long end = 0;
                bool wrote = false;
                while (await audioChannel.Reader.WaitToReadAsync(token))
                {
                    while (audioChannel.Reader.TryRead(out (float[] Samples, int Count) block))
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            long start = await player.WriteAsync(block.Samples, block.Count, token);
                            end = start + block.Count;
                            if (wrote == false)
                            {
                                wrote = true;
                                queued.TrySetResult();
                            }
                            if (AudioPlaying == null && AudioStarted == null && AudioStopped == null) continue;
                            float[] pcm = rate == 16000 ? block.Samples.AsSpan(0, block.Count).ToArray()
                                : converted[..resampler.Process(block.Samples, block.Count, converted)];
                            await events.Writer.WriteAsync((start, pcm), token);
                        }
                        finally { ArrayPool<float>.Shared.Return(block.Samples); }
                    }
                }

                if (wrote) await player.DrainAsync(end, token);
            }
            catch
            {
                lifetime.Cancel();
                throw;
            }
            finally
            {
                events.Writer.TryComplete();
                await progress;
            }

            async Task ProduceAsync()
            {
                try
                {
                    await foreach (ArraySegment<float> block in SpeechSilenceTrimmer.TrimAsync(
                        speechModel.GenerateSpeechAsync(text, token), rate, token))
                    {
                        float[] samples = ArrayPool<float>.Shared.Rent(block.Count);
                        try
                        {
                            block.AsSpan().CopyTo(samples);
                            await audioChannel.Writer.WriteAsync((samples, block.Count), token);
                        }
                        catch
                        {
                            ArrayPool<float>.Shared.Return(samples);
                            throw;
                        }
                    }
                    audioChannel.Writer.TryComplete();
                }
                catch (Exception exception)
                {
                    audioChannel.Writer.TryComplete(exception);
                }
            }

            async Task PublishAsync()
            {
                try
                {
                    await foreach ((long start, float[] samples) in events.Reader.ReadAllAsync(token))
                    {
                        await player.WaitUntilAsync(start + 1, token);
                        token.ThrowIfCancellationRequested();
                        if (started == false)
                        {
                            started = true;
                            Notify(AudioStarted);
                        }
                        try { AudioPlaying?.Invoke(new SpeechContext { Pcm = samples }); }
                        catch (Exception exception) { logger.LogWarning(exception, "发布语音采样失败"); }
                    }
                }
                catch
                {
                    lifetime.Cancel();
                    throw;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { logger.LogWarning(exception, "语音合成或播放失败"); }
        finally
        {
            lifetime.Cancel();
            if (produceTask != null) await produceTask;
            while (audioChannel.Reader.TryRead(out (float[] Samples, int Count) block))
                ArrayPool<float>.Shared.Return(block.Samples);
            if (started) Notify(AudioStopped);
            await previous;
            queued.TrySetResult();
        }
    }

    void Notify(Action? handler)
    {
        try { handler?.Invoke(); }
        catch (Exception exception) { logger.LogWarning(exception, "发布语音播放状态失败"); }
    }
}
