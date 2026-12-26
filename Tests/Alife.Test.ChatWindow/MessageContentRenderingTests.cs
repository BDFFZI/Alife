using System.Net;
using System.Text;
using Alife.Function.Language.OpenAI;
using Alife.Function.MessageRendering;
using Alife.Framework;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;
using OpenAIAudioContent = Alife.Function.Language.OpenAI.AudioContent;
using ChatMessageContent = Microsoft.SemanticKernel.ChatMessageContent;
using KernelAudioContent = Microsoft.SemanticKernel.AudioContent;

namespace Alife.Test.ChatWindow;

[TestFixture]
public class MessageContentRenderingTests
{
    [Test]
    public void MixedItemsRenderInOriginalOrderAndPreserveRole()
    {
        ChatMessageContent content = new(AuthorRole.User, "first <tag>");
        content.Items.Add(new ImageContent(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, "image/png"));
        content.Items.Add(new TextContent("last"));

        string html = MessageContentRendering.Render(content, null);

        Assert.That(html, Does.Contain("data-role=\"用户\""));
        Assert.That(html, Does.Contain("data-author-role=\"user\""));
        Assert.That(html, Does.Not.Contain("<tag>"));
        Assert.That(html, Does.Contain("data:image/png;base64," +
            Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47 })));
        Assert.That(html, Does.Contain("alifePreviewFile").And.Contain("draggable=\"false\""));
        Assert.That(html, Does.Contain("data-name=\"alife-image.png\""));
        Assert.That(html, Does.Not.Contain("<dialog"));
        AssertOrder(html, "first &lt;tag&gt;", "<img", "last");
        Assert.That(MessageContentRendering.ReadSearchText(content),
            Does.Contain("first <tag>").And.Contain("图片").And.Contain("image/png").And.Contain("last"));
    }

    [Test]
    public void ImageOnlyMessageIsRenderedAndSearchableWithoutText()
    {
        ChatMessageContent content = new(AuthorRole.User, [new ImageContent(new byte[] { 1, 2, 3 }, "image/png")]);

        Assert.That(content.Content, Is.Null);
        Assert.That(MessageContentRendering.ReadPlainText(content), Is.EqualTo(""));
        string html = MessageContentRendering.Render(content, null);
        Assert.That(html, Does.Contain("<img"));
        Assert.That(html, Does.Contain("data:image/png;base64,AQID"));
        Assert.That(html, Does.Contain("data-kind=\"image\""));
        Assert.That(MessageContentRendering.ReadSearchText(content),
            Does.Contain("图片").And.Contain("image/png").And.Contain("3 字节"));
    }

    [Test]
    public void StandardAudioAndBinaryContentArePreserved()
    {
        ChatMessageContent audioMessage = new(AuthorRole.Assistant,
            [new KernelAudioContent(new byte[] { 1, 2, 3 }, "audio/wav")]);
        string audioHtml = MessageContentRendering.Render(audioMessage, null);
        Assert.That(audioHtml, Does.Contain("data-kind=\"audio\""));
        Assert.That(audioHtml, Does.Contain("data:audio/wav;base64,AQID"));
        Assert.That(audioHtml, Does.Contain("data-name=\"alife-audio.wav\""));

#pragma warning disable CS0618
        BinaryContent file = new(new byte[] { 4, 5 }, "application/pdf");
#pragma warning restore CS0618
        ChatMessageContent fileMessage = new(AuthorRole.User, [file]);
        string fileHtml = MessageContentRendering.Render(fileMessage, null);
        Assert.That(fileHtml, Does.Contain("alifePreviewFile"));
        Assert.That(fileHtml, Does.Contain("文件"));
        Assert.That(fileHtml, Does.Contain("BinaryContent"));
        Assert.That(fileHtml, Does.Contain("application/pdf"));
        Assert.That(fileHtml, Does.Contain("2 字节"));
        Assert.That(fileHtml, Does.Contain("data-file=\"data:application/pdf;base64,BAU=\""));
        Assert.That(fileHtml, Does.Contain("data-name=\"alife-file.pdf\""));
        Assert.That(fileHtml, Does.Not.Contain("文本预览"));
        Assert.That(MessageContentRendering.ReadSearchText(fileMessage),
            Does.Contain("文件").And.Contain("application/pdf"));
    }

    [Test]
    public void PlainBinaryContentSelectsAudioPreview()
    {
#pragma warning disable CS0618
        BinaryContent bytesAudio = new(new byte[] { 1, 2, 3 }, "audio/wav");
        BinaryContent uriAudio = new("data:audio/wav;base64,AQID") { MimeType = "audio/wav" };
        BinaryContent genericAudio = new(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, "application/octet-stream");
#pragma warning restore CS0618

        string bytesHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.Assistant, [bytesAudio]), null);
        Assert.That(bytesHtml, Does.Contain("data-kind=\"audio\""));
        Assert.That(bytesHtml, Does.Contain("data:audio/wav;base64,AQID"));

        string uriHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.Assistant, [uriAudio]), null);
        Assert.That(uriHtml, Does.Contain("data-kind=\"audio\""));
        Assert.That(uriHtml, Does.Contain("data:audio/wav;base64,AQID"));

        string genericHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.Assistant, [genericAudio]), null);
        Assert.That(genericHtml, Does.Contain("data-kind=\"audio\""));
        Assert.That(genericHtml, Does.Contain("data:audio/wav;base64,"));
    }

    [TestCase("audio/mpeg", "audio")]
    [TestCase("video/mp4", "video")]
    [TestCase("video/webm", "video")]
    [TestCase("image/png", "image")]
    [TestCase("text/plain", "file")]
    [TestCase("application/octet-stream", "file")]
    public void BinaryCardsUseSamePreviewAndSafeOriginalFileName(string mime, string kind)
    {
        BinaryContent file = new(new byte[] { 1, 2, 3 }, mime) {
            Metadata = new Dictionary<string, object?> { ["FileName"] = @"../folder\原名 & <x>.dat" },
        };
        string html = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.Assistant, [file]), null);
        Assert.That(html, Does.Contain("data-kind=\"" + kind + "\"").And.Contain("alifePreviewFile"));
        Assert.That(html, Does.Contain("data-name=\"原名 &amp; &lt;x&gt;.dat\""));
        Assert.That(html, Does.Contain("data-size=\"3\"").And.Contain("data:" + mime + ";base64,AQID"));
        Assert.That(html, Does.Not.Contain("folder").And.Not.Contain("<audio").And.Not.Contain("<video"));
    }

    [Test]
    public void TextFileBytesStayOutOfMessageMarkupAndPreserveOriginalBytes()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("hello <script>\n第二行");
