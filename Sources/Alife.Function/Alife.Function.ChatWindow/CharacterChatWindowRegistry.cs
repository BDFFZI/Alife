using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.Auditory;
using Microsoft.Extensions.Logging;

namespace Alife.Function.ChatWindow;

internal static class CharacterChatWindowRegistry
{
    [InitializeOnLoad]
    public static void Initialize(
        ChatActivitySystem chatActivitySystem,
        IAlifeApplication alifeApplication,
        PluginSystem pluginSystem,
        StorageSystem storageSystem,
        ILogger<CharacterChatWindow> logger)
    {
        CharacterChatWindowRegistry.alifeApplication = alifeApplication;
        CharacterChatWindowRegistry.pluginSystem = pluginSystem;
        CharacterChatWindowRegistry.storageSystem = storageSystem;
        CharacterChatWindowRegistry.logger = logger;

        chatActivitySystem.Activated += OnChatActivityActivated;
        chatActivitySystem.Deactivated += OnChatActivityDeactivated;

        foreach (ChatActivity activity in chatActivitySystem.GetAllChatActivities())
            _ = OpenIfEnabledAsync(activity);
    }

    [UninitializeOnUnload]
    public static async Task UninitializeAsync(ChatActivitySystem chatActivitySystem)
    {
        chatActivitySystem.Activated -= OnChatActivityActivated;
        chatActivitySystem.Deactivated -= OnChatActivityDeactivated;

        foreach (CharacterChatWindow window in Windows.Values)
            await window.DisposeAsync();
        Windows.Clear();
    }

    public static bool IsEnabled(string characterName, StorageSystem storageSystem)
    {
        return storageSystem.GetSetting(EnabledKey(characterName), false);
    }

    public static async Task SetEnabledAsync(
        ChatActivity chatActivity,
        bool enabled,
        IAlifeApplication alifeApplication,
        PluginSystem pluginSystem,
        StorageSystem storageSystem,
        ILogger logger)
    {
        string characterName = chatActivity.Character.Name;
        if (enabled)
        {
            storageSystem.SetSetting(EnabledKey(characterName), true);
            try
            {
                await ShowAsync(chatActivity, alifeApplication, pluginSystem, storageSystem, logger);
            }
            catch
            {
                storageSystem.SetSetting(EnabledKey(characterName), false);
                throw;
            }
        }
        else
        {
            if (Windows.TryRemove(characterName, out CharacterChatWindow? window))
                await window.DisposeAsync();
            storageSystem.SetSetting(EnabledKey(characterName), false);
        }

    }

    static async Task ShowAsync(
        ChatActivity chatActivity,
        IAlifeApplication alifeApplication,
        PluginSystem pluginSystem,
        StorageSystem storageSystem,
        ILogger logger)
    {
        string characterName = chatActivity.Character.Name;
        CharacterChatWindow window = Windows.GetOrAdd(
            characterName,
            name => new CharacterChatWindow(
                name,
                () => chatActivity.Container.Instances.OfType<IAuditoryModel>().FirstOrDefault(),
                alifeApplication,
                pluginSystem,
                storageSystem,
                logger));
        await window.ShowAsync();
    }

    static void OnChatActivityActivated(ChatActivity chatActivity)
    {
        _ = OpenIfEnabledAsync(chatActivity);
    }

    static async Task OpenIfEnabledAsync(ChatActivity chatActivity)
    {
        string characterName = chatActivity.Character.Name;
        if (IsEnabled(characterName, storageSystem) == false)
            return;

        try
        {
            await ShowAsync(chatActivity, alifeApplication, pluginSystem, storageSystem, logger);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "自动打开角色对话窗口失败。");
        }
    }

    static void OnChatActivityDeactivated(ChatActivity chatActivity)
    {
        if (Windows.TryRemove(chatActivity.Character.Name, out CharacterChatWindow? window) == false)
            return;

        _ = window.DisposeAsync();
    }

    static string EnabledKey(string characterName) => $"ChatWindow/FloatingWindow/{characterName}";

    static readonly ConcurrentDictionary<string, CharacterChatWindow> Windows = new();
    static IAlifeApplication alifeApplication = null!;
    static PluginSystem pluginSystem = null!;
    static StorageSystem storageSystem = null!;
    static ILogger logger = null!;
}
