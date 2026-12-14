using System.Threading;
using System.Threading.Tasks;

namespace Alife.Function.Vision;

/// <summary>文字识别模型契约，支持本地引擎或在线服务。</summary>
public interface IOcrModel
{
    /// <summary>识别图片中的文字，返回按行拼接的文本。</summary>
    Task<string> RecognizeAsync(byte[] image, CancellationToken cancellationToken = default);
}
