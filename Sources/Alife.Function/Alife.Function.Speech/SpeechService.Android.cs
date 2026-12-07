#if ANDROID
using System;
using System.Threading;
using System.Threading.Tasks;
using Alife.Function.AIModelUtility;

namespace Alife.Function.Speech;

public partial class SpeechService
{
    // Android 直接使用进程内 MediaPlayer，无需客户端注入。
    private partial void InitializeAudioPlayer() => audioPlayer = new AndroidSpeechAudioPlayer();

    private partial float[] LoadAudio(string filePath)
        => AudioDecoding.DecodeFileTo16KMonoFloat(filePath);

    private partial Task PlayBufferedAudioAsync(string filePath, CancellationToken cancellationToken) => Task.CompletedTask;
}
#endif
