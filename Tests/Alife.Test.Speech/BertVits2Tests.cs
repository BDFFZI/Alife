using Alife.Foundation;
using Alife.Function.Speech;
using Alife.Function.Speech.BertVITS2;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NAudio.Wave;

namespace Alife.Test.Speech;

[TestFixture]
[NonParallelizable]
public class BertVits2Tests
{
    [OneTimeSetUp]
    public async Task Initialize()
    {
        if (File.Exists(PronunciationPath) == false)
            Assert.Ignore("请先安装 Bert-VITS2 模型包。");
        Directory.CreateDirectory(paths.TempFolderPath);
        using ServiceProvider services = new ServiceCollection().AddSingleton<IAlifeFoundation>(paths).BuildServiceProvider();
        services.InitAlifeFoundation();
        await model.AwakeAsync(default);
        Assert.That(model.IsAwaked, Is.True);
    }

    [OneTimeTearDown]
    public async Task Cleanup() => await model.DisposeAsync();

    [Test]
    public void UsesOriginalBertTokenIds()
    {
        string[] phrase = File.ReadLines(PronunciationPath).Single(line => line.StartsWith("你好 ", StringComparison.Ordinal)).Split(' ');
        Assert.That(phrase[1], Is.EqualTo("872"));
        Assert.That(phrase[5], Is.EqualTo("1962"));
    }

    [TestCase(15, "主人，我是真央。今天想和我一起去哪里玩呀？")]
    [TestCase(6, "主人，我是拉菲。我只睡了一只眼睛，另一只在陪你呢。")]
    public async Task SynthesizesPreset(int speaker, string text)
    {
        model.Configuration.SpeakerId = speaker;
        string audio = await model.EncodeWaveBase64Async(text, CancellationToken.None);
        byte[] wav = Convert.FromBase64String(audio);
        using MemoryStream stream = new(wav);
        using WaveFileReader reader = new(stream);
        Assert.That(reader.WaveFormat.SampleRate, Is.EqualTo(44100));
        Assert.That(reader.TotalTime.TotalSeconds, Is.GreaterThan(1));
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"preset-{speaker}.wav");
        await File.WriteAllBytesAsync(path, wav);
        TestContext.AddTestAttachment(path);
    }

    [Test]
    public async Task AnotherSpeakerCanStreamAndCancelWhileFirstIsPaused()
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        model.Configuration.SpeakerId = 15;
        await using IAsyncEnumerator<ReadOnlyMemory<float>> first =
            model.GenerateSpeechAsync("听，窗外是不是有一只小猫在叫？", timeout.Token).GetAsyncEnumerator();
        Assert.That(await first.MoveNextAsync(), Is.True);
        float[] saved = first.Current.ToArray();

        using CancellationTokenSource otherLifetime = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        await using (BertVits2Synthesizer other = await BertVits2Synthesizer.LoadAsync(NullLogger.Instance, null, otherLifetime.Token))
        {
            other.SpeakerId = 6;
            await using IAsyncEnumerator<ReadOnlyMemory<float>> second =
                other.GenerateSpeechAsync("听见了，声音是从窗台传来的。").GetAsyncEnumerator();
            Assert.That(await second.MoveNextAsync(), Is.True);
            Assert.That(second.Current.ToArray(), Is.Not.EqualTo(saved));
            Assert.That(first.Current.ToArray(), Is.EqualTo(saved));
            otherLifetime.Cancel();
            Assert.CatchAsync<OperationCanceledException>(async () => await second.MoveNextAsync());
        }

        Assert.That(await first.MoveNextAsync(), Is.True);
    }

    [Test]
    public async Task CancellingQueuedSpeakerDoesNotBlockNextSpeaker()
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        await using BertVits2Synthesizer second = await Load();
        await using BertVits2Synthesizer third = await Load();
        await using BertVits2Synthesizer fourth = await Load();
        const string text = "今天的天气真不错，我们一起出去走走吧。";
        await using IAsyncEnumerator<ReadOnlyMemory<float>> firstStream = model.GenerateSpeechAsync(text, timeout.Token).GetAsyncEnumerator();
        await using IAsyncEnumerator<ReadOnlyMemory<float>> secondStream = second.GenerateSpeechAsync(text).GetAsyncEnumerator();
        await using (IAsyncEnumerator<ReadOnlyMemory<float>> thirdStream = third.GenerateSpeechAsync(text).GetAsyncEnumerator())
        {
            bool[] started = await Task.WhenAll(firstStream.MoveNextAsync().AsTask(), secondStream.MoveNextAsync().AsTask(),
                thirdStream.MoveNextAsync().AsTask());
            Assert.That(started, Is.All.True);
            using CancellationTokenSource cancel = new();
            await using IAsyncEnumerator<ReadOnlyMemory<float>> queued = fourth.GenerateSpeechAsync(text, cancel.Token).GetAsyncEnumerator();
            Task<bool> waiting = queued.MoveNextAsync().AsTask();
            bool wasQueued = waiting.IsCompleted == false;
            cancel.Cancel();
            Assert.CatchAsync<OperationCanceledException>(async () => await waiting);
            Assert.That(wasQueued, Is.True);
        }
        await using IAsyncEnumerator<ReadOnlyMemory<float>> next = fourth.GenerateSpeechAsync(text).GetAsyncEnumerator();
        Assert.That(await next.MoveNextAsync(), Is.True);

        Task<BertVits2Synthesizer> Load() => BertVits2Synthesizer.LoadAsync(NullLogger.Instance, null, timeout.Token);
    }

    [Test]
    public async Task CancelsBetweenChunks()
    {
        using CancellationTokenSource cancellation = new();
        await using IAsyncEnumerator<ReadOnlyMemory<float>> audio =
            model.GenerateSpeechAsync("旅行者，你终于回来啦！", cancellation.Token).GetAsyncEnumerator();
        Assert.That(await audio.MoveNextAsync(), Is.True);
        Assert.That(audio.Current.Length, Is.EqualTo(80 * 512));
        cancellation.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () => await audio.MoveNextAsync());
    }

    sealed class TestPaths : IAlifeFoundation
    {
        public string AppVersion => "1.0.0";
        public string RuntimeFolderPath => Path.GetFullPath("../../../../Runtime", AppContext.BaseDirectory);
        public string TempFolderPath { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        public string StorageFolderPath => TempFolderPath;
    }

    readonly TestPaths paths = new();
    readonly BertVits2SpeechModel model = new(NullLogger<BertVits2SpeechModel>.Instance) { Configuration = new() };

    string PronunciationPath => Path.Combine(paths.RuntimeFolderPath, "Bert-VITS2", "onnx", "pronunciation.txt");
}
