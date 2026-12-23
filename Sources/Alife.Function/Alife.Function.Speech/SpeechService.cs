using System;
using System.Collections.Generic;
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

    readonly SemaphoreSlim queueGate = new(1, 1);
    Task playAudioTask = Task.CompletedTask;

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
        try
        {
            int rate = speechModel.SampleRate;
            await using IAsyncEnumerator<ArraySegment<float>> audio =
                SpeechSilenceTrimmer.TrimAsync(speechModel.GenerateSpeechAsync(text, token), rate, token).GetAsyncEnumerator();
            // 预取下一句的首块，上一句播放结束前不占用第二个输出设备。
            if (await audio.MoveNextAsync() == false) return;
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
                do
                {
                    token.ThrowIfCancellationRequested();
                    ArraySegment<float> block = audio.Current;
                    long start = await player.WriteAsync(block.Array!, block.Count, token);
                    end = start + block.Count;
                    if (AudioPlaying == null && AudioStarted == null && AudioStopped == null) continue;
                    float[] pcm = rate == 16000 ? block.AsSpan().ToArray()
                        : converted[..resampler.Process(block.Array!, block.Count, converted)];
                    await events.Writer.WriteAsync((start, pcm), token);
                } while (await audio.MoveNextAsync());

                queued.TrySetResult();
                await player.DrainAsync(end, token);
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
