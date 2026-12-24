using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Alife.Function.FunctionCaller;
using Alife.Function.Speech;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alife.Test.Speech;

[TestFixture]
public class SpeechPlaybackTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task PlaysBorrowedChunksUntilEndOrCancellation(bool interrupt)
    {
        if (OperatingSystem.IsWindows() == false)
            Assert.Ignore("需要 Windows 播放设备。");

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        SpeechService speech = new(null!, new StreamingModel(), NullLogger<SpeechService>.Instance);
        List<string> events = new();
        List<float[]> chunks = new();
        speech.AudioStarted += () => events.Add("start");
        speech.AudioPlaying += context => {
            events.Add("pcm");
            chunks.Add(context.Pcm);
            if (interrupt) timeout.Cancel();
        };
        speech.AudioStopped += () => events.Add("stop");

        await speech.Speak(Context(CallMode.Content), timeout.Token).WaitAsync(TimeSpan.FromSeconds(10));
        await speech.Speak(Context(CallMode.Closing), timeout.Token).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(events.FirstOrDefault(), Is.EqualTo("start"));
        Assert.That(events.Last(), Is.EqualTo("stop"));
        Assert.That(speech.IsSpeaking, Is.False);
        Assert.That(chunks, Has.Count.EqualTo(interrupt ? 1 : 4));
        Assert.That(chunks[0][0], Is.EqualTo(.02f));
        if (interrupt == false) Assert.That(chunks[2][0], Is.EqualTo(-.02f));
    }

    [Test]
    public async Task StartsPlaybackBeforeRestOfSentenceReady()
    {
        if (OperatingSystem.IsWindows() == false)
            Assert.Ignore("需要 Windows 播放设备。");

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        GatedModel model = new(4000);
        SpeechService speech = new(null!, model, NullLogger<SpeechService>.Instance);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource firstPlaying = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        object gate = new();
        List<string> timeline = new();
        void Record(string item)
        {
            lock (gate) timeline.Add(item);
        }

        speech.AudioStarted += () => {
            Record("start");
            started.TrySetResult();
        };
        speech.AudioPlaying += _ => {
            Record("pcm");
            firstPlaying.TrySetResult();
        };
        speech.AudioStopped += () => {
            Record("stop");
            stopped.TrySetResult();
        };

        Task speak = speech.Speak(Context(CallMode.Content), timeout.Token);
        await speak.WaitAsync(TimeSpan.FromSeconds(3));
        Record("subtitle");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await firstPlaying.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await model.RestRequested.Task.WaitAsync(TimeSpan.FromSeconds(3));
        bool stoppedBeforeRelease = stopped.Task.IsCompleted;

        model.Release.TrySetResult();
        await speech.Speak(Context(CallMode.Closing), timeout.Token).WaitAsync(TimeSpan.FromSeconds(3));
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(3));

        List<string> result;
        lock (gate) result = [.. timeline];
        Assert.That(stoppedBeforeRelease, Is.False);
        Assert.That(result[result.IndexOf("start") + 1], Is.EqualTo("pcm"));
        Assert.That(result.IndexOf("subtitle"), Is.LessThan(result.IndexOf("stop")));
    }

    [Test]
    public async Task PlaysMultipleSentencesAcrossChunks()
    {
        if (OperatingSystem.IsWindows() == false)
            Assert.Ignore("需要 Windows 播放设备。");

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        SequenceModel model = new();
        SpeechService speech = new(null!, model, NullLogger<SpeechService>.Instance);
        object gate = new();
        List<string> timeline = new();
        void Record(string item)
        {
            lock (gate) timeline.Add(item);
        }

        speech.AudioStarted += () => Record("start");
        speech.AudioPlaying += context => Record(context.Pcm[0] == .03f ? "pcm:second" : "pcm:first");
        speech.AudioStopped += () => Record("stop");

        Task first = speech.Speak(Context("第一句", CallMode.Content), timeout.Token);
        await first.WaitAsync(TimeSpan.FromSeconds(3));
        Record("subtitle:first");
        Task second = speech.Speak(Context("第二句", CallMode.Content), timeout.Token);
        await model.SecondRequested.Task.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(second.IsCompleted, Is.False);
        await second.WaitAsync(TimeSpan.FromSeconds(3));
        Record("subtitle:second");
        await speech.Speak(Context(CallMode.Closing), timeout.Token).WaitAsync(TimeSpan.FromSeconds(3));

        List<string> result;
        lock (gate) result = [.. timeline];
        Assert.That(speech.IsSpeaking, Is.False);
        Assert.That(result.FindAll(item => item == "start"), Has.Count.EqualTo(2));
        Assert.That(result.FindAll(item => item == "stop"), Has.Count.EqualTo(2));
        Assert.That(result.FindAll(item => item == "pcm:first"), Has.Count.EqualTo(4));
        Assert.That(result.FindAll(item => item == "pcm:second"), Has.Count.EqualTo(2));
        Assert.That(result.IndexOf("subtitle:first"), Is.LessThan(result.IndexOf("stop")));
        Assert.That(result.IndexOf("subtitle:second"), Is.LessThan(result.LastIndexOf("stop")));
        Assert.That(result[result.IndexOf("start") + 1], Is.EqualTo("pcm:first"));
    }

    [Test]
    public async Task PrefetchesNextChunkWhilePlaybackUsesOutputBuffer()
    {
        if (OperatingSystem.IsWindows() == false)
            Assert.Ignore("需要 Windows 播放设备。");

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        GatedModel model = new(40000);
        SpeechService speech = new(null!, model, NullLogger<SpeechService>.Instance);

        Task speak = speech.Speak(Context(CallMode.Content), timeout.Token);
        await model.RestRequested.Task.WaitAsync(TimeSpan.FromMilliseconds(800));
        Assert.That(model.RestRequested.Task.IsCompleted, Is.True);

        timeout.Cancel();
        await speak.WaitAsync(TimeSpan.FromSeconds(3));
        await speech.Speak(Context(CallMode.Closing), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Test]
    public async Task QueuesNextSentenceWhilePreviousPlays()
    {
        if (OperatingSystem.IsWindows() == false)
            Assert.Ignore("需要 Windows 播放设备。");

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        RecordingModel model = new();
        SpeechService speech = new(null!, model, NullLogger<SpeechService>.Instance);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int startedCount = 0;
        int stoppedCount = 0;
        speech.AudioStarted += () => {
            Interlocked.Increment(ref startedCount);
            started.TrySetResult();
        };
        speech.AudioStopped += () => Interlocked.Increment(ref stoppedCount);

        Task first = speech.Speak(Context("第一句", CallMode.Content), timeout.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await first.WaitAsync(TimeSpan.FromSeconds(3));
        Task second = speech.Speak(Context("第二句", CallMode.Content), timeout.Token);
        await model.SecondRequested.Task.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(second.IsCompleted, Is.False);

        timeout.Cancel();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(3));
        await speech.Speak(Context(CallMode.Closing), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.That(speech.IsSpeaking, Is.False);
        Assert.That(stoppedCount, Is.EqualTo(startedCount));
    }

    sealed class StreamingModel : ISpeechModel
    {
        public int SampleRate => 16000;

        public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            float[] buffer = new float[4000];
            Array.Fill(buffer, .02f);
            yield return buffer;
            await Task.Delay(25, cancellationToken);
            Array.Fill(buffer, -.02f);
            yield return buffer;
            Array.Clear(buffer);
        }
    }

    sealed class GatedModel(int firstSamples) : ISpeechModel
    {
        public int SampleRate => 16000;
        public TaskCompletionSource RestRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            float[] buffer = new float[firstSamples];
            Array.Fill(buffer, .02f);
            yield return buffer;
            RestRequested.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            Array.Fill(buffer, -.02f);
            yield return buffer.AsMemory(0, 2000);
        }
    }

    sealed class RecordingModel : ISpeechModel
    {
        public int SampleRate => 16000;
        public TaskCompletionSource SecondRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            float[] buffer = new float[text == "第一句" ? 40000 : 2000];
            Array.Fill(buffer, .02f);
            if (text == "第一句")
            {
                yield return buffer;
                yield break;
            }
            SecondRequested.TrySetResult();
            yield return buffer;
        }
    }

    sealed class SequenceModel : ISpeechModel
    {
        public int SampleRate => 16000;
        public TaskCompletionSource SecondRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            bool second = text == "第二句";
            if (second) SecondRequested.TrySetResult();
            float[] buffer = new float[second ? 4000 : 8000];
            Array.Fill(buffer, second ? .03f : .02f);
            yield return buffer;
            await Task.CompletedTask;
        }
    }

    static XmlExecutorContext Context(CallMode mode) => new() {
        Content = "测试", CallMode = mode, Parameters = ImmutableDictionary<string, string>.Empty, CallChain = ["Speak"]
    };

    static XmlExecutorContext Context(string content, CallMode mode) => new() {
        Content = content, CallMode = mode, Parameters = ImmutableDictionary<string, string>.Empty, CallChain = ["Speak"]
    };
}
