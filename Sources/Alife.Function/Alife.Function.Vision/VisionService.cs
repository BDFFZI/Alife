using System;
using System.Collections.Generic;
using System.IO;
using Alife.Foundation;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.AIModelUtility;
using Alife.Function.FunctionCaller;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using SkiaSharp;

namespace Alife.Function.Vision;

public record VisionServiceConfig
{
    //对图片的附加提示词
    public string AppendPrompt { get; set; } = "（请精简的描述一下图片大体内容，避免输出过多的文本，提高分析速度）";
}

[Module("视觉感知",
    "让 AI 能够看到屏幕内容，理解图片，观察世界。",
    defaultCategory: "Alife 官方/交互方式",
    EditorUI = typeof(VisionServiceUI))]
public class VisionService(
    XmlFunctionCaller functionService,
    Interactor<VisionService> interactor,
    IVisionModel? visionModel = null,
    IOcrModel? ocrModel = null) :
    ChatBehaviour,
    IConfigurable<VisionServiceConfig>
{
    public VisionServiceConfig Configuration { get; set; } = null!;

    [XmlFunction(FunctionMode.OneShot)]
    [Description("查询当前可见窗口，及其hwnd和焦点")]
    public async Task QueryWindows()
    {
        IReadOnlyList<ScreenWindow> windows = await ScreenCapture.ListWindowsAsync(DestroyCancellationToken);
        string? foreground = await ScreenCapture.GetForegroundTitleAsync(DestroyCancellationToken);
        List<string> lines = new();
        foreach (ScreenWindow window in windows)
        {
            string mark = window.Title == foreground ? " [前台]" : "";
            lines.Add(
                $"hwnd: {window.Handle} | {window.Title} | ({window.Bounds.Left},{window.Bounds.Top})-({window.Bounds.Right},{window.Bounds.Bottom}){mark}");
        }
        lines.Add("hwnd: -1 | 直接查看全屏内容");
        interactor.Poke($"""
                         【可见窗口列表】
                         {string.Join("\n", lines)}
                         【当前焦点】
                         {foreground ?? "未知"}
                         """);
    }

    /// <summary>
    /// 截取指定窗口或全屏并进行视觉理解，将结果反馈给 AI。
    /// </summary>
    [XmlFunction(FunctionMode.OneShot)]
    [Description("分析指定hwnd的窗口画面")]
    public async Task AnalyseWindowImage(long hwnd, string prompt, int replyCharCount = 64)
    {
        string screenshotPath = await CaptureAsync(hwnd);

        //获取深度识别结果
        prompt += Configuration.AppendPrompt;
        if (hwnd == -1)
            prompt += $"（这是一张屏幕截图，当前焦点窗口为{await ScreenCapture.GetForegroundTitleAsync(DestroyCancellationToken) ?? "未知"}）";
        (string deepVisionResult, ImageContent? image) = await QueryVisionAsync(screenshotPath, prompt, replyCharCount);
        if (hwnd == -1)
        {
            interactor.Poke(CreateMessage($"""
                                          屏幕分析结果
                                          深度视觉：{deepVisionResult}
                                          """, image));
        }
        else
        {
            await PokeImageAnalysisAsync("窗口分析结果", screenshotPath, deepVisionResult, image);
        }
    }

    /// <summary>
    /// 截取指定窗口或全屏的屏幕截图，保存到本地并返回路径。
    /// </summary>
    [XmlFunction(FunctionMode.OneShot)]
    [Description("不分析画面，仅保存窗口截图")]
    public async Task SaveWindowImage(long hwnd)
    {
        string screenshotPath = await CaptureAsync(hwnd);
        interactor.Poke($"""
                         截图已保存到：{screenshotPath}
                         """);
    }

    /// <summary>
    /// 分析指定路径的图片。
    /// </summary>
    [XmlFunction(FunctionMode.OneShot)]
    public async Task AnalyseImage(
        string pathOrUrl, string prompt, int replyLength = 64)
    {
        // 处理网络图片
        if (pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            string downloaded = $"{AlifePath.TempFolderPath}/vision_download_{Guid.NewGuid():N}.png";
            await AlifeUtility.DownloadFileAsync(pathOrUrl, downloaded);
            pathOrUrl = downloaded;
        }
        prompt += Configuration.AppendPrompt;
        (string deepVisionResult, ImageContent? image) = await QueryVisionAsync(pathOrUrl, prompt, replyLength);
        await PokeImageAnalysisAsync("图片分析结果", pathOrUrl, deepVisionResult, image);
    }

    public async Task LookImage(string pathOrUrl, string prompt, int replyLength = 64)
    {
        await AnalyseImage(pathOrUrl, prompt, replyLength);
    }

    protected override Task OnAwake()
    {
        XmlHandler xmlHandler = new(this) {
            Description =
                $"""
                 此服务让你拥有视觉感知能力，例如：
                 1. 通过{nameof(QueryWindows)}+{nameof(AnalyseWindowImage)}实现看屏幕
                 2. 将图片链接或地址，传入{nameof(AnalyseImage)}，实现图像分析
                 """
        };
        functionService.RegisterHandler(xmlHandler, cancellationToken: DestroyCancellationToken);
        return Task.CompletedTask;
    }

    async Task<(string Result, ImageContent? Image)> QueryVisionAsync(string imagePath, string prompt, int replyCharCount)
    {
        using CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(DestroyCancellationToken);
        cancellationTokenSource.CancelAfter(TimeSpan.FromSeconds(30));
        if (visionModel != null)
        {
            return (
                await visionModel.QueryAsync(
                    imagePath,
                    prompt,
                    replyCharCount,
                    cancellationToken: cancellationTokenSource.Token) + "（内容不一定准确仅供参考）",
                null);
        }
        byte[] data = await File.ReadAllBytesAsync(imagePath, DestroyCancellationToken);
        return ("已通过多模态推送", new ImageContent(data, ImageMimeDetection.Detect(imagePath, data)));
    }

    async Task PokeImageAnalysisAsync(string title, string imagePath, string deepVisionResult, ImageContent? image)
    {
        interactor.Poke(CreateMessage($"""
                                      {title}
                                      文字识别：{await OcrAsync(imagePath)}
                                      深度视觉：{deepVisionResult}
                                      """, image));
    }

    static ChatMessageContent CreateMessage(string text, ImageContent? image)
    {
        ChatMessageContent message = new(AuthorRole.User, text);
        if (image != null)
            message.Items.Add(image);
        return message;
    }

    async Task<string> CaptureAsync(long hwnd)
    {
        using SKBitmap bitmap = await ScreenCapture.CaptureAsync(hwnd, DestroyCancellationToken);
        string path = Path.Combine(AlifePath.TempFolderPath, $"vision_capture_{Guid.NewGuid():N}.png");
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        await File.WriteAllBytesAsync(path, data.ToArray(), DestroyCancellationToken);
        return path;
    }

    async Task<string> OcrAsync(string path)
    {
        if (ocrModel == null)
            return "未配置文字识别模型";
        try
        {
            byte[] image = await File.ReadAllBytesAsync(path, DestroyCancellationToken);
            return (await ocrModel.RecognizeAsync(image, DestroyCancellationToken)).Trim();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"OCR 识别出错: {ex.Message}";
        }
    }
}
