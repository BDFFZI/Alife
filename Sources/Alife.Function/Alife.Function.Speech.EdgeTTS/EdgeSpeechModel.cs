using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using Alife.Client;
using Alife.Framework;
using Alife.Function.AIModelUtility;

namespace Alife.Function.Speech.EdgeTTS;

[Module("Edge语音合成",
    "基于Edge-TTS的在线语音合成引擎",
    defaultCategory: "Alife 官方/模型接入/语音模型",
    EditorUI = typeof(EdgeSpeechModelUI))]
public class EdgeSpeechModel(IAlifeApplication alifeApplication) :
    ISpeechModel,
    IConfigurable<EdgeSpeechModelConfig>
{
    public EdgeSpeechModelConfig Configuration { get; set; } = null!;

    public int SampleRate => 24000;

    public async IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        cancellationToken.ThrowIfCancellationRequested();
        await using PythonPipeProcess pipe = new(alifeApplication, "edge_tts", Script);
        await pipe.StartAsync(cancellationToken);
        byte[] mp3 = await pipe.InvokeAsync<byte[]>("synthesize", cancellationToken, text, Configuration.VoiceTone);
        using MemoryStream input = new(mp3);
        using NLayer.MpegFile audio = new(input);
        if (audio.SampleRate != SampleRate || audio.Channels != 1)
            throw new InvalidDataException("EdgeTTS 应输出 24kHz 单声道 MP3。");
        float[] buffer = new float[SampleRate / 10];
        int count;
        while ((count = audio.ReadSamples(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return buffer.AsMemory(0, count);
        }
    }

    const string Script = """
        import asyncio, base64
        import aiohttp
        from aiohttp.resolver import ThreadedResolver
        from edge_tts import Communicate

        async def generate(text, voice):
            async with aiohttp.TCPConnector(resolver=ThreadedResolver()) as connector:
                audio = bytearray()
                async for chunk in Communicate(text, voice, connector=connector).stream():
                    if chunk["type"] == "audio":
                        audio.extend(chunk["data"])
                return base64.b64encode(audio).decode("ascii")

        def synthesize(text, voice):
            return asyncio.run(generate(text, voice))
        """;
}
