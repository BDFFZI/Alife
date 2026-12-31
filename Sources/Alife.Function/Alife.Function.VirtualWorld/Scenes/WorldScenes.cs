using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Framework;

namespace Alife.Function.VirtualWorld;

public sealed record WorldEnvironment(int Light = 100, int Humidity = 50);

public sealed record WorldObject(string Id, string Name, string Icon, double X, double Y,
    Func<string, Task<string>> Interact);

public sealed partial class WorldPlatform
{
    public const string Desktop = "desktop";

    // 只缩短模型看到的编号。存档、拖放和并发校验始终使用原 ID。
    public static string ShortId(string id) => Guid.TryParseExact(id, "N", out _)
        ? (100000 + Convert.ToUInt32(id[..8], 16) % 900000).ToString(System.Globalization.CultureInfo.InvariantCulture)
        : id;

    public static string ResolveId(string code, IEnumerable<string> ids)
    {
        if (code.Length != 6) return code;
        string[] matches = ids.Where(id => ShortId(id) == code).ToArray();
        if (matches.Length > 1)
            throw new InvalidOperationException($"编号重复，改用完整 ID：{string.Join("、", matches)}");
        return matches.SingleOrDefault() ?? code;
    }

    public IReadOnlyDictionary<string, string> Worlds
    {
        get
        {
            (Dictionary<string, string> names, string[] abandoned) = ListWorlds();
            foreach (string id in abandoned) names[id] += "（已遗弃）";
            return names;
        }
    }

    internal (Dictionary<string, string> Names, string[] Abandoned) ListWorlds()
    {
        lock (gate)
        {
            Dictionary<string, string> names = worlds.ToDictionary(pair => pair.Key, pair => pair.Value.Name);
            names.Add(Desktop, "主人的桌面");
            foreach (Character character in characters.GetAllCharacters())
                if (character.Owner == null) names.Add(HomePrefix + character.Name, character.Name + "的家");
            List<string> abandoned = [];
            foreach (string id in state.Homes)
            {
                if (names.ContainsKey(id)) continue;
                names.Add(id, id[HomePrefix.Length..] + "的家");
                abandoned.Add(id);
            }
            return (names, abandoned.ToArray());
        }
    }

    public string Scene
    {
        get { lock (gate) return viewedScene == Desktop || Worlds.ContainsKey(viewedScene) ? viewedScene : Desktop; }
    }

    public IDisposable RegisterWorld(string id, string name, params WorldObject[] objects) =>
        RegisterWorld(id, name, new WorldEnvironment(), objects);

    public WorldEnvironment GetEnvironment(string worldId)
    {
        lock (gate)
        {
            RequireWorld(worldId);
            return GetSnapshotEnvironment(worldId);
        }
    }

    // 实体模拟读取的是本轮开始时的快照。住宅可能已被删除，写回时再验证实体是否仍在。
    internal WorldEnvironment GetSnapshotEnvironment(string worldId)
    {
        lock (gate) return worlds.TryGetValue(worldId, out SceneDefinition? world) ? world.Environment : new();
    }

