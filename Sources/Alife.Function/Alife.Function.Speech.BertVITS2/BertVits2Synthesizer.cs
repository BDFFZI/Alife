using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
#if ANDROID
using System.Numerics;
using System.Runtime.InteropServices;
#endif
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;

namespace Alife.Function.Speech.BertVITS2;

public sealed class BertVits2Synthesizer : ISpeechModel, IAsyncDisposable
{
    public static IReadOnlyList<string> Speakers { get; } = [
        "芭芭拉", "八重神子", "达达利亚", "法露珊", "芙宁娜", "枫原万叶", "甘雨", "胡桃", "可莉", "刻晴",
        "雷电将军", "丽莎", "纳西妲", "妮露", "凝光", "派蒙", "琴", "神里绫华", "宵宫", "钟离"
    ];

    public int SampleRate => 44100;
    public int SpeakerId { get; set; }

    public static async Task<BertVits2Synthesizer> LoadAsync(ILogger logger,
        IProgress<(string Step, float? Fraction)>? progress, CancellationToken lifetimeToken)
    {
        string directory = Path.Combine(AlifePath.RuntimeFolderPath, ModelName, "onnx");
        await ModelGate.WaitAsync(lifetimeToken);
        try
        {
            if (shared == null)
            {
                string[] missing = Files.Where(name => File.Exists(Path.Combine(directory, name)) == false).ToArray();
                if (missing.Length > 0) await DownloadAsync(missing);
                progress?.Report(("正在加载 Bert-VITS2", null));
                shared = await RunInferenceAsync(() => new Model(directory, lifetimeToken), lifetimeToken);
            }
            users++;
            return new BertVits2Synthesizer(shared, lifetimeToken);
        }
        finally { ModelGate.Release(); }

        async Task DownloadAsync(string[] missing)
        {
            string staging = Path.Combine(directory, ".download-" + Guid.NewGuid().ToString("N"));
            string package = Path.Combine(staging, "model.zip");
            try
            {
                progress?.Report(("正在连接 Bert-VITS2 模型下载源", null));
                await AlifeUtility.DownloadFileAsync(ModelUrl, package,
                    AlifeUtility.CreateDownloadReporter(ModelName, progress, message => logger.LogInformation("{Message}", message)),
                    TimeSpan.FromMinutes(30), lifetimeToken);
                progress?.Report(("正在解压 Bert-VITS2 模型", null));
                using ZipArchive archive = ZipFile.OpenRead(package);
                foreach (string name in missing)
                {
                    ZipArchiveEntry entry = archive.GetEntry($"{ModelName}/onnx/{name}")
                        ?? throw new InvalidDataException($"Bert-VITS2 模型包缺少 {name}");
                    await entry.ExtractToFileAsync(Path.Combine(staging, name), lifetimeToken);
                }
                lifetimeToken.ThrowIfCancellationRequested();
                foreach (string name in missing) File.Move(Path.Combine(staging, name), Path.Combine(directory, name));
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
        }
    }

    public IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text, CancellationToken cancellationToken = default)
        => GenerateSpeechAsync(text, SpeakerId, cancellationToken);

