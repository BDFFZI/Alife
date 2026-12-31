using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.DeskPet;

namespace Alife.Function.VirtualWorld;

public sealed partial record WorldCharacter
{
    public string WorldId { get; init; } = WorldPlatform.Desktop;
    public double? X { get; init; }
    public double? Y { get; init; }
}

public sealed partial class WorldPlatform
{
    public async Task<WorldCharacter> LocateAsync(string name)
    {
        IDeskPet? pet = FindPet(name);
        if (pet == null) return SetPosition(name, null, null, null);
        return SetPosition(name, null, await pet.GetPosition());
    }

    public async Task<WorldCharacter> NavigateAsync(string name, string worldId, double x, double y)
    {
        ValidatePosition(x, y);
        RequireWorld(worldId);
        IDeskPet? pet = FindPet(name);
        if (pet == null) return SetPosition(name, worldId, null, null);
        Size screen = application.GetScreenSize();
        Vector2 target = new((float)(screen.Width * x), (float)(screen.Height * y));
        return SetPosition(name, worldId, await WalkAsync(pet, target));
    }

    public async Task PlayMotionAsync(string name, params string[] options)
    {
        IDeskPet? pet = FindPet(name);
        if (pet == null) return;
        string? motion = pet.SupportedMotions.FirstOrDefault(value => options.Contains(value, StringComparer.OrdinalIgnoreCase));
        if (motion != null) await pet.ShowMotion(motion);
    }

    public bool IsNear(string name, string worldId, double x, double y)
    {
        WorldCharacter person = GetCharacter(name);
        if (person.WorldId != worldId) return false;
        if (HasPosition(name) == false) return true;
        return person.X is double px && person.Y is double py && WithinReach(px - x, py - y);
    }

    internal async Task PickUpGroundItemAsync(string name, WorldDrop drop, RectangleF bounds)
    {
        if (GetCharacter(name).WorldId != drop.WorldId) throw new InvalidOperationException("所在世界已变化。");
        IDeskPet? pet = FindPet(name);
        Vector2? distance = null;
        if (pet is IDeskPetBody body)
        {
            Vector2 ground = new Vector2(bounds.Left + bounds.Width / 2, bounds.Bottom) * application.GetDpiScale();
            Vector2 center = await WalkAsync(pet, ground - body.FootOffset);
            SetPosition(name, null, center);
            distance = center + body.FootOffset - ground;
        }
        else await NavigateAsync(name, drop.WorldId, drop.X, drop.Y);

        PickUp(name, drop.Id, current => {
            if (current != drop) throw new InvalidOperationException("拾取目标已变化。");
            if (distance is not Vector2 delta)
            {
                RequireNear(name, drop.WorldId, drop.X, drop.Y);
                return;
            }
            RequireWorld(drop.WorldId);
            Size screen = application.GetScreenSize();
            if (GetCharacter(name).WorldId != drop.WorldId || WithinReach((double)delta.X / screen.Width, (double)delta.Y / screen.Height) == false)
                throw new InvalidOperationException("无法到达物品附近。");
        });
    }

    internal (string Actor, string Viewer, string Visibility) Presence(string name)
    {
        string world = GetCharacter(name).WorldId;
        string scene = Scene;
        string display = HasPosition(name)
            ? (world == scene ? "桌宠可显示" : "桌宠不可见，仍可聊天")
            : (world == scene ? "同场景，无活动桌宠" : "跨场景，无活动桌宠");
        return (world, scene, display);
    }

    internal bool HasPosition(string name) => FindPet(name) != null;

    ChatActivitySystem activities = null!;
    IAlifeApplication application = null!;

    void ConnectScenes(ChatActivitySystem chats, IAlifeApplication app)
    {
        activities = chats;
        application = app;
        activities.Activated += OnActivated;
        activities.Deactivating += OnDeactivating;
        foreach (ChatActivity activity in activities.GetAllChatActivities()) OnActivated(activity);
        characters.CharacterListChanged += RefreshVisibility;
    }

    async Task DisconnectScenesAsync()
    {
        characters.CharacterListChanged -= RefreshVisibility;
        activities.Activated -= OnActivated;
        activities.Deactivating -= OnDeactivating;
        foreach (ChatActivity activity in activities.GetAllChatActivities().ToArray())
        {
            OnDeactivating(activity);
            await UpdateVisibilityAsync(activity, true);
        }
    }

    void OnActivated(ChatActivity activity)
    {
        activity.Container.InstanceCreated += OnInstanceCreatedAsync;
        _ = AlifeUtility.SafeInvokeAsync(() => UpdateVisibilityAsync(activity));
    }

    void OnDeactivating(ChatActivity activity) => activity.Container.InstanceCreated -= OnInstanceCreatedAsync;

    Task OnInstanceCreatedAsync(object instance) =>
        instance is IDeskPet and ChatBehaviour { IsAwaked: true } module
            ? UpdateVisibilityAsync(module.ChatActivity) : Task.CompletedTask;

    void RefreshVisibility()
    {
        foreach (ChatActivity activity in activities.GetAllChatActivities())
            _ = AlifeUtility.SafeInvokeAsync(() => UpdateVisibilityAsync(activity));
    }

    Task UpdateVisibilityAsync(ChatActivity activity, bool restore = false)
    {
        if (activity.Character.Owner != null || FindPet(activity) is not { } pet) return Task.CompletedTask;
        return pet.SetVisibleAsync(restore || GetCharacter(activity.Character.Name).WorldId == Scene);
    }

    void RequireNear(string name, string worldId, double x, double y)
    {
        RequireWorld(worldId);
        if (IsNear(name, worldId, x, y) == false) throw new InvalidOperationException("请先进入物品所在的桌面，有位置时还需靠近物品。");
    }

    WorldCharacter SetPosition(string name, string? worldId, double? x, double? y)
    {
        WorldCharacter next;
        lock (gate)
        {
            WorldCharacter person = GetCharacter(name);
            if (worldId != null) RequireWorld(worldId);
            next = person with { WorldId = worldId ?? person.WorldId, X = x, Y = y };
            if (next == person) return person;
            Save(state.WithCharacter(name, next));
        }
        if (worldId != null) RefreshVisibility();
        Notify();
        return next;
    }

    IDeskPet? FindPet(string name) => FindPet(activities.GetChatActivity(RequireCharacter(name)));

    static IDeskPet? FindPet(ChatActivity? activity) =>
        activity?.Container.Instances.OfType<IDeskPet>().FirstOrDefault(pet => pet is not ChatBehaviour { IsAwaked: false });

    static bool WithinReach(double dx, double dy) => dx * dx + dy * dy <= .16 * .16;

    static async Task<Vector2> WalkAsync(IDeskPet pet, Vector2 target)
    {
        await pet.Move(target - await pet.GetPosition(), .6f);
        return await pet.GetPosition();
    }

    WorldCharacter SetPosition(string name, string? worldId, Vector2 point)
    {
        Size screen = application.GetScreenSize();
        return SetPosition(name, worldId, Math.Clamp((double)point.X / screen.Width, 0, 1), Math.Clamp((double)point.Y / screen.Height, 0, 1));
    }
}
