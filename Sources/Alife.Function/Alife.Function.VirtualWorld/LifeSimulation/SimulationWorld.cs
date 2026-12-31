using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.DeskPet;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.Logging;

namespace Alife.Function.LifeSimulation;

internal sealed record SimulationEffect(string Id, string WorldId, string Action, string[] Frames, bool Flip = false);

internal sealed partial class SimulationWorld
{
    public static async Task Initialize(PluginSystem pluginSystem, CharacterSystem characters, IAlifeApplication application,
        ILogger<LifeSimulationWindow> logger, StorageSystem storage, ConfigurationSystem configurations)
    {
        string resources = Path.Combine(pluginSystem.PluginContext.GetPluginDirectoryPath(PluginId), "Resources");
        Instance = new(WorldPlatform.Current, characters, application, storage, configurations, Path.Combine(resources, "Icons")) {
            Audio = new(storage, new ScenePlayer(Path.Combine(resources, "Sounds"), logger))
        };
        Instance.RegisterItems(Path.Combine(resources, "Items.json"));
        Instance.registrations.Add(Instance.platform.RegisterTradeRule(
            "烘干木料、防腐木料和木屋框架需自行制作，室内墙、门墙、窗墙、侧墙、地板只能用成品等量换。可卖原料。", ValidateConstructionTrade));
        Instance.RegisterPlants();
        Instance.RegisterAnimals();
        Instance.RegisterTrap();
        Instance.RegisterScenes();
        Instance.Desktop = new(application, pluginSystem, logger);
        Instance.AdvanceTo(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Instance.Audio.Start();
        Instance.loop = Instance.RunAsync();
        await Instance.Desktop.StartAsync();
        characters.CharacterChangedAsync += Instance.OnCharacterChangedAsync;
        Instance.Ready = true;
    }

    public static async Task Uninitialize()
    {
        Instance.Ready = false;
        Instance.characters.CharacterChangedAsync -= Instance.OnCharacterChangedAsync;
        try
        {
            await using LifeSimulationWindow desktop = Instance.Desktop;
            await Instance.stop.CancelAsync();
            await Instance.loop;
            string[] actors;
            lock (Instance.active) actors = Instance.active.Keys.ToArray();
            foreach (string actor in actors) await Instance.SuspendAsync(actor);
        }
        finally
        {
            Instance.Audio.Dispose();
            ActivityCompleted = null;
            foreach (IDisposable registration in Instance.registrations.AsEnumerable().Reverse()) registration.Dispose();
            Instance.stop.Dispose();
        }
    }

    internal const string PluginId = "Alife.Function.VirtualWorld";
    // 热重载时，活跃角色的 OnAwake 可能早于世界实例初始化。
    internal static event Action<string, string>? ActivityCompleted;
    internal static SimulationWorld Instance { get; private set; } = null!;
    internal event Action<SimulationEffect>? EffectPlayed;
    internal SceneAudio Audio { get; private init; } = null!;
    internal LifeSimulationWindow Desktop { get; private set; } = null!;
    internal bool Ready { get; private set; }

    internal string GetIcon(string asset) => icons[asset];

    static IDeskPetAnimation? FindPetAnimation(ChatActivity chat) =>
        chat.Container.Instances.OfType<IDeskPetAnimation>()
            .FirstOrDefault(pet => pet is not ChatBehaviour { IsAwaked: false });

    internal RectangleF DesktopBounds(WorldDrop drop)
    {
        SimulationItem item = items[drop.Name];
        Size screen = application.GetScreenSize();
        float dpi = application.GetDpiScale();
        return DesktopBounds(drop, item, new((int)(screen.Width / dpi), (int)(screen.Height / dpi)));
    }

    internal static RectangleF DesktopBounds(WorldDrop drop, SimulationItem item, Size viewport)
    {
        int width = viewport.Width, height = viewport.Height;
        float x = Math.Clamp((float)(drop.X * width), item.Width / 2f, width - item.Width / 2f);
        float y = Math.Clamp((float)(drop.Y * height), item.Height / 2f, height - item.Height / 2f);
        return new(x - item.Width / 2f, y - item.Height / 2f, item.Width, item.Height);
    }

    internal async Task ApproachAsync(string actor, string worldId, double x, double y)
    {
        if (platform.GetCharacter(actor).WorldId != worldId) throw new InvalidOperationException("所在世界已变化。");
        await platform.NavigateAsync(actor, worldId, x, y);
        if (platform.IsNear(actor, worldId, x, y) == false)
            throw new InvalidOperationException("无法到达物品附近。");
    }

    internal async Task MoveAsync(string actor, WorldDrop drop, double x, double y)
    {
        RequireCaught(drop);
        await ApproachAsync(actor, drop.WorldId, drop.X, drop.Y);
        await platform.NavigateAsync(actor, drop.WorldId, x, y);
        if (platform.IsNear(actor, drop.WorldId, x, y) == false)
            throw new InvalidOperationException("无法到达目标位置。");
        platform.MoveDrop(drop, x, y);
        Audio.Effect(drop.WorldId, "place");
    }

    internal void AdvanceTo(long now)
    {
        platform.AdvanceInactiveNeeds(now, configurations);
        foreach (string actor in platform.InactiveResters()) SettleOfflineRest(actor, now);
        const string clock = "LifeSimulation/LastGrowth";
        long? saved = storage.GetObject<long?>(clock);
        long last = saved ?? now;
        if (saved == null) storage.SetObject(clock, last);
        Volatile.Write(ref lastGrowth, last);
        // 每步最多跨过一个进食周期，让下一天能读到实际剩余的食物。
        while (now - last >= 30)
        {
            int seconds = (int)Math.Min(InteractionRules.DaySeconds, (now - last) / 30 * 30);
            Volatile.Write(ref lastGrowth, last + seconds);
            Advance(platform.Drops, seconds);
            Replenish(last, last + seconds);
            last += seconds;
            storage.SetObject(clock, last);
        }
    }

    static readonly string ModuleId = ModuleSystem.GetModuleId(typeof(LifeSimulationService));
    readonly CharacterSystem characters;
    readonly StorageSystem storage;
    readonly ConfigurationSystem configurations;
    readonly WorldPlatform platform;
    readonly IAlifeApplication application;
    readonly Dictionary<string, string> icons;
    readonly Dictionary<string, string> iconPaths;
    readonly List<IDisposable> registrations = [];
    readonly CancellationTokenSource stop = new();
    long lastGrowth;
    long lastRest;
    Task loop = Task.CompletedTask;

    SimulationWorld(WorldPlatform platform, CharacterSystem characters, IAlifeApplication application, StorageSystem storage,
        ConfigurationSystem configurations, string iconPath)
    {
        this.platform = platform;
        this.characters = characters;
        this.storage = storage;
        this.configurations = configurations;
        refills = storage.GetObject<Dictionary<string, long>>("LifeSimulation/Refill") ?? [];
        paused = storage.GetObject<Dictionary<string, PausedActivity>>(PausedPath) ?? [];
        this.application = application;
        icons = Directory.EnumerateFiles(iconPath, "*.png").ToDictionary(
            path => Path.GetFileNameWithoutExtension(path), path => "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(path)),
            StringComparer.Ordinal);
        iconPaths = icons.GroupBy(pair => pair.Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => "../Icons/" + group.First().Key + ".png", StringComparer.Ordinal);
    }

    bool IsEnabled(string actor) => characters.GetAllCharacters().Any(character =>
        character.Owner == null && character.Name == actor && character.Modules.Contains(ModuleId));

    Task OnCharacterChangedAsync(Character character)
    {
        platform.RefreshDescriptions();
        return Task.CompletedTask;
    }

    string LocalIcon(string icon) => iconPaths.GetValueOrDefault(icon, icon);

    void Play(WorldDrop drop, string action, string[]? frames = null, bool flip = false, string? sound = null)
    {
        if (sound != null) Audio.Effect(drop.WorldId, sound);
        Action<SimulationEffect>? handler = EffectPlayed;
        if (drop.WorldId != platform.Scene || handler == null) return;
        handler(new(drop.Id, drop.WorldId, action, frames ?? [], flip));
    }

    async Task RunAsync()
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(5));
        Volatile.Write(ref lastRest, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        int tick = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                await AdvanceWorkAsync(Environment.TickCount64);
                long previous = Volatile.Read(ref lastRest);
                if (now > previous) await AdvanceRestAsync((int)(now - previous));
                tick++;
                if (tick % 2 == 0) Wander(platform.Drops, tick % 6 == 0);
                if (tick % 6 == 0) AdvanceTo(now);
                Audio.Ambience(Environment.TickCount64);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    void Advance(IReadOnlyList<WorldDrop> drops, int seconds)
    {
        IReadOnlyDictionary<string, string> worlds = platform.Worlds;
        foreach (WorldDrop drop in drops)
        {
            if (drop.Quantity != 1 || worlds.ContainsKey(drop.WorldId) == false) continue;
            items.GetValueOrDefault(drop.Name)?.Advance?.Invoke(drop, drops, seconds);
        }
    }

    internal static string Duration(double seconds)
    {
        if (seconds < 60) return $"{Math.Ceiling(seconds)}秒";
        int minutes = (int)Math.Ceiling(seconds / 60);
        if (minutes < 60) return $"{minutes}分钟";
        int hours = minutes / 60;
        string days = hours >= 24 ? $"{hours / 24}天" : "";
        string rest = hours % 24 > 0 ? $"{hours % 24}小时" : "";
        return days + rest + (minutes % 60 > 0 ? $"{minutes % 60}分钟" : "");
    }

    static bool Nearby(WorldDrop first, WorldDrop second) => first.WorldId == second.WorldId &&
        Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2) < .15 * .15;
}
