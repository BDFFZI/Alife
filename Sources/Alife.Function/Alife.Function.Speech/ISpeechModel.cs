using System;
using System.Collections.Generic;
using System.Threading;

namespace Alife.Function.Speech;

public interface ISpeechModel
{
    /// <summary>模型激活期间固定的单声道 PCM 采样率，单位 Hz。</summary>
    int SampleRate { get; }

    /// <summary>
    /// 依次提供 [-1, 1] 的单声道采样。每块只在请求下一块或释放枚举器之前有效。
    /// 非流式模型可以一次返回整句，空文本不产生数据。
    /// </summary>
    IAsyncEnumerable<ReadOnlyMemory<float>> GenerateSpeechAsync(string text, CancellationToken cancellationToken = default);
}
