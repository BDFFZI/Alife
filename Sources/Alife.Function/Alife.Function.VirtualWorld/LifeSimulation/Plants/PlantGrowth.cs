using System;
using System.Collections.Generic;

namespace Alife.Function.LifeSimulation;

internal sealed record PotState(string? Seed = null, int RemainingSeconds = 0, int Stage = 0,
    int Water = 45, int Fertility = 60,
    bool Tended = false, int Score = 0, int Stress = 0, int CareRemaining = 0, int Checks = 0)
{
    public bool Dead => Stage < 0;
    public bool Mature => Stage == 3;
    internal int Quality => Checks == 0 ? Score : 3 * Score / Checks;
    internal int UntilMature(Crop crop) => (2 - Stage) * crop.StageSeconds + RemainingSeconds;
}

internal static class PlantGrowth
{
    internal static PotState Sow(PotState pot, string seed, string vessel = InteractionRules.Pot)
    {
        if (pot.Seed != null) throw new InvalidOperationException("花盆里已有作物。");
        Crop crop = GetCrop(seed);
        if (crop.Cultivation.Supports(vessel) == false)
            throw new InvalidOperationException($"{crop.Product}只能种在{crop.Cultivation.Vessel}里。");
        return pot with {
            Seed = seed, Stage = 0, RemainingSeconds = crop.StageSeconds, CareRemaining = crop.CareSeconds, Checks = 0,
            Score = 0, Stress = 0, Tended = false
        };
    }

    internal static PotState Tend(PotState pot) =>
        pot.Seed != null && pot.Dead == false && pot.Mature == false ? pot with { Tended = true } : pot;

    internal static PotState Water(PotState pot, int amount)
    {
        if (amount <= 0 || amount > 100) throw new InvalidOperationException("浇水量须在1到100之间。");
        return Tend(pot) with { Water = Math.Min(100, pot.Water + amount) };
    }

    internal static PotState Fertilize(PotState pot) =>
        Tend(pot) with { Fertility = Math.Min(100, pot.Fertility + InteractionRules.FertilityGain) };

    internal static (bool Dry, bool Wet, bool Severe) Moisture(Crop crop, int water, int humidity, bool hydroponic)
    {
        if (hydroponic)
            return (water < (crop.Cultivation == InteractionRules.Aquatic ? crop.IdealWater : 45), false, water <= 5);
        int available = Math.Clamp(water + (humidity - 50) / 2, 0, 100);
        return (available < crop.IdealWater - 20, available >= 95 || available > crop.IdealWater + 20, available is <= 5 or >= 95);
    }

    internal static PotState Advance(PotState pot, int elapsedSeconds, int light, int humidity, int neighbors, bool hydroponic = false)
    {
        if (pot.Seed == null || pot.Dead || pot.Mature || elapsedSeconds <= 0) return pot;
        Crop crop = GetCrop(pot.Seed);

        double rate = crop.Cultivation.GrowthRate(light, humidity);
        if (rate == 0) return pot;
        // 外观分三个阶段，照料按实际生长时间单独结算，成熟后停止耗水。
        int remaining = pot.UntilMature(crop);
        int duration = Math.Min(elapsedSeconds, (int)Math.Ceiling(remaining / rate));
        remaining -= (int)(duration * rate);
        if (pot.CareRemaining == 0) pot = pot with { CareRemaining = crop.CareSeconds, Checks = pot.Stage };
        int care = pot.CareRemaining - duration;
        while (care <= 0)
        {
            (bool dry, bool wet, bool severe) = Moisture(crop, pot.Water, humidity, hydroponic);
            int stress = severe ? pot.Stress + 1 : Math.Max(0, pot.Stress - 1);
            if (stress >= 2) return pot with { Stage = -1, Stress = stress, Tended = false };
            int points = Math.Max(0, (dry || wet ? 0 : 1) + (pot.Fertility >= 20 ? 1 : 0)
                + (pot.Tended ? 1 : 0) + DensityBonus(neighbors));
            pot = pot with {
                Fertility = Math.Max(0, pot.Fertility - InteractionRules.FertilityCost),
                Water = Math.Clamp(pot.Water - (hydroponic ? 12 : (100 - humidity) / 3 + crop.IdealWater / 10), 0, 100),
                Score = pot.Score + points, Checks = pot.Checks + 1, Stress = stress, Tended = false
            };
            care += crop.CareSeconds;
        }
        if (remaining == 0) return pot with { Stage = 3, RemainingSeconds = 0, CareRemaining = 0, Tended = false };
        int stagesLeft = (remaining - 1) / crop.StageSeconds;
        return pot with { Stage = 2 - stagesLeft, RemainingSeconds = remaining - stagesLeft * crop.StageSeconds, CareRemaining = care };
    }

    internal static int DensityBonus(int neighbors) => neighbors switch { 0 => 0, <= 2 => 1, <= 4 => -1, _ => -2 };

    internal static (string Item, int Quantity, bool Seed) Harvest(PotState pot)
    {
        if (pot.Mature == false || pot.Seed == null) throw new InvalidOperationException("作物尚未成熟。");
        Crop crop = GetCrop(pot.Seed);
        int quantity = pot.Quality switch { >= 11 => crop.Yield + 2, >= 8 => crop.Yield + 1, >= 5 => crop.Yield, _ => 1 };
        return (crop.Product, quantity, pot.Quality >= 8);
    }

    internal static PotState Empty(PotState pot) => pot with { Seed = null, Stage = 0, Score = 0, Stress = 0, Tended = false, RemainingSeconds = 0, CareRemaining = 0, Checks = 0 };
    internal static Crop GetCrop(string seed) => InteractionRules.Crops.GetValueOrDefault(seed) ?? throw new InvalidOperationException("这种种子没有种植规则。");
}
