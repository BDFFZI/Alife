using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;
using Alife.Function.Rendering;
using Alife.Function.VirtualWorld;
using Microsoft.Extensions.Logging;

namespace Alife.Function.LifeSimulation;

internal sealed class LifeSimulationWindow(IAlifeApplication application, PluginSystem plugins, ILogger logger) : IAsyncDisposable
{
    public Task StartAsync()
    {
        world.Changed += RequestRefresh;
        world.EntitiesChanged += OnEntitiesChanged;
        return OpenAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        world.Changed -= RequestRefresh;
        world.EntitiesChanged -= OnEntitiesChanged;
        await stop.CancelAsync();
        await windowChanges.WaitAsync();
        try { await CloseAsync(); }
        finally
        {
            windowChanges.Release();
            stop.Dispose();
        }
    }

    internal bool Ready => ready && disposed == false;

    internal bool HasMenu(WorldDrop drop, IReadOnlyList<WorldDrop> drops) =>
        Ready && simulation.Owns(drop.Name) && simulation.IsCoveredTrap(drop, drops) == false;

    internal Task OpenMenuAsync(string scene, string id)
    {
        IReadOnlyList<WorldDrop> drops = world.Drops;
        if (scene != world.Scene || drops.Any(drop => drop.Id == id && drop.WorldId == scene && HasMenu(drop, drops)) == false)
            throw new InvalidOperationException("该实体已收起或不在当前桌面。");
        return SendAsync(new { type = "entityMenu", scene, id });
    }

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly WorldPlatform world = WorldPlatform.Current;
    readonly SimulationWorld simulation = SimulationWorld.Instance;
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim windowChanges = new(1);
    readonly SemaphoreSlim actions = new(1);
    readonly Lock effectLock = new();
    Dictionary<string, SimulationEffect> effects = [];
    SceneLayer? layer;
    Size viewport;
    int windowsAdded;
    bool profileOpen;
    IAlifeWindow? window;
#if ANDROID
    IAlifeWindow? profileWindow;
    bool profileReady;
#endif
    volatile bool ready;
    volatile bool disposed;
    WorldDrop? inspected;
    int dirty;
    int rendering;

    string DesktopUrl => new Uri(Path.Combine(plugins.PluginContext.GetPluginDirectoryPath(SimulationWorld.PluginId),
        "Resources", "Desktop", "index.html")).AbsoluteUri;

    async Task OpenAsync()
    {
        await windowChanges.WaitAsync();
        try
        {
            Size screen = application.GetScreenSize();
            float dpi = application.GetDpiScale();
            window = await application.CreateWindowAsync(new() {
                Title = "虚拟世界", Transparent = true, TopMost = true, Resizable = false,
                Bounds = new Rectangle(0, 0, (int)(screen.Width / dpi), (int)(screen.Height / dpi)),
                Url = DesktopUrl
            });
            window.MessageReceived += OnMessage;
            SpriteLayer.WindowsAdded += OnWindowsAdded;
            await window.SetInputRegionsAsync([]);
            await window.Launch();
        }
        catch (Exception error)
        {
            logger.LogError(error, "打开虚拟世界实体窗口失败");
            await CloseAsync();
        }
        finally { windowChanges.Release(); }
    }

    async Task CloseAsync()
    {
        if (window == null) return;
        ready = false;
        SpriteLayer.WindowsAdded -= OnWindowsAdded;
        simulation.Audio.Display(null);
        simulation.EffectPlayed -= OnEffect;
        window.MessageReceived -= OnMessage;
#if ANDROID
        if (profileWindow != null)
        {
            profileWindow.MessageReceived -= OnProfileMessage;
            await profileWindow.DisposeAsync();
            profileWindow = null;
        }
#endif
        if (layer != null) await layer.DisposeAsync();
        layer = null;
        await window.DisposeAsync();
        window = null;
    }

    void OnMessage(string message) => _ = HandleAsync(message, window!);
#if ANDROID
    void OnProfileMessage(string message) => _ = HandleAsync(message, profileWindow!);
#endif
    void OnWindowsAdded()
    {
        Interlocked.Exchange(ref windowsAdded, 1);
        RequestRefresh();
    }