    internal async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text, int speaker,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        if ((uint)speaker >= Speakers.Count) throw new ArgumentOutOfRangeException(nameof(SpeakerId));
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetimeToken);
        CancellationToken token = lifetime.Token;
        await streamGate.WaitAsync(token);
        bool admitted = false;
        try
        {
            ObjectDisposedException.ThrowIf(model == null, this);
            await SynthesisSlots.WaitAsync(token);
            admitted = true;
            using RunOptions options = new();
            using CancellationTokenRegistration registration = token.Register(() => options.Terminate = true);
            float[] block = new float[Channels * (ChunkFrames + 2 * ContextFrames)];
            float[] output = new float[ChunkFrames * SamplesPerFrame];
            foreach (string sentence in model.Pronunciation.Split(text))
            {
                using IDisposableReadOnlyCollection<OrtValue> acoustic = await RunAsync(() => model.Encode(sentence, speaker, options));
                OrtValue latent = acoustic[0];
                int frames = checked((int)latent.GetTensorTypeAndShape().Shape[2]);
                for (int offset = 0; offset < frames; offset += ChunkFrames)
                {
                    int count = Math.Min(ChunkFrames, frames - offset);
                    int start = Math.Max(0, offset - ContextFrames);
                    int width = Math.Min(frames, offset + count + ContextFrames) - start;
                    int skip = (offset - start) * SamplesPerFrame;
                    int length = count * SamplesPerFrame;
                    int produced = await RunAsync(() => {
                        // 保留两侧卷积上下文，只交付本块中心，避免分块接缝。
                        ReadOnlySpan<float> source = latent.GetTensorDataAsSpan<float>();
                        for (int channel = 0; channel < Channels; channel++)
                            source.Slice(channel * frames + start, width).CopyTo(block.AsSpan(channel * width));
                        using OrtValue input = OrtValue.CreateTensorValueFromMemory(block, [1, Channels, width]);
                        using IDisposableReadOnlyCollection<OrtValue> decoded = model.Decoder.Run(options,
                            ["latent", "speaker"], [input, acoustic[1]], ["audio"]);
                        decoded[0].GetTensorDataAsSpan<float>().Slice(skip, length).CopyTo(output);
                        return length;
                    });
                    token.ThrowIfCancellationRequested();
                    yield return output.AsMemory(0, produced);
                }
            }

            async Task<T> RunAsync<T>(Func<T> run)
            {
                try { return await RunInferenceAsync(run, token); }
                catch (OnnxRuntimeException) when (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException(token);
                }
            }
        }
        finally
        {
            if (admitted) SynthesisSlots.Release();
            streamGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await streamGate.WaitAsync();
        try
        {
            if (model == null) return;
            await ModelGate.WaitAsync();
            try
            {
                if (--users == 0)
                {
                    shared = null;
                    model.Dispose();
                }
                model = null;
            }
            finally { ModelGate.Release(); }
        }
        finally { streamGate.Release(); }
    }

    const int Channels = 192;
    const int ChunkFrames = 80;
    const int ContextFrames = 13;
    const int SamplesPerFrame = 512;
    const string ModelName = "Bert-VITS2";
    const string ModelUrl = "https://github.com/BDFFZI/Alife.OfficialPluginStorage/releases/download/Bert-VITS2-ONNX/Bert-VITS2-ONNX-dual.zip";
#if ANDROID
    const string DecoderFile = "decoder-fp16.onnx";
#else
    const string DecoderFile = "decoder.onnx";
#endif
    static readonly string[] Files = ["text22-int8.onnx", "features20.onnx", DecoderFile, "pronunciation.txt"];
    static readonly SemaphoreSlim ModelGate = new(1, 1);
    // 限制同时生成的语音流，避免过多角色争用 CPU 使每一路播放都断续。
    static readonly SemaphoreSlim SynthesisSlots = new(3, 3);
    static Model? shared;
    static int users;

