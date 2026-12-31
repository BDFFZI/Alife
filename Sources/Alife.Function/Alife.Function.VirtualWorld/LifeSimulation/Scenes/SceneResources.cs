using System;
using System.Collections.Generic;
using System.Linq;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed record SceneResources(int Count, int Limit, long? NextAt);

internal sealed partial class SimulationWorld
{
    internal SceneResources? GetSceneResources(string id, IReadOnlyList<WorldDrop> drops)
    {
        NaturalScene? scene = scenes.FirstOrDefault(scene => scene.Id == id);
        if (scene == null) return null;
        int count = scene.CountResources(drops);
        long due = RefillTime(id);
        return new(count, scene.Limit, count < scene.Limit && due > 0 ? due : null);
    }

    readonly NaturalScene[] scenes = [new Forest(), new Mine(), new Coast()];
    readonly Dictionary<string, long> refills;

    internal IReadOnlyList<NaturalScene> NaturalScenes => scenes;

    internal string RefillItem(string name) => saplings.GetValueOrDefault(name, name);

    void RegisterScenes()
    {
        RegisterNode("黏土堆", InteractionRules.Clay);
        RegisterTrees();
        const string path = "LifeSimulation/SettledScenes";
        HashSet<string> settled = storage.GetObject<HashSet<string>>(path) ?? [];
        foreach (NaturalScene scene in scenes)
        {
            registrations.Add(platform.RegisterWorld(scene.Id, scene.Name, scene.Environment));
            scene.RegisterItems(this);
        }
        foreach (NaturalScene scene in scenes)
        {
            if (settled.Add(scene.Id) == false) continue;
            List<WorldDrop> existing = platform.Drops.Where(drop => drop.WorldId == scene.Id).ToList();
            foreach (NaturalItem item in scene.Layout)
            {
                if (existing.Any(drop => drop.Name == item.Name)) continue;
                NaturalItem? spot = NaturalScene.FindSpace(existing, item, Random.Shared);
                if (spot != null) existing.Add(Spawn(scene, spot));
            }
            storage.SetObject(path, settled);
        }
    }

    WorldDrop Spawn(NaturalScene scene, NaturalItem item) =>
        platform.Spawn(scene.Id, new(item.Name, 1), item.X, item.Y, items[item.Name].InitialData);

    long RefillTime(string id)
    {
        lock (refills) return refills.GetValueOrDefault(id);
    }

    void Replenish(long from, long to)
    {
        bool changed = false;
        foreach (NaturalScene scene in scenes)
        {
            long saved = RefillTime(scene.Id);
            long due = saved;
            while (true)
            {
                IReadOnlyList<WorldDrop> drops = platform.Drops;
                if (scene.HasRoom(drops) == false)
                {
                    due = 0;
                    break;
                }
                if (due == 0) due = scene.NextRefill(from);
                if (to < due) break;
                NaturalItem? item = scene.Replenish(drops, Random.Shared);
                if (item != null) Spawn(scene, item with { Name = RefillItem(item.Name) });
                due = scene.NextRefill(due);
            }
            if (saved == due) continue;
            lock (refills) refills[scene.Id] = due;
            if (platform.Scene == scene.Id) platform.RefreshDescriptions();
            changed = true;
        }
        if (changed) storage.SetObject("LifeSimulation/Refill", refills);
    }
}