    void OnEffect(SimulationEffect effect)
    {
        if (ready == false || effect.WorldId != world.Scene) return;
        lock (effectLock) effects[effect.Id] = effect;
        RequestRefresh();
        _ = SendAsync(new { type = "effect", effect });
    }

    Task ForwardAsync(SpritePointer pointer)
    {
        float dpi = application.GetDpiScale();
        return SendAsync(new {
            type = "pointer", id = pointer.Id, kind = pointer.Kind.ToString(), button = pointer.Button,
            x = pointer.Position.X / dpi, y = pointer.Position.Y / dpi,
#if ANDROID
            touch = true
#else
            touch = false
#endif
        });
    }

    async Task HandleAsync(string message, IAlifeWindow sender)
    {
        try
        {
            if (disposed) return;
            using JsonDocument document = JsonDocument.Parse(message);
            JsonElement body = document.RootElement;
            string type = body.GetProperty("type").GetString()!;
#if ANDROID
            if (type == "ready" && sender == profileWindow)
            {
                profileReady = true;
                RequestRefresh();
                return;
            }
            if (type == "profileBounds")
            {
                if (inspected?.Id == body.GetProperty("id").GetString() && body.GetProperty("scene").GetString() == world.Scene)
                    await sender.SetBoundsAsync(body.GetProperty("bounds").Deserialize<Rectangle>(Json));
                return;
            }
#endif
            if (type == "ready")
            {
                if (ready == false) simulation.EffectPlayed += OnEffect;
                ready = true;
                world.RefreshDescriptions();
                return;
            }
            if (type == "viewport")
            {
                viewport = new(body.GetProperty("width").GetInt32(), body.GetProperty("height").GetInt32());
                RequestRefresh();
                return;
            }
            if (type == "regions")
            {
                int[][] areas = body.GetProperty("areas").Deserialize<int[][]>()!;
                await window!.SetInputRegionsAsync(areas.Select(area => new Rectangle(area[0], area[1], area[2], area[3])).ToArray());
                return;
            }
            await actions.WaitAsync(stop.Token);
            try
            {
                string scene = world.Scene;
                if (body.GetProperty("scene").GetString() != scene)
                    throw new InvalidOperationException("场景已切换，请重试。");
                if (type == "move" && body.TryGetProperty("members", out JsonElement members))
                {
                    MoveSelection(scene, members);
                    simulation.Audio.Effect(scene, "place");
                    return;
                }
                string? entityId = body.GetProperty("id").GetString();
                if (type == "inspect" && entityId == null)
                {
                    inspected = null;
                    RequestRefresh();
                    return;
                }
                IReadOnlyList<WorldDrop> drops = world.Drops;
                WorldDrop drop = drops.FirstOrDefault(candidate => candidate.Id == entityId &&
                    candidate.WorldId == scene && simulation.Owns(candidate.Name))
                    ?? throw new InvalidOperationException("该实体已移动、收起或不在当前世界。");
                if (type == "inspect")
                {
                    if (HasMenu(drop, drops) == false) throw new InvalidOperationException("该实体当前不可见。");
                    inspected = drop;
                    RequestRefresh();
                    return;
                }
                if (type == "assist")
                {
                    if (body.GetProperty("ticket").GetString() is string ticket) await simulation.AssistAsync(drop, ticket);
                    return;
                }
                if (type == "move")
                {
                    // 背包和头像按原始指针命中，只有落到地面时才使用吸附后的中心。
                    if (world.TryDropIntoBag(drop, body.GetProperty("pointerX").GetDouble(), body.GetProperty("pointerY").GetDouble())) return;
                    world.MoveDrop(drop, body.GetProperty("x").GetDouble(), body.GetProperty("y").GetDouble());
                    simulation.Audio.Effect(scene, "place");
                    return;
                }

                if (type != "player") throw new InvalidOperationException("不支持的操作。");
                if (inspected?.Id != drop.Id || drop.Revision != body.GetProperty("revision").GetInt64() || HasMenu(drop, drops) == false)
                    throw new InvalidOperationException("实体状态已变化，请重试。");
                EntityProfile profile = simulation.CreateProfile(drop);
                simulation.Status(drop, drops, profile);
                string? action = body.GetProperty("action").GetString();
                EntityProfile.PlayerAction command = profile.PlayerActions!.FirstOrDefault(candidate => candidate.Key == action)
                    ?? throw new InvalidOperationException("该实体当前无法执行此操作。");
                command.Perform();
            }
            finally { actions.Release(); }
        }
        catch (OperationCanceledException) when (disposed) { }
        catch (ObjectDisposedException) when (ready == false) { }
        catch (InvalidOperationException error) { await SendAsync(new { type = "notice", message = error.Message }, sender); }
        catch (Exception error) { logger.LogError(error, "生活模拟桌面交互失败"); }
    }

