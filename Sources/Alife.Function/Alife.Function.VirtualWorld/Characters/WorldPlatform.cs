using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Alife.Foundation;
using Alife.Framework;

namespace Alife.Function.VirtualWorld;

public sealed partial record WorldCharacter
{
    [JsonInclude, JsonExtensionData]
    internal Dictionary<string, JsonElement>? Extra { get; init; }
}

public sealed partial class WorldPlatform
{
    public static WorldPlatform Current { get; private set; } = null!;
    public event Action? Changed;

    public WorldCharacter GetCharacter(string name)
    {
        lock (gate)
        {
            RequireCharacter(name);
            return state.Characters.GetValueOrDefault(name, NewCharacter);
        }
    }

    sealed class Registration(Action remove) : IDisposable
    {
        Action? unregister = remove;
        public void Dispose() => System.Threading.Interlocked.Exchange(ref unregister, null)?.Invoke();
    }

    sealed partial record WorldState
    {
        public ImmutableDictionary<string, WorldCharacter> Characters { get; init; } = ImmutableDictionary<string, WorldCharacter>.Empty;

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; init; }

        public WorldState WithCharacter(string name, WorldCharacter person) =>
            this with { Characters = Characters.SetItem(name, person) };
    }

    static readonly WorldCharacter NewCharacter = new();
    readonly object gate = new();
    readonly string path;
    readonly CharacterSystem characters;
    WorldState state;

    WorldPlatform(string path, CharacterSystem characters)
    {
        this.path = path;
        this.characters = characters;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        state = File.Exists(path) ? JsonSerializer.Deserialize<WorldState>(File.ReadAllText(path))! : new();
        state.Extra?.Remove("Scene"); // 旧存档中的用户视角，角色所在世界仍由 WorldId 保存。
        residents = characters.GetAllCharacters().ToArray();
        state = state with { Homes = state.Homes.Union(state.Drops.Values.Select(drop => drop.WorldId)
            .Concat(state.Characters.Values.Select(person => person.WorldId))
            .Where(id => id.StartsWith(HomePrefix, StringComparison.Ordinal))) };
        characters.CharacterListChanged += OnResidentsChanged;
    }

    // 同一快照包含所有角色、地面物品和结算凭证。替换成功前读者始终看到上一次提交。
    void Save(WorldState next)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(next));
        // Windows 上短暂的读锁会阻止替换。只重试同一份快照，不能重跑已经部分结算的世界。
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, true);
                break;
            }
            catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && attempt < 3)
            {
                Thread.Sleep(20);
            }
        }
        state = next;
    }

    Character RequireCharacter(string name) =>
        characters.GetAllCharacters().FirstOrDefault(c => c.Name == name && c.Owner == null)
        ?? throw new InvalidOperationException("请选择普通角色。");

    IDisposable Register<T>(Dictionary<string, T> registry, string name, T value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (gate) registry.Add(name, value);
        Notify();
        return new Registration(() => {
            lock (gate) registry.Remove(name);
            Notify();
        });
    }

    void Notify() => AlifeUtility.SafeInvoke(() => Changed?.Invoke());
}
