using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Alife.Function.Rendering;
using Microsoft.Extensions.Logging;

namespace Alife.Function.LifeSimulation;

internal sealed class SceneLayer(string resources, Func<SpritePointer, Task> forward, ILogger logger) : IAsyncDisposable
{
    internal void Start()
    {
        layer.Pointer += OnPointer;
        pumping = PumpAsync();
        animating = AnimateAsync();
    }

    internal async Task PresentAsync(List<SceneEntity> entities, Dictionary<string, SimulationEffect> effects, float dpi, bool underground)
    {
        await gate.WaitAsync();
        try
        {
            long now = Environment.TickCount64;
            visible = entities;
            scale = dpi;
            mine = underground;
            frames.Set(entities, effects, now, dpi);
            frames.Draw(now);
            UpdateLighting(DateTime.Now);
            await layer.PresentAsync(lighting.Compose(frames.Sprites));
            if (wake.CurrentCount == 0) wake.Release();
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        layer.Pointer -= OnPointer;
        input.Writer.Complete();
        await stop.CancelAsync();
        await Task.WhenAll(pumping, animating);
        await layer.DisposeAsync();
        stop.Dispose();
        gate.Dispose();
        wake.Dispose();
    }

    readonly SceneFrames frames = new(resources);
    readonly SceneLighting lighting = new();
    List<SceneEntity> visible = [];
    float scale;
    bool mine;
    int minute;
    readonly SpriteLayer layer = new();
    readonly SemaphoreSlim gate = new(1);
    readonly SemaphoreSlim wake = new(0, 1);
    readonly CancellationTokenSource stop = new();
    readonly Channel<SpritePointer> input = Channel.CreateUnbounded<SpritePointer>(new() { SingleReader = true });
    Task pumping = Task.CompletedTask;
    Task animating = Task.CompletedTask;

    void OnPointer(SpritePointer pointer) => input.Writer.TryWrite(pointer);

    async Task PumpAsync()
    {
        try
        {
            await foreach (SpritePointer pointer in input.Reader.ReadAllAsync(stop.Token).ConfigureAwait(false))
                await forward(pointer).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) { logger.LogError(error, "转发场景指针失败"); }
    }

    void UpdateLighting(DateTime time)
    {
        minute = time.Hour * 60 + time.Minute;
        lighting.Set(visible, scale, mine, TimeOnly.FromDateTime(time));
    }

    async Task AnimateAsync()
    {
        try
        {
            while (true)
            {
                int delay = frames.Delay;
                if (visible.Count != 0 && mine == false)
                {
                    int next = 60000 - (int)(DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond % 60000);
                    if (delay < 0 || delay > next) delay = next;
                }
                if (await wake.WaitAsync(delay, stop.Token).ConfigureAwait(false)) continue;
                await gate.WaitAsync(stop.Token).ConfigureAwait(false);
                try
                {
                    DateTime time = DateTime.Now;
                    bool update = mine == false && minute != time.Hour * 60 + time.Minute;
                    if (update) UpdateLighting(time);
                    if (frames.Draw(Environment.TickCount64) || update)
                        await layer.PresentAsync(lighting.Compose(frames.Sprites)).ConfigureAwait(false);
                }
                finally { gate.Release(); }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) { logger.LogError(error, "场景动画播放失败"); }
    }
}