#pragma warning disable CS0618
        BinaryContent file = new(bytes, "text/plain");
#pragma warning restore CS0618
        string html = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.User, [file]), null);

        Assert.That(html, Does.Contain("message-content-file"));
        Assert.That(html, Does.Contain("alifePreviewFile").And.Not.Contain("<details"));
        Assert.That(html, Does.Not.Contain("第二行"));
        Assert.That(html, Does.Not.Contain("<script>"));
        Assert.That(html, Does.Contain("data-file=\"data:text/plain;base64," + Convert.ToBase64String(bytes) + "\""));
        Assert.That(html, Does.Contain("data-name=\"alife-file.txt\""));
    }

    [Test]
    public void UnknownContentWithRawBytesUsesSharedSaveEntry()
    {
        UnknownFileContent unknown = new();
        string html = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.Assistant, [unknown]), null);

        Assert.That(html, Does.Contain(unknown.GetType().FullName!).And.Not.Contain("未直接展示的内容"));
        Assert.That(html, Does.Contain("message-content-file"));
        Assert.That(html, Does.Contain("data-file=\"data:application/octet-stream;base64,AQID\""));
        Assert.That(html, Does.Contain("data-name=\"alife-file.bin\""));
    }

    [Test]
    public void PluginAudioAndVideoContentRenderByKnownType()
    {
        OpenAIAudioContent audio = new() { Data = new byte[] { 1, 2, 3 }, Format = "wav" };
        ChatMessageContent audioMessage = new(AuthorRole.User, [audio]);
        string audioHtml = MessageContentRendering.Render(audioMessage, null);
        Assert.That(audioHtml, Does.Contain("data-kind=\"audio\""));
        Assert.That(audioHtml, Does.Contain("data:audio/wav;base64,AQID"));
        Assert.That(audioHtml, Does.Contain("Alife.Function.Language.OpenAI.AudioContent"));
        Assert.That(MessageContentRendering.ReadSearchText(audioMessage),
            Does.Contain("音频").And.Contain("格式: wav"));

        VideoUrlContent video = new("data:video/mp4;base64,AAAA");
        ChatMessageContent videoMessage = new(AuthorRole.User, [video]);
        string videoHtml = MessageContentRendering.Render(videoMessage, null);
        Assert.That(videoHtml, Does.Contain("data-kind=\"video\""));
        Assert.That(videoHtml, Does.Contain("data:video/mp4;base64,AAAA"));
        Assert.That(videoHtml, Does.Contain("data-name=\"alife-video.mp4\""));
        Assert.That(videoHtml, Does.Contain("Alife.Function.Language.OpenAI.VideoUrlContent"));

        VideoUrlContent remote = new("https://example.com/a.mp4");
        string remoteHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.User, [remote]), null);
        Assert.That(remoteHtml, Does.Not.Contain("<video"));
        Assert.That(remoteHtml, Does.Not.Contain("alifePreviewFile"));
        Assert.That(remoteHtml, Does.Contain("message-content-unavailable"));
        Assert.That(remoteHtml, Does.Contain("视频地址: https://example.com/a.mp4"));
    }

    [Test]
    public void FunctionCallChainPreservesRolesArgumentsResultsAndOrder()
    {
        FunctionCallContent call = new("doThing", "toolPlugin", "call-42",
            new KernelArguments { ["value"] = "abc", ["text"] = "a<b>" });
        FunctionResultContent result = new(call, "tool-result");
        ChatMessageContent callMessage = new(AuthorRole.Assistant, [call]);
        ChatMessageContent resultMessage = new(AuthorRole.Tool, [result]);
        ChatMessageContent finalMessage = new(AuthorRole.Assistant, "final answer");

        string html = MessageContentRendering.RenderForMessage(new ChatMessage { IsUser = false },
            [callMessage, resultMessage, finalMessage], null)!;

        Assert.That(html, Does.Contain("message-content-group"));
        Assert.That(html, Does.Contain("函数调用"));
        Assert.That(html, Does.Contain("toolPlugin.doThing"));
        Assert.That(html, Does.Contain("value: abc"));
        Assert.That(html, Does.Contain("text: a&lt;b&gt;"));
        Assert.That(html, Does.Contain("函数结果"));
        Assert.That(html, Does.Contain("tool-result"));
        string toolLabel = MessageContentRendering.ReadRoleLabel(resultMessage);
        Assert.That(toolLabel, Is.Not.EqualTo("助手"));
        Assert.That(html, Does.Contain("data-role=\"" + WebUtility.HtmlEncode(toolLabel) + "\""));
        Assert.That(html, Does.Contain("data-author-role=\"tool\""));
        Assert.That(html, Does.Contain("角色：" + WebUtility.HtmlEncode(toolLabel)));
        AssertOrder(html, "函数调用", "toolPlugin.doThing", "函数结果", "tool-result", "final answer");
        Assert.That(MessageContentRendering.ReadSearchText(callMessage),
            Does.Contain("函数调用").And.Contain("toolPlugin.doThing").And.Contain("value: abc").And.Contain("text: a<b>"));
        Assert.That(MessageContentRendering.ReadSearchText(resultMessage),
            Does.Contain("函数结果").And.Contain("tool-result"));
    }

    [Test]
    public void UnknownContentKeepsTypePropertiesAndMetadata()
    {
        CustomContent custom = new();
        ChatMessageContent content = new(AuthorRole.Assistant, [custom]);

        string html = MessageContentRendering.Render(content, null);

        Assert.That(html, Does.Contain("message-content-unknown"));
        Assert.That(html, Does.Contain("未直接展示的内容"));
        Assert.That(html, Does.Contain(custom.GetType().FullName!));
        Assert.That(html, Does.Contain("Label: custom-label"));
        Assert.That(html, Does.Contain("Count: 7"));
        Assert.That(html, Does.Contain("Blob: [2 字节]"));
        Assert.That(html, Does.Contain("source: unit"));
        Assert.That(MessageContentRendering.ReadSearchText(content),
            Does.Contain("CustomContent").And.Contain("custom-label").And.Contain("source: unit"));

        string longValue = custom.Metadata!["long"] as string ?? "";
        Assert.That(longValue, Has.Length.EqualTo(600));
        Assert.That(html, Does.Contain("long: " + longValue));
        Assert.That(MessageContentRendering.ReadSearchText(content), Does.Contain(longValue));
    }

    [Test]
    public void RemoteAndUnsafeMediaAreNotLoadedOrEmbedded()
    {
        ImageContent remote = new(new Uri("https://example.com/a.png"));
        string remoteHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.User, [remote]), null);
        Assert.That(remoteHtml, Does.Not.Contain("<img"));
        Assert.That(remoteHtml, Does.Not.Contain("message-content-preview"));
        Assert.That(remoteHtml, Does.Not.Contain("alifePreviewFile"));
        Assert.That(remoteHtml, Does.Contain("message-content-unavailable"));
        Assert.That(remoteHtml, Does.Contain("https://example.com/a.png"));

        ImageContent unsafeImage = new(new byte[] { 1, 2 }, "image/svg+xml");
        string unsafeHtml = MessageContentRendering.Render(new ChatMessageContent(AuthorRole.User, [unsafeImage]), null);
        Assert.That(unsafeHtml, Does.Not.Contain("<img").And.Contain("data-kind=\"file\""));
        Assert.That(unsafeHtml, Does.Contain("image/svg+xml"));
        Assert.That(unsafeHtml, Does.Contain("2 字节"));
    }

    [Test]
    public void PlainTextIsEscapedAndFormattingCanBeDisabled()
    {
        ChatMessageContent content = new(AuthorRole.System, "<b>x</b>\nnext");

        string formatted = MessageContentRendering.Render(content, null, formatText: true);
        string plain = MessageContentRendering.Render(content, null, formatText: false);

        Assert.That(formatted, Does.Contain("&lt;b&gt;x&lt;/b&gt;"));
        Assert.That(plain, Does.Contain("&lt;b&gt;x&lt;/b&gt;"));
        Assert.That(formatted, Does.Not.Contain("<b>"));
        Assert.That(formatted, Does.Not.Contain("message-content-preview"));
        Assert.That(formatted, Does.Contain("data-role=\"系统\""));
        Assert.That(MessageContentRendering.ReadPlainText(content), Is.EqualTo("<b>x</b>\nnext"));
        Assert.That(MessageContentRendering.ReadSearchText(content), Does.Contain("<b>x</b>"));
    }

    [Test]
    public void ContentMutationIsReflectedOnNextRender()
    {
        ChatMessageContent content = new(AuthorRole.Assistant, "first");

        string first = MessageContentRendering.Render(content, null);
        string second = MessageContentRendering.Render(content, null);
        Assert.That(second, Is.EqualTo(first));

        content.Content = "changed";
        string third = MessageContentRendering.Render(content, null);
        Assert.That(third, Does.Contain("changed"));
        Assert.That(third, Does.Not.Contain("first"));
    }

    [Test]
    public void ContentSetterEditsOnlyFirstTextItemAndKeepsOtherItems()
    {
        TextContent first = new("first");
        ImageContent image = new(new byte[] { 1, 2, 3 }, "image/png");
        TextContent last = new("last");
        ChatMessageContent content = new(AuthorRole.User, [first, image, last]);

        content.Content = "changed";

        Assert.That(content.Items, Has.Count.EqualTo(3));
        Assert.That(content.Items[0], Is.SameAs(first));
        Assert.That(((TextContent)content.Items[0]).Text, Is.EqualTo("changed"));
        Assert.That(content.Items[1], Is.SameAs(image));
        Assert.That(((TextContent)content.Items[2]).Text, Is.EqualTo("last"));
    }

    [Test]
    public void ContentSetterAppendsTextItemWhenNoTextExists()
    {
        ImageContent image = new(new byte[] { 1, 2, 3 }, "image/png");
        ChatMessageContent content = new(AuthorRole.User, [image]);

        content.Content = "added";

        Assert.That(content.Items, Has.Count.EqualTo(2));
        Assert.That(content.Items[0], Is.SameAs(image));
        Assert.That(content.Items[1], Is.InstanceOf<TextContent>());
        Assert.That(((TextContent)content.Items[1]).Text, Is.EqualTo("added"));
        Assert.That(content.Content, Is.EqualTo("added"));
    }

    [Test]
    public async Task MessageContentUIRendersRealContentThroughBlazor()
    {
        ChatMessageContent content = new(AuthorRole.User, "first");
        content.Items.Add(new ImageContent(new byte[] { 1, 2, 3 }, "image/png"));
        content.Items.Add(new TextContent("last"));

        await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, NullLoggerFactory.Instance);
        string html = await renderer.Dispatcher.InvokeAsync(async () => {
            Dictionary<string, object?> parameters = new() {
                [nameof(MessageContentUI.Content)] = content,
                [nameof(MessageContentUI.FormatText)] = true,
            };
            HtmlRootComponent component = await renderer.RenderComponentAsync<MessageContentUI>(
                ParameterView.FromDictionary(parameters));
            return component.ToHtmlString();
        });

        Assert.That(html, Does.Contain("data-role=\"用户\""));
        AssertOrder(html, "first", "<img", "last");
    }

    static void AssertOrder(string html, params string[] parts)
    {
        int index = 0;
        foreach (string part in parts)
        {
            int found = html.IndexOf(part, index, StringComparison.Ordinal);
            Assert.That(found, Is.GreaterThanOrEqualTo(index), $"未按顺序找到：{part}");
            index = found + part.Length;
        }
    }

    sealed class CustomContent : KernelContent
    {
        public string Label { get; init; } = "custom-label";
        public int Count { get; init; } = 7;
        public byte[] Blob { get; init; } = new byte[] { 1, 2 };

        public CustomContent() => Metadata = new Dictionary<string, object?> {
            ["source"] = "unit",
            ["long"] = new string('x', 600),
        };
    }

    sealed class UnknownFileContent : KernelContent
    {
        public byte[] Data { get; init; } = new byte[] { 1, 2, 3 };

        public UnknownFileContent() => MimeType = "application/octet-stream";
    }
}
