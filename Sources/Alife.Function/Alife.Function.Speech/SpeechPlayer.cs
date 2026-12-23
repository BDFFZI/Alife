using System;
using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.Speech;

sealed partial class SpeechPlayer : IDisposable
{
    public async Task WaitUntilAsync(long frame, CancellationToken token)
    {
        while (Position < frame)
            await Task.Delay(5, token);
    }

    public partial ValueTask<long> WriteAsync(float[] samples, int count, CancellationToken token);
    public partial Task DrainAsync(long end, CancellationToken token);
    public partial void Dispose();

    private partial long Position { get; }
}
