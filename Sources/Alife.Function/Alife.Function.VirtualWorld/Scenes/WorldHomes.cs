using System;
using System.Collections.Immutable;
using System.Linq;
using Alife.Framework;

namespace Alife.Function.VirtualWorld;

public sealed partial class WorldPlatform
{
    internal void DeleteAbandonedWorld(string id)
    {
        WorldEntityChange[] changes;
        lock (gate)
        {
            if (id.StartsWith(HomePrefix, StringComparison.Ordinal) == false || ListWorlds().Abandoned.Contains(id) == false)
                throw new InvalidOperationException("只能删除已遗弃的家。");
            foreach (Character character in characters.GetAllCharacters())
                if (character.Owner == null && state.Characters.GetValueOrDefault(character.Name)?.WorldId == id)
                    throw new InvalidOperationException($"请先让{character.Name}离开这个家。");

            WorldState next = state;
            foreach ((string name, WorldCharacter person) in state.Characters)
                if (person.WorldId == id)
                    next = next.WithCharacter(name, person with { WorldId = Desktop, X = null, Y = null, Activity = null });
            WorldDrop[] removed = state.Drops.Values.Where(drop => drop.WorldId == id).ToArray();
            Save(next with { Homes = state.Homes.Remove(id), Drops = state.Drops.RemoveRange(removed.Select(drop => drop.Id)) });
            objectsByWorld.Remove(id);
            if (viewedScene == id) viewedScene = Desktop;
            changes = Array.ConvertAll(removed, drop => new WorldEntityChange(drop, null));
        }
        RefreshVisibility();
        NotifyEntities(changes);
    }

    const string HomePrefix = "home:";
    Character[] residents;

    sealed partial record WorldState
    {
        public ImmutableHashSet<string> Homes { get; init; } = [];
    }

    void OnResidentsChanged()
    {
        lock (gate)
        {
            Character[] current = characters.GetAllCharacters().ToArray();
            // 空家也要留在存档里，不能靠最后一件物品维持入口。
            ImmutableHashSet<string> homes = state.Homes.Union(residents.Except(current)
                .Where(character => character.Owner == null).Select(character => HomePrefix + character.Name));
            if (homes != state.Homes) Save(state with { Homes = homes });
            residents = current;
        }
        Notify();
    }
}
