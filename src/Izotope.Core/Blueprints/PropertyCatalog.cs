namespace Izotope.Core.Blueprints;

/// <summary>Встроенные свойства, у которых уже есть читатель в игре.</summary>
public static class PropertyCatalog
{
    public static readonly string[] Axes =
    [
        "density", "conductivity", "thermalResistance", "shielding",
        "energyOutput", "quantumFactor", "bioCompatibility", "decayPower",
    ];

    public static readonly string[] Roles =
    [
        "hull", "engine", "scanner", "tank", "lifesupport", "cargo", "shell", "utility",
    ];

    public static IReadOnlyList<GameProperty> BuiltIn { get; } =
    [
        new()
        {
            Id = "speed",
            Title = "Скорость",
            BuiltIn = true,
            Reader = "speed",
            ReadRoles = ["hull", "engine"],
            Axes = [new("energyOutput", false), new("density", true)],
            StarterWeights = [new("energyOutput", 700), new("density", 300)],
        },
        new()
        {
            Id = "cargo",
            Title = "Трюм",
            BuiltIn = true,
            Reader = "cargo",
            ReadRoles = ["hull"],
            Axes = [new("density", true), new("decayPower", true)],
            StarterWeights = [new("density", 500), new("decayPower", 500)],
        },
        new()
        {
            Id = "tank",
            Title = "Бак",
            BuiltIn = true,
            Reader = "tank",
            ReadRoles = ["tank"],
            Axes = [new("shielding", false)],
            StarterWeights = [new("shielding", 1000)],
        },
        new()
        {
            Id = "scanner",
            Title = "Сканер",
            BuiltIn = true,
            Reader = "scanner",
            ReadRoles = ["scanner"],
            Axes = [new("conductivity", false), new("quantumFactor", false)],
            StarterWeights = [new("conductivity", 500), new("quantumFactor", 500)],
        },
    ];

    public static bool KnownAxis(string axis) => Axes.Contains(axis);
    public static bool KnownRole(string role) => Roles.Contains(role);
}
