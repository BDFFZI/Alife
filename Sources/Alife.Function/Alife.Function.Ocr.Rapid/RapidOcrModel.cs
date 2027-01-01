using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Alife.Function.Vision;
using Microsoft.ML.OnnxRuntime;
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
        await OcrGate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(rapidOcr == null, this);
            using SKBitmap decoded = SKBitmap.Decode(image)
                ?? throw new InvalidDataException("OCR 图片解码失败");
            using SKBitmap? converted = decoded.ColorType is SKColorType.Bgra8888 or SKColorType.Gray8
                ? null : decoded.Copy(SKColorType.Bgra8888);
            return rapidOcr.Detect(converted ?? decoded, RapidOcrOptions.Default, cancellationToken).StrRes.Trim();
        }
        finally { OcrGate.Release(); }
    }

    const string ModelId = "RapidAI/RapidOCR";
    const string DetModelFile = "onnx/PP-OCRv5/det/ch_PP-OCRv5_det_mobile.onnx";
    const string ClsModelFile = "onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx";
    const string RecModelFile = "onnx/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile.onnx";
    const string KeysFile = "paddle/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile/ppocrv5_dict.txt";

    static readonly SemaphoreSlim OcrGate = new(1, 1);
    static RapidOcr? shared;
    static int users;
    RapidOcr? rapidOcr;

    protected override async Task OnAwake()
    {
        await OcrGate.WaitAsync(DestroyCancellationToken);
        try
        {
            rapidOcr = shared ??= await LoadAsync();
            users++;
        }
        finally { OcrGate.Release(); }
    }

    protected override async Task OnDestroy()
    {
        await OcrGate.WaitAsync();
        try
        {
            if (rapidOcr == null) return;
            if (--users == 0)
            {
                shared = null;
                rapidOcr.Dispose();
            }
            rapidOcr = null;
        }
        finally { OcrGate.Release(); }
    }

    async Task<RapidOcr> LoadAsync()
    {
        string detPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, DetModelFile, Progress, DestroyCancellationToken);
        string clsPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, ClsModelFile, Progress, DestroyCancellationToken);
        string recPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, RecModelFile, Progress, DestroyCancellationToken);
        string keysPath = await ModelDownloader.EnsureModelExistingAsync(alifeApplication, ModelId, KeysFile, Progress, DestroyCancellationToken);

        Progress?.Report(("正在加载 RapidOCR 文字识别模型", null));
        using SessionOptions options = RapidOcr.GetDefaultSessionOptions();
        // 连续识别小图时，避免各模型的工作线程在等待下一次推理时空转。
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        RapidOcr instance = new();
        try
        {
            instance.InitModels(detPath, clsPath, recPath, keysPath, options);
        }
        catch
        {
            instance.Dispose();
            throw;
        }
        return instance;
    }
}
