using System.Collections.Generic;
using Alife.Function.VirtualWorld;

namespace Alife.Function.LifeSimulation;

internal sealed partial class SimulationWorld
{
    readonly record struct AnimalEnvironment(int Neighbors, int Loss, string Description, string? Warning, string? Missing);

    AnimalEnvironment InspectHabitat(WorldDrop animal, IReadOnlyList<WorldDrop> drops, AnimalSpecies species)
    {
        bool habitat = false, shelter = false, predator = false;
        int neighbors = 0, waste = 0;
        foreach (WorldDrop other in drops)
        {
            if (other.Id == animal.Id || other.WorldId != animal.WorldId) continue;
            // 漫步不会让动物失去同一世界里已布置的住所和活动场地。
            if (other.Name == species.Habitat) habitat = true;
            if (other.Name == species.Shelter) shelter = true;
            if (Nearby(animal, other) == false) continue;
            if (other.Name == species.Predator && other.Data.Length == 0) predator = true;
            if (other.Name == InteractionRules.Manure) waste += other.Quantity;
            if (other.Quantity == 1 && InteractionRules.Livestock.ContainsKey(other.Name) && ReadAnimal(other).Dead == false) neighbors++;
        }

        WorldEnvironment environment = EnvironmentAt(animal, drops);
        int loss = 0;
        List<string> reasons = [];
        string? warning = null, missing = null;
        if (predator) Warn(12, $"有{species.Predator}！", species.Predator);
        if (waste >= 2) Warn(8, "该清粪了", InteractionRules.Manure);
        if (environment.Light < 30) Warn(4, "太暗了", "矿灯");
        if (environment.Humidity >= 80 && species.Habitat != "鱼塘" && shelter == false) Warn(4, "太潮了", species.Shelter);
        if (neighbors >= 3) warning ??= "../Icons/need-space.png";
        if (habitat == false) Missing(3, species.Habitat);
        if (shelter == false) Missing(2, species.Shelter);
        string description = loss == 0 ? "环境适宜" : $"{string.Join("、", reasons)}，每日心情 −{loss}";
        return new(neighbors, loss, description, warning, missing);

        void Warn(int penalty, string text, string item)
        {
            loss += penalty;
            reasons.Add(text);
            warning ??= ItemIcon(item);
        }

        void Missing(int penalty, string item)
        {
            loss += penalty;
            reasons.Add("缺" + item);
            missing ??= ItemIcon(item);
        }
    }
}
