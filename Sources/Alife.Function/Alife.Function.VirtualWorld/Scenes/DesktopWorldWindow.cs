using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Alife.Client;
using Alife.Framework;
using Alife.Function.LifeSimulation;
using Microsoft.Extensions.Logging;

namespace Alife.Function.VirtualWorld;

public sealed partial class WorldPlatform
{
    // 实体窗口在移动前传入松手点（屏幕比例）。未命中返回 false，命中但收取失败时保留原实体并报告原因。
    public bool TryDropIntoBag(WorldDrop drop, double x, double y)
    {
        string? recipient = desktop?.FindRecipient(drop.WorldId, x, y);
        if (recipient == null) return false;
        PickUp(recipient, drop.Id, drop.Revision);
        return true;
    }
}

internal sealed class DesktopWorldWindow(WorldPlatform world, CharacterSystem characters, ClientDataStore avatars,
    ILogger logger) : IAsyncDisposable
{
    public async Task OpenAsync(IAlifeApplication application, PluginSystem plugins)
    {
        Size screen = application.GetScreenSize();
        float dpi = application.GetDpiScale();
        string folder = plugins.PluginContext.GetPluginDirectoryPath("Alife.Function.VirtualWorld");
        string url = new Uri(Path.Combine(folder, "Resources", "DesktopWorld", "index.html")).AbsoluteUri;
#if ANDROID
        url += "#compact";
#endif
        window = await application.CreateWindowAsync(new() {
            Title = "桌面", Transparent = true, TopMost = true, Resizable = false,
            Bounds = new Rectangle(0, 0, (int)(screen.Width / dpi), (int)(screen.Height / dpi)),
            Url = url
        });
        refreshTask = RefreshAsync(stop.Token);
        window.MessageReceived += OnMessage;
        world.Changed += Refresh;
        avatars.AvatarChanged += Refresh;
        await window.SetInputRegionsAsync([]);
        await window.SetTopMostAsync(true, 1);
        await window.Launch();
    }

    public async ValueTask DisposeAsync()
    {
        if (stop.IsCancellationRequested) return;
        expanded = false;
        world.Changed -= Refresh;
        avatars.AvatarChanged -= Refresh;
        if (window != null) window.MessageReceived -= OnMessage;
        await stop.CancelAsync();
        await refreshTask;
        stop.Dispose();
        if (window != null) await window.DisposeAsync();
    }

    public string? FindRecipient(string scene, double x, double y) => expanded && scene == targetScene
        ? targets.FirstOrDefault(t => x >= t.Left && x < t.Right && y >= t.Top && y < t.Bottom)?.Actor
        : null;

    sealed record Target(string Actor, double Left, double Top, double Right, double Bottom);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    IAlifeWindow? window;
#if ANDROID
    Rectangle? compactBounds;
#endif
    volatile bool expanded;
    readonly CancellationTokenSource stop = new();
    readonly Channel<bool> refreshes = Channel.CreateBounded<bool>(1);
    Task refreshTask = Task.CompletedTask;
    string? actor;
    string? targetScene;
    (string Scene, string Name, int Count)? badge;
    Target[] targets = [];

    void OnMessage(string text)
    {
        if (stop.IsCancellationRequested == false) _ = HandleAsync(text);
    }

    async Task HandleAsync(string text)
    {
        try
        {
            using JsonDocument message = JsonDocument.Parse(text);
            JsonElement body = message.RootElement;
            string Read(string key) => body.GetProperty(key).GetString()!;
            string type = Read("type");
            if (type == "regions")
            {
                int[] rect = body.GetProperty("rect").Deserialize<int[]>()!;
                targets = body.GetProperty("targets").Deserialize<Target[]>(Json)!;
                targetScene = Read("scene");
                Rectangle bounds = new(rect[0], rect[1], rect[2], rect[3]);
#if ANDROID
                // Android 会让局部穿透窗口变半透明。仅在拖动物品时用全屏窗口显示拖影。
                if (body.TryGetProperty("dragScreen", out JsonElement screen))
                {
                    compactBounds = null;
                    await Task.WhenAll(window!.SetInputRegionsAsync([bounds]),
                        window.SetBoundsAsync(new Rectangle(0, 0, screen[0].GetInt32(), screen[1].GetInt32())));
                }
                else if (compactBounds != bounds)
                {
                    Task move = window!.SetBoundsAsync(bounds);
                    if (compactBounds == null) move = Task.WhenAll(move, window.SetInputRegionsAsync(null));
                    compactBounds = bounds;
                    await move;
                }
#else
                await window!.SetInputRegionsAsync([bounds]);
#endif
                return;
            }
            if (type == "ready")
            {
                badge = null;
                Refresh();
                return;
            }
            if (type == "expand")
            {
                expanded = body.GetProperty("open").GetBoolean();
                await window!.SetTopMostAsync(true, expanded ? 3 : 1);
                targets = [];
                badge = null;
                actor = null;
                Refresh();
                return;
            }
            if (expanded == false) return;
            if (type == "view")
            {
                world.SwitchScene(Read("id"));
                return;
            }
            if (type == "actor")
            {
                string selected = Read("name");
                actor = world.GetCharacter(selected).WorldId == world.Scene ? selected : null;
                Refresh();
                return;
            }
            string scene = Read("scene");
            if (scene != world.Scene) throw new InvalidOperationException("桌面已切换。");
            if (type == "deleteWorld")
            {
                world.DeleteAbandonedWorld(Read("id"));
                return;
            }
            if (type == "entityMenu")
            {
                LifeSimulationWindow entities = SimulationWorld.Instance?.Desktop
                    ?? throw new InvalidOperationException("实体窗口尚未打开。");
                await entities.OpenMenuAsync(scene, Read("id"));
                return;
            }
            double Point(string axis) => body.GetProperty(axis).GetDouble();
            if (type == "take")
            {
                string id = Read("id");
                long revision = body.GetProperty("revision").GetInt64();
                WorldDrop drop = world.Drops.FirstOrDefault(d => d.Id == id && d.WorldId == scene && d.Revision == revision)
                    ?? throw new InvalidOperationException("物品已变化。");
                world.TryDropIntoBag(drop, Point("x"), Point("y"));
                return;
            }
            string name = Read("actor");
            if (actor == null || name != actor || world.GetCharacter(name).WorldId != scene)
                throw new InvalidOperationException("角色或桌面已切换。");
            switch (type)
            {
                case "place":
                    world.Place(name, new(Read("item"), 1), Point("x"), Point("y"), body.GetProperty("id").GetString(), scene);
                    break;
                case "grant":
                    world.Grant(name, new(Read("item"), body.GetProperty("quantity").GetInt32()));
                    break;
                case "editNeeds":
                    world.EditNeeds(name, body.GetProperty("original").Deserialize<WorldNeeds>(Json)!,
                        body.GetProperty("needs").Deserialize<WorldNeeds>(Json)!);
                    break;
                case "quantity":
                    world.SetItemQuantity(name, Read("item"), body.GetProperty("expected").GetInt32(),
                        body.GetProperty("quantity").GetInt32(), body.GetProperty("id").GetString());
                    break;
                case "travel":
                    await world.NavigateAsync(name, Read("destination"), Point("x"), Point("y"));
                    break;
                case "roleAction":
                    try
                    {
                        string result = await world.PerformRoleActionAsync(name, scene, body.GetProperty("id").GetString(),
                            body.GetProperty("revision").GetInt64(), body.GetProperty("item").GetString());
                        if (actor == name && scene == world.Scene) await NoticeAsync(result);
                    }
                    finally { await SendAsync(new { type = "roleActionDone", scene, actor = name }); }
                    break;
                case "interact":
                    string id = Read("id");
                    if (world.Drops.FirstOrDefault(d => d.Id == id) is WorldDrop target && CanInteractDirectly(target) == false)
                        throw new InvalidOperationException("请在角色操作里选择该物品。");
                    await NoticeAsync(await world.InteractAsync(name, id));
                    break;
                case "ask":
                    try
                    {
                        (string reply, _) = await world.TalkAsync(name, Read("request"));
                        if (actor == name) await NoticeAsync(reply);
                    }
                    finally { await SendAsync(new { type = "asked" }); }
                    break;
                case "confirm":
                    await NoticeAsync(await world.ConfirmAsync(name, Read("id")));
                    break;
            }
        }
        catch (InvalidOperationException error) { await NoticeAsync(error.Message); }
        catch (Exception error) { logger.LogError(error, "桌面世界交互失败"); }
    }

    void Refresh()
    {
        if (stop.IsCancellationRequested == false) refreshes.Writer.TryWrite(true);
    }

    async Task RefreshAsync(CancellationToken token)
    {
        try
        {
            while (await refreshes.Reader.WaitToReadAsync(token))
            {
                await Task.Delay(40, token);
                refreshes.Reader.TryRead(out _);
                try { await RenderAsync(); }
                catch (Exception error) { logger.LogError(error, "桌面世界刷新失败"); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    async Task RenderAsync()
    {
        string scene = world.Scene;
        Character[] people = characters.GetAllCharacters().Where(c => c.Owner == null &&
            world.GetCharacter(c.Name).WorldId == scene).ToArray();
        WorldDrop[] drops = world.Drops.Where(d => d.WorldId == scene).ToArray();
        IReadOnlyList<WorldObject> objects = world.GetObjects(scene);
        if (expanded == false)
        {
            int count = people.Length + drops.Length + objects.Count;
            string sceneName = world.Worlds[scene];
            if (badge == (scene, sceneName, count)) return;
            await SendAsync(new { type = "badge", scene, sceneName, count });
            badge = (scene, sceneName, count);
            return;
        }
        if (people.All(c => c.Name != actor)) actor = null;
        string? name = actor;
        WorldCharacter? person = name == null ? null : world.GetCharacter(name);
        WorldPlatform.Offer? offer = name == null ? null : world.GetOffer(name);
        SimulationWorld? simulation = SimulationWorld.Instance;
        (Dictionary<string, string> worlds, string[] abandoned) = world.ListWorlds();
        await SendAsync(new {
            type = "state", scene, worlds, abandoned,
            environment = world.GetEnvironment(scene),
            resources = simulation?.GetSceneResources(scene, drops),
            tasks = simulation?.GetSceneTasks(drops) ?? [],
            people = people.Select(c => new { c.Name, avatar = avatars.GetAvatar(c) }),
            actor = name, needs = person?.Needs,
            roleActions = name == null ? null : world.GetRoleActions(name, drops),
            catalog = person == null ? null : world.ItemNames.Select(item => new { name = item, tags = world.GetItemInfo(item).Tags }),
            items = person?.GetSlots().Select(item => new {
                item.Name, item.Quantity, item.Id, icon = world.GetIcon(item.Name),
                size = world.PlacementSize(item.Name), tags = world.GetItemInfo(item.Name).Tags
            }),
            objects = objects.Select(o => new { o.Id, o.Name, o.Icon, o.X, o.Y, tags = world.GetItemInfo(o.Name).Tags }),
            drops = drops.Select(d => {
                bool menu = simulation?.Desktop?.HasMenu(d, drops) == true;
                return new {
                    d.Id, d.Name, d.Revision, d.X, d.Y, size = world.PlacementSize(d.Name), icon = world.GetIcon(d.Name),
                    menu, title = menu ? null : world.Describe(d),
                    tags = world.GetItemInfo(d.Name).Tags, pickup = world.CanPickUp(d), interact = CanInteractDirectly(d)
                };
            }),
            offer = offer == null ? null : new { offer.Id, text = offer.ToString() }
        });
    }

    bool CanInteractDirectly(WorldDrop drop) => SimulationWorld.Instance?.Owns(drop.Name) != true && world.CanInteract(drop);

    Task NoticeAsync(string text) => SendAsync(new { type = "notice", text });
    Task SendAsync(object value) => stop.IsCancellationRequested ? Task.CompletedTask : window!.PostMessageAsync(JsonSerializer.Serialize(value, Json));
}
