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

    static XmlExecutorContext Context(CallMode mode) => new() {
        Content = "测试", CallMode = mode, Parameters = ImmutableDictionary<string, string>.Empty, CallChain = ["Speak"]
    };
}
