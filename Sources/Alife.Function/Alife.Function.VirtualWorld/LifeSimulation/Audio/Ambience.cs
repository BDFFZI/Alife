using System.Collections.Generic;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    // 和画面共用同一批实体。相同声源只留一份，动物走动和生产进度刷新不会重置计时。
    internal HashSet<SceneSound> Soundscape(string scene, IReadOnlyList<WorldDrop> visible)
    {
        HashSet<SceneSound> sounds = [];
        if (visible.Count == 0) return sounds;
        foreach (NaturalScene location in scenes)
            if (location.Id == scene) sounds.Add(new(location.Ambience, Interval: 46));
        foreach (WorldDrop drop in visible)
        {
            if (drop.Quantity != 1) continue;
            if (sourceSounds.TryGetValue(drop.Name, out SceneSound sound))
            {
                if (sound.Track == SoundTrack.Animal && (InteractionRules.WildlifeFood.ContainsKey(drop.Name)
                    ? drop.Data.Length > 0 : ReadAnimal(drop).Dead)) continue;
                sounds.Add(sound);
            }
            if (drop.Data.Length > 0 && ProductionSounds.TryGetValue(drop.Name, out SceneSound working) && IsReady(drop) == false)
                sounds.Add(working);
            if (InteractionRules.Washing.ContainsKey(drop.Name) && RestAt(drop)?.Actor != null)
                sounds.Add(new("pond", Interval: 18));
        }
        return sounds;
    }

    static readonly Dictionary<string, SceneSound> ProductionSounds = new() {
        ["吊锅"] = new("bubbles"), ["电饭煲"] = new("bubbles"),
        ["烧烤架"] = new("sizzle"), ["灶台"] = new("sizzle"), ["烤箱"] = new("sizzle"),
        ["工作台"] = new("loom"), ["纺车"] = new("loom"), ["织布机"] = new("loom"),
        ["黄油桶"] = new("grind"), ["石磨"] = new("grind"), ["风车"] = new("grind"),
        ["铁砧"] = new("stone"), ["水槽"] = new("pond", Interval: 18), ["榨汁机"] = new("motor")
    };

    readonly Dictionary<string, SceneSound> sourceSounds = new() {
        ["风车"] = new("windmill", SoundTrack.Windmill), ["电风扇"] = new("fan", SoundTrack.Fan),
        ["落地钟"] = new("clock", Interval: 17), ["水车"] = new("wheel", Interval: 13),
        ["喷泉"] = new("fountain", Interval: 14), ["鱼塘"] = new("pond", Interval: 18),
        ["鱼缸"] = new("bubbles"), ["海钓浮漂"] = new("pond", Interval: 18),
        ["壁炉"] = new("embers", Interval: 19), ["篝火"] = new("embers", Interval: 19),
        ["熔炉"] = new("embers", Interval: 19), ["窑炉"] = new("embers", Interval: 19),
        ["草丛"] = new("leaves", Interval: 40), ["树篱"] = new("leaves", Interval: 40)
    };
}
