using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;
using Alife.Function.FunctionCaller;
using Microsoft.Extensions.Logging;

namespace Alife.Function.ChatWindow;

[Module("角色对话浮窗",
    "在桌面上为角色显示独立对话窗口，可收发消息并控制听觉服务的麦克风识别和系统声音监听。",
    defaultCategory: "Alife 官方/客户端增强")]
public sealed class CharacterChatWindowModule(
    ChatMessageStatistics chatMessageStatistics,
    ClientDataStore clientDataStore,
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    XmlFunctionCaller functionCaller,
    ILogger<CharacterChatWindow> logger) : ChatBehaviour
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("在当前对话回复中展示文件或图片，传入本机文件路径或可直接下载的 HTTP(S) 地址。单文件最大 25 MB。")]
    public Task ShowAttachment([Description("本机文件路径或图片、文件直链")] string source) =>
        ChatFiles.ShowAsync(chatMessageStatistics, Character.Name, source, DestroyCancellationToken);

    protected override Task OnAwake()
    {
        XmlHandler attachmentHandler = new(this) {
            Description = "在对话窗口展示本地文件或网络资源。",
        };
        functionCaller.RegisterHandler(attachmentHandler, DocumentMode.Explicit, DestroyCancellationToken);

        chatWindow = new CharacterChatWindow(
            Character,
            clientDataStore,
            ChatActivity,
            chatMessageStatistics,
            alifeApplication,
            pluginSystem,
            storageSystem,
            logger);
        return Task.CompletedTask;
    }

    protected override Task OnStart()
    {
        _ = ShowWindowAsync();
        return Task.CompletedTask;
    }

    protected override Task OnUpdate()
    {
        chatWindow!.RefreshAuditoryState();
        return Task.CompletedTask;
    }

    protected override async Task OnDestroy()
    {
        CharacterChatWindow? current = chatWindow;
        chatWindow = null;

        if (current != null)
            await current.DisposeAsync();
    }

    async Task ShowWindowAsync()
    {
        CharacterChatWindow? current = chatWindow;
        if (current == null)
            return;

        try
        {
            await current.ShowAsync();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "打开角色对话窗口失败。");
        }
    }

    CharacterChatWindow? chatWindow;
}