    public IDisposable RegisterWorld(string id, string name, WorldEnvironment environment, params WorldObject[] objects)
    {
        if (environment.Light is < 0 or > 100 || environment.Humidity is < 0 or > 100)
            throw new InvalidOperationException("光照、湿度须在 0 到 100 之间。");
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (id == Desktop || id.StartsWith(HomePrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("该桌面标识已保留。");
        foreach (WorldObject obj in objects)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(obj.Id);
            ValidatePosition(obj.X, obj.Y);
        }
        Dictionary<string, WorldObject> entries = objects.ToDictionary(obj => obj.Id);
        lock (gate)
        {
            worlds.Add(id, new(name, environment));
            objectsByWorld.Add(id, entries);
        }
        RefreshVisibility();
        Notify();
        return new Registration(() => {
            lock (gate)
            {
                worlds.Remove(id);
                objectsByWorld.Remove(id);
            }
            RefreshVisibility();
            Notify();
        });
    }

    public IDisposable RegisterObject(string worldId, WorldObject obj)
    {
        ValidatePosition(obj.X, obj.Y);
        ArgumentException.ThrowIfNullOrWhiteSpace(obj.Id);
        Dictionary<string, WorldObject> entries;
        lock (gate)
        {
            RequireWorld(worldId);
            if (objectsByWorld.ContainsKey(worldId) == false) objectsByWorld.Add(worldId, new());
            entries = objectsByWorld[worldId];
            entries.Add(obj.Id, obj);
        }
        Notify();
        return new Registration(() => {
            lock (gate) entries.Remove(obj.Id);
            Notify();
        });
    }

    public IDisposable RegisterInteraction(string itemName, Func<string, WorldDrop, string?, Task<string>>? interact,
        Func<WorldDrop, string> describe) => Register(interactions, itemName, new Interaction(interact, describe));

    public IReadOnlyList<WorldObject> GetObjects(string worldId)
    {
        lock (gate)
        {
            return objectsByWorld.TryGetValue(worldId, out Dictionary<string, WorldObject>? objects)
                ? objects.Values.ToArray() : [];
        }
    }

    public void SwitchScene(string worldId)
    {
        lock (gate)
        {
            RequireWorld(worldId);
            if (worldId == viewedScene) return;
            viewedScene = worldId;
        }
        RefreshVisibility();
        Notify();
    }

    public async Task<string> InteractAsync(string name, string objectId, string? itemName = null)
    {
        await LocateAsync(name);
        Func<Task<string>> action;
        lock (gate)
        {
            string worldId = GetCharacter(name).WorldId;
            if (state.Drops.TryGetValue(objectId, out WorldDrop? drop))
            {
                RequireNear(name, drop.WorldId, drop.X, drop.Y);
                if (interactions.GetValueOrDefault(drop.Name)?.Run is not { } run)
                    throw new InvalidOperationException("该对象没有注册互动方式。");
                if (itemName != null && GetCharacter(name).StackCount(itemName) < 1)
                    throw new InvalidOperationException("背包中没有可用的该道具。");
                action = () => run(name, drop, itemName);
            }
            else
            {
                if (itemName != null) throw new InvalidOperationException("该对象不接受道具。");
                WorldObject obj = GetObjects(worldId).FirstOrDefault(item => item.Id == objectId)
                    ?? throw new InvalidOperationException("当前桌面找不到该对象。");
                RequireNear(name, worldId, obj.X, obj.Y);
                action = () => obj.Interact(name);
            }
        }
        return await action();
    }

    public void RefreshDescriptions() => Notify();

    public string Describe(WorldDrop drop)
    {
        Interaction? handler;
        lock (gate) handler = interactions.GetValueOrDefault(drop.Name);
        string summary = $"{drop.Name} × {drop.Quantity}";
        return handler == null ? summary : $"{summary} · {handler.Describe(drop)}";
    }

    internal bool CanInteract(WorldDrop drop)
    {
        lock (gate) return interactions.GetValueOrDefault(drop.Name)?.Run != null;
    }

    string viewedScene = Desktop;
    sealed record SceneDefinition(string Name, WorldEnvironment Environment);
    readonly Dictionary<string, Dictionary<string, WorldObject>> objectsByWorld = new();
    readonly Dictionary<string, SceneDefinition> worlds = new();
    sealed record Interaction(Func<string, WorldDrop, string?, Task<string>>? Run, Func<WorldDrop, string> Describe);
    readonly Dictionary<string, Interaction> interactions = new();

    void RequireScene(string id)
    {
        if (Scene != id) throw new InvalidOperationException("查看的桌面已切换，请重新拖动。");
    }

    void RequireWorld(string id)
    {
        if (Worlds.ContainsKey(id) == false) throw new InvalidOperationException("桌面未加载。");
    }
}
