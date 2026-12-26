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
public sealed class ChatWindowServer(
    ChatMessageStatistics chatMessageStatistics,
    ClientDataStore clientDataStore,
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    XmlFunctionCaller functionCaller,
    ILogger<ChatWindow> logger) : ChatBehaviour
{
    [XmlFunction(FunctionMode.OneShot)]
    [Description("在对话窗口中向用户展示文件。")]
    public Task ShowAttachment(string pathOrUrl) =>
        ChatFiles.ShowAsync(chatMessageStatistics, Character.Name, pathOrUrl, DestroyCancellationToken);

    protected override Task OnAwake()
    {
        XmlHandler attachmentHandler = new(this) {
            Description = "在对话窗口展示本地文件或网络资源。",
        };
        functionCaller.RegisterHandler(attachmentHandler, DocumentMode.Explicit, DestroyCancellationToken);

        chatWindow = new ChatWindow(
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
        ChatWindow? current = chatWindow;
        chatWindow = null;

        if (current != null)
            await current.DisposeAsync();
    }

    async Task ShowWindowAsync()
    {
        ChatWindow? current = chatWindow;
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

    ChatWindow? chatWindow;
}