#if ANDROID
    const int InferenceThreads = 4;
    static readonly ulong PerformanceCores = GetPerformanceCores();

    [DllImport("libc", EntryPoint = "sched_getaffinity")]
    static extern int GetAffinity(int thread, nuint size, out ulong mask);

    [DllImport("libc", EntryPoint = "sched_setaffinity", SetLastError = true)]
    static extern int SetAffinity(int thread, nuint size, in ulong mask);

    static ulong GetPerformanceCores()
    {
        if (GetAffinity(0, sizeof(ulong), out ulong allowed) != 0 || BitOperations.PopCount(allowed) <= InferenceThreads)
            return 0;
        try
        {
            int[] capacities = new int[BitOperations.Log2(allowed) + 1];
            int maximum = 0;
            for (int i = 0; i < capacities.Length; i++)
            {
                if ((allowed & (1UL << i)) == 0) continue;
                string path = $"/sys/devices/system/cpu/cpu{i}/cpu_capacity";
                if (int.TryParse(File.ReadAllText(path), out capacities[i]) == false) return 0;
                maximum = Math.Max(maximum, capacities[i]);
            }
            int minimumCapacity = (maximum * 3 + 3) / 4;
            ulong selected = 0;
            for (int i = 0; i < capacities.Length; i++)
                if (capacities[i] >= minimumCapacity) selected |= 1UL << i;
            return BitOperations.PopCount(selected) >= InferenceThreads && selected != allowed ? selected : 0;
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }
#endif

    static Task<T> RunInferenceAsync<T>(Func<T> run, CancellationToken token)
    {
#if ANDROID
        return Task.Run(() => {
            if (PerformanceCores == 0 || GetAffinity(0, sizeof(ulong), out ulong original) != 0 ||
                (original & PerformanceCores) != PerformanceCores || SetAffinity(0, sizeof(ulong), PerformanceCores) != 0)
                return run();
            try { return run(); }
            finally
            {
                if (SetAffinity(0, sizeof(ulong), original) != 0)
                    AlifeLog.LogWarning($"Bert-VITS2 无法恢复推理线程的 CPU 亲和性，错误码：{Marshal.GetLastPInvokeError()}");
            }
        }, token);
#else
        return Task.Run(run, token);
#endif
    }

    readonly CancellationToken lifetimeToken;
    readonly SemaphoreSlim streamGate = new(1, 1);
    Model? model;

    BertVits2Synthesizer(Model model, CancellationToken lifetimeToken)
    {
        this.model = model;
        this.lifetimeToken = lifetimeToken;
    }

    sealed class Model : IDisposable
    {
        public ChinesePronunciation Pronunciation { get; }
        public InferenceSession Decoder { get; }

        public Model(string directory, CancellationToken token)
        {
            try
            {
                Pronunciation = new ChinesePronunciation(Path.Combine(directory, Files[3]));
                using SessionOptions options = new() {
#if ANDROID
                    IntraOpNumThreads = Math.Min(InferenceThreads, Environment.ProcessorCount),
                    EnableCpuMemArena = true
#else
                    IntraOpNumThreads = Math.Min(8, Environment.ProcessorCount),
                    EnableCpuMemArena = false
#endif
                };
                encoder = Load(Files[0]);
                features = Load(Files[1]);
                Decoder = Load(Files[2]);

                InferenceSession Load(string file)
                {
                    token.ThrowIfCancellationRequested();
                    return new InferenceSession(Path.Combine(directory, file), options);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Decoder?.Dispose();
            features?.Dispose();
            encoder?.Dispose();
        }

        public IDisposableReadOnlyCollection<OrtValue> Encode(string sentence, int speaker, RunOptions options)
        {
            (long[] tokens, long[] phones, long[] tones, int[] counts) = Pronunciation.Encode(sentence);
            using OrtValue ids = OrtValue.CreateTensorValueFromMemory(tokens, [1, tokens.Length]);
            using IDisposableReadOnlyCollection<OrtValue> hidden = encoder.Run(options, ["input_ids"], [ids], ["features"]);
            ReadOnlySpan<float> states = hidden[0].GetTensorDataAsSpan<float>();
            int length = phones.Length;
            float[] expanded = new float[1024 * length];
            for (int channel = 0; channel < 1024; channel++)
            {
                int position = channel * length;
                for (int i = 0; i < counts.Length; i++)
                {
                    expanded.AsSpan(position, counts[i]).Fill(states[i * 1024 + channel]);
                    position += counts[i];
                }
            }
            using OrtValue x = OrtValue.CreateTensorValueFromMemory(phones, [1, length]);
            using OrtValue tone = OrtValue.CreateTensorValueFromMemory(tones, [1, length]);
            using OrtValue voice = OrtValue.CreateTensorValueFromMemory(new long[] { speaker }, [1]);
            using OrtValue bert = OrtValue.CreateTensorValueFromMemory(expanded, [1, 1024, length]);
            return features.Run(options, ["x", "tone", "speaker", "bert"], [x, tone, voice, bert], ["latent", "g"]);
        }

        readonly InferenceSession encoder;
        readonly InferenceSession features;
    }
}
