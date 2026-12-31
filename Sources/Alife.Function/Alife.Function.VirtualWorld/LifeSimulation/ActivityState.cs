using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Alife.Function.LifeSimulation;

namespace Alife.Function.VirtualWorld;

// CheckedAt 只用于离线仍流逝的活动。现场作业与持竿只保留已完成的秒数。
internal sealed record SavedActivity(WorldDrop Target, int Elapsed, long CheckedAt = 0);

public sealed partial record WorldCharacter
{
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal SavedActivity? Activity { get; init; }

    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal string? ActivityResult { get; init; }
}

public sealed partial class WorldPlatform
{
    internal string[] InactiveResters()
    {
        lock (gate) return characters.GetAllCharacters()
            .Where(c => c.Owner == null && state.Characters.GetValueOrDefault(c.Name)?.Activity is { CheckedAt: > 0 }
                && activities.IsActivated(c) == false)
            .Select(c => c.Name).ToArray();
    }

    internal string? TakeActivityResult(string actor)
    {
        lock (gate)
        {
            if (state.Characters.GetValueOrDefault(actor) is not { ActivityResult: string result } person) return null;
            Save(state.WithCharacter(actor, person with { ActivityResult = null }));
            return result;
        }
    }

    internal SavedActivity? SaveActivity(string actor, SavedActivity? next, string? result = null, int energy = 0)
    {
        UpdateNeeds(actor, person => person with {
            Activity = next, ActivityResult = result,
            Needs = energy == 0 ? person.Needs : InteractionRules.SpendEnergy(person.Needs, energy)
        });
        return next;
    }

    internal SavedActivity? SettleRest(string actor, WorldDrop target, FurnitureActivity activity, long elapsed, long now,
        SurvivalPressureConfig config, string? result = null)
    {
        bool due = elapsed >= activity.Seconds;
        SavedActivity? next = due && activity.IsTimed ? null : new(target, (int)(elapsed % activity.Seconds), now);
        UpdateNeeds(actor, person => {
            WorldCharacter updated = person.AdvanceNeeds(now, config, activity, elapsed);
            // 未到期的余量可由原始时间戳重算，结算时才将进度和收益一同落盘。
            return due ? updated with { Activity = next, ActivityResult = result } : updated;
        });
        return next;
    }
}
