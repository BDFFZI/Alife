using System.Threading.Tasks;
using Alife.Framework;
using Alife.Client;
using Alife.Function.LifeSimulation;
using Microsoft.Extensions.Logging;
using System;

namespace Alife.Function.VirtualWorld;

internal static class WorldPlugin
{
    [InitializeOnLoad]
    public static async Task Initialize(StorageSystem storage, CharacterSystem characters, ChatActivitySystem activities,
        IAlifeApplication application, PluginSystem plugins, ClientDataStore avatars, ILogger<WorldPlatform> logger,
        ILogger<LifeSimulationWindow> lifeLogger, ConfigurationSystem configurations)
    {
        await WorldPlatform.LoadAsync(storage, characters, activities, application, plugins, avatars, logger);
        await MigrateModulesAsync(storage, characters, configurations);
        await SimulationWorld.Initialize(plugins, characters, application, lifeLogger, storage, configurations);
    }

    static async Task MigrateModulesAsync(StorageSystem storage, CharacterSystem characters, ConfigurationSystem configurations)
    {
        const string pressure = "Alife.Function.LifeSimulation.SurvivalPressureService";
        Type module = typeof(LifeSimulationService);
        CopyPressure("");
        foreach (Character character in characters.GetAllCharacters())
        {
            if (character.Owner != null) continue;
            int removed = character.Modules.RemoveWhere(id => id is pressure or
                "Alife.Function.VirtualWorld.WorldExplorationService" or "Alife.Function.VirtualWorld.CharacterStatusService" or
                "Alife.Function.VirtualWorld.WorldShopService");
            if (removed == 0) continue;
            CopyPressure(character.StorageKey);
            character.Modules.Add(ModuleSystem.GetModuleId(module));
            await characters.SaveCharacter(character);
        }

        void CopyPressure(string root)
        {
            if (configurations.HasConfiguration(module, root)) return;
            string path = System.IO.Path.Combine(root, "Configuration", pressure);
            if (storage.GetObject<SurvivalPressureConfig>(path) is { } config)
                configurations.SetConfiguration(module, config, root);
        }
    }

    [UninitializeOnUnload]
    public static async Task Uninitialize()
    {
        try { await SimulationWorld.Uninitialize(); }
        finally { await WorldPlatform.Uninitialize(); }
    }
}

public sealed partial class WorldPlatform
{
    public static async Task LoadAsync(StorageSystem storage, CharacterSystem characters, ChatActivitySystem activities,
        IAlifeApplication application, PluginSystem plugins, ClientDataStore avatars, ILogger<WorldPlatform> logger)
    {
        await Initialize(storage, characters, activities, application);
        Current.desktop = new(Current, characters, avatars, logger);
        try { await Current.desktop.OpenAsync(application, plugins); }
        catch (Exception error)
        {
            await Current.desktop.DisposeAsync();
            Current.desktop = null;
            logger.LogError(error, "无法打开桌面世界窗口");
        }
    }

    public static Task Initialize(StorageSystem storage, CharacterSystem characters,
        ChatActivitySystem activities, IAlifeApplication application)
    {
        Current = new(storage.GetObjectAbsolutePath("VirtualWorld/World"), characters);
        Current.ConnectScenes(activities, application);
        return Current.InitializeShopAsync(activities);
    }

    public static async Task Uninitialize()
    {
        await Current.DisconnectScenesAsync();
        Current.characters.CharacterListChanged -= Current.OnResidentsChanged;
        if (Current.desktop != null) await Current.desktop.DisposeAsync();
        await Current.StopShopAsync();
    }

    DesktopWorldWindow? desktop;
}