    void MoveSelection(string scene, JsonElement members)
    {
        Dictionary<string, WorldDrop> drops = world.Drops.Where(d => d.WorldId == scene && simulation.Owns(d.Name))
            .ToDictionary(d => d.Id);
        WorldEdit[] edits = new WorldEdit[members.GetArrayLength()];
        int index = 0;
        foreach (JsonElement member in members.EnumerateArray())
        {
            // 生长、加工等进度可在拖动期间更新，只校验原位置并保留最新状态。
            if (drops.TryGetValue(member.GetProperty("id").GetString()!, out WorldDrop? drop) == false ||
                drop.X != member.GetProperty("fromX").GetDouble() || drop.Y != member.GetProperty("fromY").GetDouble())
                throw new InvalidOperationException("选中的物品已变化，请重新拖动。");
            edits[index++] = new(drop, Position: (member.GetProperty("x").GetDouble(), member.GetProperty("y").GetDouble()));
        }
        if (edits.Length < 2 || world.TryEditWorld(edits) == false)
            throw new InvalidOperationException("选中的物品已变化，请重新拖动。");
    }

    void OnEntitiesChanged(IReadOnlyList<WorldEntityChange> changes)
    {
        // 背包拖放、头像收取和 AI 拾取共用世界事务。移动和多项产出不在这里播放。
        if (changes.Count != 1 || ready == false) return;
        WorldEntityChange change = changes[0];
        if (change.Before == null && change.After is WorldDrop placed && simulation.Owns(placed.Name))
            simulation.Audio.Effect(placed.WorldId, "place");
        if (change.After == null && change.Before is WorldDrop taken && simulation.Owns(taken.Name))
            simulation.Audio.Effect(taken.WorldId, "collect");
    }

    void RequestRefresh()
    {
        simulation.CheckRest();
        if (ready == false || disposed) return;
        simulation.Audio.Display(viewport.IsEmpty ? null : world.Scene);
        Interlocked.Exchange(ref dirty, 1);
        if (Interlocked.CompareExchange(ref rendering, 1, 0) == 0) _ = RenderQueueAsync();
    }

    async Task RenderQueueAsync()
    {
        try
        {
            while (disposed == false && Interlocked.Exchange(ref dirty, 0) != 0)
            {
                // WindowsAdded 可能来自随最后一个精灵退出的绘图线程，刷新不能依赖它的消息循环。
                await Task.Delay(40, stop.Token).ConfigureAwait(false);
                await windowChanges.WaitAsync(stop.Token);
                try
                {
                    if (ready) await RenderAsync();
                }
                finally { windowChanges.Release(); }
            }
        }
        catch (OperationCanceledException) when (disposed) { }
        catch (Exception error) { logger.LogError(error, "更新生活模拟场景失败"); }
        finally
        {
            Interlocked.Exchange(ref rendering, 0);
            if (Volatile.Read(ref dirty) != 0 && disposed == false) RequestRefresh();
        }
    }

