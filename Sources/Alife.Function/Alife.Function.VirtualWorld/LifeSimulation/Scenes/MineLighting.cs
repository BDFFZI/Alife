using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    internal void RegisterLighting()
    {
        RegisterItem("矿灯", new(GetIcon("lantern"), "furniture", 32, 50, Usable: true), "家具", "照明", "矿洞");
        RegisterItem("矿架", new(GetIcon("support"), "furniture", 160, 146), "家具", "矿洞");
        RegisterItem("挂灯矿架", new(GetIcon("lit-support"), "furniture", 160, 146), "家具", "照明", "矿洞");
        RegisterInteraction("矿架", "矿架挂灯", Hang, (_, profile) => {
            profile?.Offer("挂灯", "矿灯");
            return "使用背包里的矿灯挂到横梁上";
        });
        RegisterInteraction("挂灯矿架", "矿架挂灯", Unhook, (_, profile) => {
            profile?.Offer("取下矿灯");
            return "照亮附近植物 · 直接互动取下矿灯";
        });

        Task<string> Hang(string actor, WorldDrop drop, string? item)
        {
            if (item != "矿灯") throw new InvalidOperationException("请使用矿灯。");
            platform.UpdateDrop(actor, drop, "", [new(item, 1)], [], "挂灯矿架");
            return Task.FromResult("矿灯已挂上横梁。");
        }

        Task<string> Unhook(string actor, WorldDrop drop, string? item)
        {
            if (item != null) throw new InvalidOperationException("请直接互动取下矿灯。");
            platform.UpdateDrop(actor, drop, "", [], [new("矿灯", 1)], "矿架");
            return Task.FromResult("矿灯已收回背包。");
        }
    }

    const int LampLight = 60;
    readonly HashSet<string> lights = new();

    WorldEnvironment EnvironmentAt(WorldDrop drop, IReadOnlyList<WorldDrop> drops)
    {
        WorldEnvironment environment = platform.GetSnapshotEnvironment(drop.WorldId);
        if (environment.Light < LampLight && drops.Any(other => lights.Contains(other.Name) && Nearby(drop, other)))
            return environment with { Light = LampLight };
        return environment;
    }
}
