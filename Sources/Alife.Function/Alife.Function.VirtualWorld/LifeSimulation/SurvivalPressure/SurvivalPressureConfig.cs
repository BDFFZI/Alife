using System;

namespace Alife.Function.LifeSimulation;

public class SurvivalPressureConfig
{
    public int IntervalSeconds { get; set; } = 3600;
    public int SatietyLoss { get; set; } = 4;
    public int HydrationLoss { get; set; } = 4;
    public int CleanlinessLoss { get; set; } = 2;
    public int EnergyLoss { get; set; } = 4;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(IntervalSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(IntervalSeconds, 86400);
        ValidateLoss(SatietyLoss, nameof(SatietyLoss));
        ValidateLoss(HydrationLoss, nameof(HydrationLoss));
        ValidateLoss(CleanlinessLoss, nameof(CleanlinessLoss));
        ValidateLoss(EnergyLoss, nameof(EnergyLoss));
        return;

        static void ValidateLoss(int loss, string name)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(loss, name);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(loss, 100, name);
        }
    }
}