    async Task RenderAsync()
    {
        string scene = world.Scene;
        Dictionary<string, SimulationEffect> current;
        lock (effectLock)
        {
            current = effects;
            effects = [];
        }
        List<SceneEntity> entities = [];
        Size size = viewport;
        WorldDrop[] drops = world.Drops.Where(drop => drop.WorldId == scene && simulation.Owns(drop.Name)).ToArray();
        WorldDrop? selected = inspected;
#if ANDROID
        object? card = null;
#endif
        if (selected != null && (selected.WorldId != scene || drops.Any(d => d.Id == selected.Id && HasMenu(d, drops)) == false))
        {
            Interlocked.CompareExchange(ref inspected, null, selected);
            selected = null;
        }
        if (size.IsEmpty == false) simulation.Audio.SetSources(scene, simulation.Soundscape(scene, drops));
        object[] objects = drops.Where(drop => HasMenu(drop, drops))
            .Select(drop => {
                SimulationItem item = simulation.GetItem(drop.Name);
                EntityProfile? profile = drop.Id == selected?.Id
                    ? simulation.CreateProfile(drop) : null;
                EntityStatus status = simulation.Status(drop, drops, profile);
                SimulationWorld.RestView? rest = simulation.RestAt(drop);
                TaskProgress? progress = drop.Quantity == 1 ? status.Progress ?? rest?.Progress : null;
                if (profile != null && progress != null)
                    profile.Details.Add(new("进度", $"{progress.Percent}% · 还需{SimulationWorld.Duration(progress.Remaining)}"));
                string icon = simulation.RenderIcon(drop);
                PotVisual? pot = simulation.VisualPot(drop);
                bool native = size.IsEmpty == false && (pot != null || icon.StartsWith("../Icons/", StringComparison.Ordinal))
                    && rest?.Staged != true;
                if (native)
                    entities.Add(new(drop.Id, icon, item.Kind, SimulationWorld.DesktopBounds(drop, item, size), drop.Quantity == 1, pot?.Trim ?? 0, pot));
                IEnumerable<Recipe>? recipes = simulation.RecipesAt(drop);
#if ANDROID
                if (profile != null)
                {
                    card = new { drop.Id, drop.Name, drop.Quantity, drop.X, drop.Y, item.Kind, item.Width, item.Height,
                        icon, status.Hint, pot, profile, recipes };
                    profile = null;
                }
#endif
                return new {
                    drop.Id, drop.Name, drop.Quantity, drop.X, drop.Y, item.Kind, item.Width, item.Height,
                    icon, native, bait = simulation.BaitIcon(drop), status.Hint, status.Need, pot, profile,
                    rest, progress, recipes
                };
            }).ToArray();
        if (entities.Count != 0 && layer == null)
        {
            string resources = Path.Combine(plugins.PluginContext.GetPluginDirectoryPath(SimulationWorld.PluginId), "Resources");
            layer = new(resources, ForwardAsync, logger);
            layer.Start();
        }
        if (layer != null)
        {
            await layer.PresentAsync(entities, current, application.GetDpiScale(), world.GetEnvironment(scene).Light == 0);
        }
        bool showProfile = selected != null;
#if ANDROID
        if (Interlocked.Exchange(ref windowsAdded, 0) != 0) await window!.SetTopMostAsync(true);
        await UpdateProfileAsync(scene, card);
#else
        if (Interlocked.Exchange(ref windowsAdded, 0) != 0 || profileOpen != showProfile)
            await window!.SetTopMostAsync(true, showProfile ? 2 : 0);
#endif
        profileOpen = showProfile;
        await SendAsync(new { type = "state", scene, objects });
    }

#if ANDROID
    // Android 会降低局部触控悬浮窗的不透明度。属性页只占卡片本身，窗外仍能接收触摸。
    async Task UpdateProfileAsync(string scene, object? card)
    {
        if (card == null)
        {
            if (profileOpen) await profileWindow!.HideAsync();
            return;
        }
        if (profileWindow == null)
        {
            profileWindow = await application.CreateWindowAsync(new() {
                Title = "实体属性", Url = DesktopUrl + "#profile", TopMost = true, Resizable = false,
                Bounds = new Rectangle(0, 0, 1, 1)
            });
            profileWindow.MessageReceived += OnProfileMessage;
            await profileWindow.SetTopMostAsync(true, 2);
            await profileWindow.Launch();
            return;
        }
        if (profileOpen == false) await profileWindow.ShowAsync();
        if (profileReady) await SendAsync(new { type = "profile", scene, card, reset = !profileOpen }, profileWindow);
    }
#endif

    async Task SendAsync(object body, IAlifeWindow? target = null)
    {
        if (ready == false || disposed) return;
        try { await (target ?? window!).PostMessageAsync(JsonSerializer.Serialize(body, Json)); }
        catch (ObjectDisposedException) when (ready == false) { }
        catch (Exception error) { logger.LogError(error, "发送生活模拟界面消息失败"); }
    }
}
