using Alife.Function.Speech;
using Alife.Function.Speech.VITS;
using Microsoft.Extensions.Logging.Abstractions;
using NAudio.Wave;

namespace Alife.Test.Speech;

[TestFixture]
public class VitsSpeechTests
{
    [OneTimeSetUp]
    public async Task Initialize()
    {
        string directory = Path.GetFullPath("../../../../Runtime/VITS/onnx", AppContext.BaseDirectory);
        model.Configuration = new VitsSpeechModelConfig { ModelDirectory = directory };
        if (VitsSpeechModel.IsModelReady(model.Configuration) == false)
            Assert.Ignore($"本地 VITS 模型不存在：{directory}");
        await model.AwakeAsync(default);
        Assert.That(model.IsAwaked, Is.True);
    }

    [OneTimeTearDown]
    public async Task Cleanup() => await model.DisposeAsync();

    [TestCase("今天晚上吃什么好呢")]
    [TestCase("よろしく、我叫真央喵！")]
    public async Task GeneratesAudio(string text)
    {
        float[] pcm = await GenerateAsync(text);
        Assert.That(model.SampleRate, Is.Positive);
        Assert.That(pcm.Length, Is.GreaterThan(1000));
        Assert.That(pcm.Any(value => float.IsFinite(value) && Math.Abs(value) > .01f), Is.True);
        Assert.That(await GenerateAsync(text), Is.EqualTo(pcm));
    }

    [Test]
    public async Task EmptyTextHasNoBlocks()
    {
        await foreach (ReadOnlyMemory<float> _ in model.GenerateSpeechAsync(" ")) Assert.Fail();
    }

    [Test]
    public async Task EncodesPresetInMemory()
    {
        Type encoding = model.GetType().GetInterface("ISpeechModel")!.Assembly.GetType("Alife.Function.Speech.SpeechEncoding", true)!;
        Func<string, CancellationToken, Task<string>> encode = encoding.GetMethod(nameof(SpeechEncoding.EncodeWaveBase64Async))!
            .CreateDelegate<Func<string, CancellationToken, Task<string>>>(model);
        string result = await encode("你好呀！", CancellationToken.None);
        using MemoryStream stream = new(Convert.FromBase64String(result));
        using WaveFileReader reader = new(stream);
        Assert.That(reader.WaveFormat.SampleRate, Is.EqualTo(model.SampleRate));
        Assert.That(reader.WaveFormat.Channels, Is.EqualTo(1));
        Assert.That(reader.SampleCount, Is.EqualTo((await GenerateAsync("你好呀！")).Length));
    }

    readonly VitsSpeechModel model = new(NullLogger<VitsSpeechModel>.Instance);

    async Task<float[]> GenerateAsync(string text)
    {
        await using IAsyncEnumerator<ReadOnlyMemory<float>> audio = model.GenerateSpeechAsync(text).GetAsyncEnumerator();
        Assert.That(await audio.MoveNextAsync(), Is.True);
        return audio.Current.ToArray();
    }
}
