using System;
using System.Collections.Generic;
using System.Linq;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record NaturalItem(string Name, double X, double Y);

internal abstract class NaturalScene(string id, string name, string ambience, WorldEnvironment environment,
    string[] resources, int limit, int refillHours, NaturalItem[] layout)
{
    internal string Id { get; } = id;
    internal WorldEnvironment Environment { get; } = environment;
    internal string Name { get; } = name;
    internal string Ambience { get; } = ambience;

    internal string[] Resources { get; } = resources;
    internal int Limit { get; } = limit;
    internal int RefillHours { get; } = refillHours;
    internal NaturalItem[] Layout { get; } = layout;
    internal abstract void RegisterItems(SimulationWorld world);

    internal virtual long NextRefill(long from) => from + RefillHours * 3600;

    internal int CountResources(IReadOnlyList<WorldDrop> drops) =>
        drops.Count(d => d.WorldId == Id && Resources.Contains(d.Name));

    internal bool HasRoom(IReadOnlyList<WorldDrop> drops) => CountResources(drops) < Limit;

    internal NaturalItem? Replenish(IReadOnlyList<WorldDrop> drops, Random random)
    {
        if (HasRoom(drops) == false) return null;
        WorldDrop[] nearby = drops.Where(drop => drop.WorldId == Id).ToArray();
        string name = Resources[random.Next(Resources.Length)];
        return FindSpace(nearby, new(name, .1 + random.NextDouble() * .8, .18 + random.NextDouble() * .68), random);
    }

    internal static NaturalItem? FindSpace(IReadOnlyList<WorldDrop> nearby, NaturalItem item, Random random)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (nearby.All(drop => Math.Abs(item.X - drop.X) >= .16 || Math.Abs(item.Y - drop.Y) >= .16)) return item;
            item = item with { X = .1 + random.NextDouble() * .8, Y = .18 + random.NextDouble() * .68 };
        }
        return null;
    }
}
