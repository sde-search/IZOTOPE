using System.Globalization;

namespace Izotope.Core.Simulation;

/// <summary>
/// Базовые настройки пересборки мира: количество звёзд/планет, seed и массы.
/// Проверяются до сохранения и передачи в Genesis.
/// </summary>
public sealed class WorldSettings
{
    public const int MinStars = 1;
    public const int MaxStars = 5_000;
    public const int MinPlanets = 0;
    public const int MaxPlanets = 20_000;
    public const string MaxMass = "1000000000000000000000000000000";

    public int Stars { get; init; } = 40;
    public int Planets { get; init; } = 300;
    public int Seed { get; init; } = 42;
    public string StarMass { get; init; } = "2000000000000000000";
    public string PlanetMass { get; init; } = "170000000000000000";
    public string StarterProtium { get; init; } = "10000";

    public static WorldSettings Default { get; } = new();

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Stars is < MinStars or > MaxStars)
            errors.Add($"Звёзд: от {MinStars} до {MaxStars}.");
        if (Planets is < MinPlanets or > MaxPlanets)
            errors.Add($"Планет: от {MinPlanets} до {MaxPlanets}.");
        if (Seed < 0)
            errors.Add("Seed: неотрицательное целое число.");
        ValidateMass(StarMass, "Масса звезды", errors, allowZero: false);
        ValidateMass(PlanetMass, "Масса планеты", errors, allowZero: false);
        ValidateMass(StarterProtium, "Стартовый протий", errors, allowZero: true);
        return errors;
    }

    private static void ValidateMass(string? value, string title, List<string> errors, bool allowZero)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !UInt128.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var mass)
            || (!allowZero && mass == UInt128.Zero))
        {
            errors.Add(allowZero
                ? $"{title}: неотрицательное целое число квантов."
                : $"{title}: положительное целое число квантов.");
            return;
        }

        if (mass > UInt128.Parse(MaxMass))
            errors.Add($"{title}: не больше {MaxMass} квантов.");
    }
}
