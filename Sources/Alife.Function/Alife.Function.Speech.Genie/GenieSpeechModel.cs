using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Alife.Foundation;

namespace Alife.Function.Speech.Genie;

[Module("Genie语音合成",
    "基于GPT-SoVITS的本地离线语音合成引擎",
    defaultCategory: "Alife 官方/模型接入/语音模型",
    EditorUI = typeof(GenieSpeechModelUI))]
public class GenieSpeechModel(
    IAlifeApplication alifeApplication
) : ChatBehaviour,
    ISpeechModel,
    IConfigurable<GenieSpeechModelConfig>
{
    public static string RuntimeFolder => Path.Combine(AlifePath.RuntimeFolderPath, "Genie");
    public GenieSpeechModelConfig Configuration { get; set; } = null!;

    public int SampleRate => 32000;

    public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        cancellationToken.ThrowIfCancellationRequested();
        // 取消 Python 管道调用会杀掉常驻模型。打断时只停止等待，下一次调用由管道串行执行。
        byte[] audio = await pythonPipe.InvokeAsync<byte[]>("synthesize", DestroyCancellationToken, text, Configuration.CharacterName)
            .WaitAsync(cancellationToken);
        if (audio.Length == 0) throw new InvalidDataException("Genie 未生成有效音频。");
        float[] buffer = new float[SampleRate / 10];
        for (int offset = 0; offset < audio.Length; offset += buffer.Length * sizeof(short))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(buffer.Length, (audio.Length - offset) / sizeof(short));
            ReadOnlySpan<short> samples = MemoryMarshal.Cast<byte, short>(audio.AsSpan(offset, count * sizeof(short)));
            for (int i = 0; i < count; i++) buffer[i] = samples[i] / 32768f;
            yield return buffer.AsMemory(0, count);
        }
    }

    const string PythonCode =
        """
        import os, json, asyncio, base64

        CHARA_VERSION = "v2ProPlus"
        OFFICIAL_CHARAS = {"feibi", "mika", "thirtyseven"}

        def init(model_path, chara_name, language):
            from huggingface_hub import snapshot_download

            genie_data_dir = os.path.join(model_path, 'GenieData')
            os.environ['GENIE_DATA_DIR'] = genie_data_dir

            hubert_dir = os.path.join(genie_data_dir, 'chinese-hubert-base')
            sv_model = os.path.join(genie_data_dir, 'speaker_encoder.onnx')
            if not os.path.exists(hubert_dir) or not os.path.exists(sv_model):
                print("GenieData 资源不完整，正在从 HuggingFace 下载...", flush=True)
                snapshot_download(
                    repo_id="High-Logic/Genie",
                    repo_type="model",
                    allow_patterns="GenieData/*",
                    local_dir=model_path,
                )

            import genie_tts as genie

            chara_dir = os.path.join(model_path, 'CharacterModels', CHARA_VERSION, chara_name)
            if not os.path.exists(chara_dir):
                if chara_name in OFFICIAL_CHARAS:
                    print(f"角色 '{chara_name}' 本地不存在，从 HuggingFace 下载...", flush=True)
                    snapshot_download(
                        repo_id="High-Logic/Genie",
                        repo_type="model",
                        allow_patterns=f"CharacterModels/{CHARA_VERSION}/{chara_name}/*",
                        local_dir=model_path,
                    )
                else:
                    raise FileNotFoundError(
                        f"角色 '{chara_name}' 不存在于本地，也不是官方预定义角色。"
                        f"请将角色模型放入 {chara_dir}"
                    )

            model_dir = os.path.join(chara_dir, 'tts_models')
            genie.load_character(chara_name, model_dir, language)

            prompt_json = os.path.join(chara_dir, 'prompt_wav.json')
            with open(prompt_json, 'r', encoding='utf-8') as f:
                prompt = json.load(f)['Normal']
            audio_path = os.path.join(chara_dir, 'prompt_wav', prompt['wav'])
            genie.set_reference_audio(chara_name, audio_path, prompt['text'], language)

            print(f"角色 '{chara_name}' 加载成功。", flush=True)
            return "ready"

        async def generate(text, chara_name):
            import genie_tts as genie
            audio = bytearray()
            async for chunk in genie.tts_async(character_name=chara_name, text=text, split_sentence=True):
                audio.extend(chunk)
            return base64.b64encode(audio).decode("ascii")

        def synthesize(text, chara_name):
            return asyncio.run(generate(text, chara_name))
        """;

    PythonPipeProcess pythonPipe = null!;

    protected override async Task OnAwake()
    {
        string charaName = Configuration.CharacterName;
        string language = Configuration.Language;
        pythonPipe = new(alifeApplication, "genie_speech", PythonCode);
        Progress?.Report(("正在启动 Genie 语音服务", null));
        await pythonPipe.StartAsync();
        Progress?.Report(($"正在准备并加载 Genie 声线 · {charaName}", null));
        await pythonPipe.InvokeAsync<string>("init", RuntimeFolder, charaName, language);
    }
    protected override async Task OnDestroy()
    {
        await pythonPipe.DisposeAsync();
    }
}
