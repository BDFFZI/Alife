using System;

namespace Alife.Function.LifeSimulation;

internal sealed record AnimalState(int RemainingSeconds, int Fullness = 65, int Mood = 60, int Health = 100, int Age = 0, bool Cared = false)
{
    public bool Dead => Health == 0;
}
internal sealed record AnimalYield(int Products, int FineProducts, int Manure);

internal static class AnimalCare
{
    internal static bool CanEat(AnimalSpecies species, string food) => food == "饲料" || food == species.FavoriteFood;

    internal static int DensityBonus(AnimalSpecies species, int neighbors) => neighbors switch {
        0 => species.Name == "牛" ? 0 : -4, <= 2 => 4, <= 4 => -6, _ => -12
    };

    internal static AnimalState Feed(AnimalState animal, AnimalSpecies species, string food)
    {
        RequireAlive(animal);
        if (CanEat(species, food) == false) throw new InvalidOperationException("这不是这只动物能吃的食物。");
        bool excess = animal.Fullness >= 80;
        return animal with {
            Fullness = Math.Min(100, animal.Fullness + 30),
            Mood = Math.Clamp(animal.Mood + (excess ? -12 : food == species.FavoriteFood ? 10 : 4), 0, 100)
        };
    }

    internal static AnimalState Comfort(AnimalState animal)
    {
        RequireAlive(animal);
        if (animal.Cared) return animal;
        return animal with { Mood = Math.Min(100, animal.Mood + 12), Cared = true };
    }

    internal static (AnimalState State, AnimalYield Yield) Advance(AnimalState animal, AnimalSpecies species, int elapsedSeconds, int neighbors, int environmentLoss = 0)
    {
        int products = 0;
        int fineProducts = 0;
        int manure = 0;
        if (animal.Dead || elapsedSeconds <= 0) return (animal, new(0, 0, 0));
        animal = animal with { RemainingSeconds = animal.RemainingSeconds - elapsedSeconds };
        while (animal.RemainingSeconds <= 0 && animal.Dead == false)
        {
            int fullness = Math.Max(0, animal.Fullness - 28);
            int mood = Math.Clamp(animal.Mood + (animal.Fullness < 25 ? -15 : 0)
                + DensityBonus(species, neighbors) - environmentLoss
                - (animal.Cared ? 0 : 4), 0, 100);
            int health = Math.Clamp(animal.Health + (fullness == 0 ? -25 : fullness >= 25 ? 5 : 0), 0, 100);
            if (fullness >= 15 && animal.Age >= 2 && health > 0)
            {
                if (mood >= 75 && health >= 80) fineProducts++;
                else products++;
            }
            if (animal.Fullness >= 30) manure++;
            animal = animal with {
                RemainingSeconds = animal.RemainingSeconds + InteractionRules.DaySeconds,
                Fullness = fullness, Health = health, Mood = mood, Cared = false, Age = Math.Min(2, animal.Age + 1)
            };
        }
        return (animal, new(products, fineProducts, manure));
    }

    static void RequireAlive(AnimalState animal)
    {
        if (animal.Dead) throw new InvalidOperationException("动物已经死亡。");
    }
}
