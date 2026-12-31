using System;
using System.Collections.Generic;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.LifeSimulation;

namespace Alife.Function.VirtualWorld;

public sealed record WorldNeeds(int Satiety, int Hydration, int Cleanliness, int Energy)
{
    internal WorldNeeds Add(WorldNeeds delta) => new(
        Limit(Satiety, delta.Satiety), Limit(Hydration, delta.Hydration),
        Limit(Cleanliness, delta.Cleanliness), Limit(Energy, delta.Energy));

    static int Limit(int value, int delta) => (int)Math.Clamp((long)value + delta, 0, 100);
}

public sealed partial record WorldCharacter
{
    public WorldNeeds Needs { get; init; } = new(100, 100, 100, 100);
    public long? NeedsCheckedAt { get; init; }

    internal WorldCharacter AdvanceNeeds(long now, SurvivalPressureConfig? config, FurnitureActivity? rest = null, long elapsed = 0)
    {
        if (config is { SatietyLoss: 0, HydrationLoss: 0, CleanlinessLoss: 0, EnergyLoss: 0 }) config = null;
        long last = NeedsCheckedAt ?? now;
        WorldNeeds needs = Needs;
        // 同秒先扣再恢复。两次扣减之间可合并恢复，满值溢出不能抵掉后续消耗。
        if (rest != null)
        {
            long due = now - elapsed + rest.Seconds;
            while (due <= now)
            {
                Deduct(due);
                long until = config == null ? now : Math.Min(now, last + config.IntervalSeconds - 1);
                long span = (1 + (until - due) / rest.Seconds) * rest.Seconds;
                needs = needs.Add(rest.GainFor(span, needs));
                if (rest.IsTimed) break;
                due += span;
            }
        }
        Deduct(now);
        long? checkedAt = config == null ? null : last;
        return needs == Needs && checkedAt == NeedsCheckedAt ? this : this with { Needs = needs, NeedsCheckedAt = checkedAt };

        void Deduct(long until)
        {
            if (config == null) return;
            long periods = (until - last) / config.IntervalSeconds;
            if (periods <= 0) return;
            int Loss(int amount) => -(int)Math.Min(100, periods * amount);
            needs = needs.Add(new(Loss(config.SatietyLoss), Loss(config.HydrationLoss), Loss(config.CleanlinessLoss), Loss(config.EnergyLoss)));
            last += periods * config.IntervalSeconds;
        }
    }
}

public sealed partial class WorldPlatform
{
    public event Action<string, WorldNeeds, WorldNeeds>? NeedsChanged;

    public WorldNeeds ChangeNeeds(string name, WorldNeeds delta)
    {
        RequireCharacter(name);
        return UpdateNeeds(name, person => person with { Needs = person.Needs.Add(delta) });
    }

    internal SurvivalPressureConfig GetPressureConfig(string name, ConfigurationSystem configurations)
    {
        SurvivalPressureConfig config = (SurvivalPressureConfig)configurations.GetConfiguration(
            typeof(LifeSimulationService), RequireCharacter(name).StorageKey);
        config.Validate();
        return config;
    }

    internal void AdvanceInactiveNeeds(long now, ConfigurationSystem configurations)
    {
        Type module = typeof(LifeSimulationService);
        foreach (Character character in characters.GetAllCharacters())
        {
            if (character.Owner != null) continue;
            if (character.Modules.Contains(ModuleSystem.GetModuleId(module)) == false)
            {
                AdvanceNeeds(character.Name, now, null);
                continue;
            }
            if (activities.IsActivated(character)) continue;
            AdvanceNeeds(character.Name, now, GetPressureConfig(character.Name, configurations));
        }
    }

    internal void AdvanceNeeds(string name, long now, SurvivalPressureConfig? config) =>
        UpdateNeeds(name, person => config != null && person.Activity is { CheckedAt: > 0 } ? person : person.AdvanceNeeds(now, config));

    internal void EditNeeds(string name, WorldNeeds original, WorldNeeds input)
    {
        RequireCharacter(name);
        UpdateNeeds(name, person => person with { Needs = new(
            Edited(original.Satiety, input.Satiety, person.Needs.Satiety),
            Edited(original.Hydration, input.Hydration, person.Needs.Hydration),
            Edited(original.Cleanliness, input.Cleanliness, person.Needs.Cleanliness),
            Edited(original.Energy, input.Energy, person.Needs.Energy)) });

        static int Edited(int before, int value, int current)
        {
            if (value is < 0 or > 100) throw new InvalidOperationException("属性值须在 0 到 100 之间。");
            return before == value ? current : value;
        }
    }

    WorldNeeds UpdateNeeds(string name, Func<WorldCharacter, WorldCharacter> update)
    {
        WorldCharacter before;
        WorldCharacter after;
        lock (gate)
        {
            // 删除角色时仍要清理它留在世界存档中的活动。
            before = state.Characters.GetValueOrDefault(name, NewCharacter);
            after = update(before);
            if (before == after) return before.Needs;
            Save(state.WithCharacter(name, after));
        }
        if (before.Needs != after.Needs) NotifyCharacter(name, before.Needs, after.Needs);
        return after.Needs;
    }

    void NotifyCharacter(string name, WorldNeeds before, WorldNeeds after)
    {
        NotifyNeedsChanged(name, before, after);
        Notify();
    }

    void NotifyNeedsChanged(string name, WorldNeeds before, WorldNeeds after)
    {
        if (before != after) AlifeUtility.SafeInvoke(() => NeedsChanged?.Invoke(name, before, after));
    }
}
