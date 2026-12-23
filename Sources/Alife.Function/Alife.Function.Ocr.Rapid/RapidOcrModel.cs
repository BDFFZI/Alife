using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Alife.Function.Vision;
using RapidOcrNet;
using SkiaSharp;

namespace Alife.Function.Ocr.Rapid;

[Module("RapidOCR 文字识别",
    "基于 PaddleOCR ONNX 的本地文字识别，支持中英文，Windows 与 Android 通用。",
    defaultCategory: "Alife 官方/模型接入/文字识别")]
public sealed class RapidOcrModel(IAlifeApplication alifeApplication) : ChatBehaviour, IOcrModel
{
    public async Task<string> RecognizeAsync(byte[] image, CancellationToken cancellationToken = default)
    {
        using SKBitmap decoded = SKBitmap.Decode(image)
            ?? throw new InvalidDataException("OCR 图片解码失败");
        using SKBitmap bitmap = decoded.ColorType is SKColorType.Bgra8888 or SKColorType.Gray8
            ? decoded.Copy()
            : decoded.Copy(SKColorType.Bgra8888);
        await ocrGate.WaitAsync(cancellationToken);
        try
        {
            return rapidOcr.Detect(bitmap, RapidOcrOptions.Default, cancellationToken).StrRes.Trim();
        }
        finally
        {
            ocrGate.Release();
        }
    }

    const string ModelId = "RapidAI/RapidOCR";
    const string DetModelFile = "onnx/PP-OCRv5/det/ch_PP-OCRv5_det_mobile.onnx";
    const string ClsModelFile = "onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx";
    const string RecModelFile = "onnx/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile.onnx";
    const string KeysFile = "paddle/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile/ppocrv5_dict.txt";

    readonly SemaphoreSlim ocrGate = new(1, 1);
    RapidOcr rapidOcr = null!;

    protected override async Task OnAwake()
    {
        string detPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, DetModelFile, Progress, DestroyCancellationToken);
        string clsPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, ClsModelFile, Progress, DestroyCancellationToken);
        string recPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, RecModelFile, Progress, DestroyCancellationToken);
        string keysPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, KeysFile, Progress, DestroyCancellationToken);

        Progress?.Report(("正在加载 RapidOCR 文字识别模型", null));
        RapidOcr instance = new();
        try
        {
            instance.InitModels(detPath, clsPath, recPath, keysPath);
        }
        catch
        {
            instance.Dispose();
            throw;
        }
        rapidOcr = instance;
    }

    protected override Task OnDestroy()
    {
        rapidOcr.Dispose();
        ocrGate.Dispose();
        return Task.CompletedTask;
    }
}
