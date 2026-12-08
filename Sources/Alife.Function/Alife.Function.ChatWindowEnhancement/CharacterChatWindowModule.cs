using System;
using System.Linq;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;
using Alife.Function.Auditory;
using Microsoft.Extensions.Logging;

namespace Alife.Function.ChatWindowEnhancement;

[Module("角色对话浮窗",
    "在桌面上为角色显示独立对话窗口，可直接收发消息并使用语音输入。",
    defaultCategory: "Alife 官方/客户端增强")]
public sealed class CharacterChatWindowModule(
    ChatMessageStatistics chatMessageStatistics,
    IAlifeApplication alifeApplication,
    PluginSystem pluginSystem,
    StorageSystem storageSystem,
    ILogger<CharacterChatWindow> logger) : ChatBehaviour
{
    protected override Task OnAwake()
    {
        chatWindow = new CharacterChatWindow(
            Character.Name,
            () => ChatActivity.Container.Instances.OfType<IAuditoryModel>().FirstOrDefault(),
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
