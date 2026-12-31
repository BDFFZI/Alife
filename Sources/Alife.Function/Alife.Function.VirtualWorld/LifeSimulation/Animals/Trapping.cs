using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    internal void RegisterWildlife(string name, string asset)
    {
        sourceSounds.Add(name, new(asset, SoundTrack.Animal, 42));
        string[] foods = InteractionRules.WildlifeFood[name];
        usableItems.UnionWith(foods);
        RegisterItem(name, new(GetIcon(asset), "animal", 46, 38,
            RenderIcon: drop => GetIcon(drop.Data.Length == 0 ? asset : asset + "-caught")), "动物", "野生动物");
        RegisterInteraction(name, "野生动物", (_, drop, _) => Task.FromResult(Describe(drop)), Describe);

        string Describe(WorldDrop drop, EntityProfile? profile = null)
        {
            if (drop.Data.Length != 0) return "已捕获，可收起";
            string favorites = string.Join("、", foods);
            profile?.Details.Add(new("捕获", "使用陷阱"));
            profile?.Details.Add(new("喜食", favorites));
            return $"野生 · 可用陷阱捕捉 · 喜食{favorites}";
        }
    }

    internal void Take(string actor, WorldDrop drop)
    {
        RequireCaught(drop);
        platform.PickUp(actor, drop.Id);
    }

    internal bool IsCoveredTrap(WorldDrop drop, IReadOnlyList<WorldDrop> drops) =>
        drop.Name == Trap && drops.Any(animal => animal.Data == drop.Id && animal.WorldId == drop.WorldId
            && animal.X == drop.X && animal.Y == drop.Y);

    internal string? BaitIcon(WorldDrop drop) =>
        drop.Name == Trap && drop.Data.Length > 0 ? LocalIcon(items[drop.Data].Icon) : null;

    const string Trap = "陷阱";

    void RequireCaught(WorldDrop drop)
    {
        if (InteractionRules.WildlifeFood.ContainsKey(drop.Name) && drop.Data.Length == 0)
            throw new InvalidOperationException($"请先用陷阱捕捉{drop.Name}。");
    }

    void RegisterTrap()
    {
        RegisterItem(Trap, new(GetIcon("trap"), "furniture", 68, 64), "工具", "捕捉");
        RegisterInteraction(Trap, "陷阱诱捕", Bait, Describe);

        static string Describe(WorldDrop trap, EntityProfile? profile = null)
        {
            if (trap.Data.Length > 0) return $"诱饵 · {trap.Data}";
            if (profile != null)
                foreach (string food in profile.Available)
                    if (CanBait(food)) profile.Offer("放诱饵", food);
            return "已布设 · 路过即可触发";
        }

        static bool CanBait(string item) => InteractionRules.WildlifeFood.Values.Any(foods => foods.Contains(item));

        Task<string> Bait(string actor, WorldDrop trap, string? item)
        {
            if (item == null) return Task.FromResult(Describe(trap));
            if (IsCoveredTrap(trap, platform.Drops)) throw new InvalidOperationException("请先收起捕获的动物。");
            if (trap.Data.Length > 0) throw new InvalidOperationException("陷阱已有诱饵。");
            if (CanBait(item) == false)
                throw new InvalidOperationException("野生动物不吃这种食物。");
            platform.UpdateDrop(actor, trap, item, [new(item, 1)], []);
            return Task.FromResult($"已放入{item}。");
        }
    }

    bool ApproachTrap(WorldDrop animal, List<WorldDrop> traps, ref double x, ref double y)
    {
        string[] foods = InteractionRules.WildlifeFood[animal.Name];
        WorldDrop? lure = null;
        double nearest = .3 * .3;
        foreach (WorldDrop trap in traps)
        {
            if (trap.WorldId != animal.WorldId || foods.Contains(trap.Data) == false) continue;
            double distance = Math.Pow(trap.X - animal.X, 2) + Math.Pow(trap.Y - animal.Y, 2);
            if (distance >= nearest) continue;
            nearest = distance;
            lure = trap;
        }
        if (lure != null)
        {
            x = animal.X + Math.Clamp(lure.X - animal.X, -.06, .06);
            y = animal.Y + Math.Clamp(lure.Y - animal.Y, -.06, .06);
        }

        Size screen = application.GetScreenSize();
        float scale = application.GetDpiScale();
        double reachX = (items[Trap].Width + items[animal.Name].Width) * scale / (2 * screen.Width);
        double reachY = (items[Trap].Height + items[animal.Name].Height) * scale / (2 * screen.Height);
        // 检查整段移动轨迹，避免动物一步跨过未放诱饵的陷阱。
        foreach (WorldDrop trap in traps)
        {
            if (trap.WorldId != animal.WorldId) continue;
            double start = 0, end = 1;
            if (Crosses(animal.X - trap.X, x - animal.X, reachX) == false ||
                Crosses(animal.Y - trap.Y, y - animal.Y, reachY) == false) continue;
            traps.Remove(trap);
            if (platform.TryEditWorld([new(animal, trap.Id, Position: (trap.X, trap.Y)), new(trap, "")]))
                Play(animal, "harvest");
            return true;

            bool Crosses(double offset, double delta, double reach)
            {
                if (delta == 0) return Math.Abs(offset) <= reach;
                double first = (-reach - offset) / delta, last = (reach - offset) / delta;
                start = Math.Max(start, Math.Min(first, last));
                end = Math.Min(end, Math.Max(first, last));
                return start <= end;
            }
        }
        return false;
    }
}
