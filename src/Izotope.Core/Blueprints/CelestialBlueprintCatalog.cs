using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Базовые чертежи небесных тел: Звезда (bp_star_basic) и единый чертёж Планеты (bp_planet_basic),
/// построенные через 2 простых слоя-модуля: Ядро (core) и Оболочка (shell).
/// </summary>
public static class CelestialBlueprintCatalog
{
    public const string StarBasicId       = "bp_star_basic";
    public const string StarCoreBasicId   = "bp_star_core_basic";
    public const string StarShellBasicId  = "bp_star_shell_basic";

    public const string PlanetBasicId      = "bp_planet_basic";
    public const string PlanetCoreBasicId  = "bp_planet_core_basic";
    public const string PlanetShellBasicId = "bp_planet_shell_basic";

    public static void RegisterAll(BlueprintRegistry registry)
    {
        RegisterStar(registry);
        RegisterPlanet(registry);
    }

    private static void RegisterStar(BlueprintRegistry reg)
    {
        reg.Register(new BlueprintDefinition
        {
            BlueprintId = StarBasicId,
            Category = "Star",
            ResultTemplate = EntityTemplates.Star,
            Slots =
            [
                new() { SlotId = "core",  Kind = SlotKind.Module, AcceptsCategory = "StarCore",  Required = true },
                new() { SlotId = "shell", Kind = SlotKind.Module, AcceptsCategory = "StarShell", Required = true },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = StarCoreBasicId,
            Category = "StarCore",
            ResultTemplate = "CelestialLayer",
            Slots =
            [
                new()
                {
                    SlotId = "fusion",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.SolarCore],
                    MinMass = 1,
                    Required = true,
                },
                new()
                {
                    SlotId = "remnant",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.DwarfAsh],
                    MinMass = 0,
                    Required = false,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = StarShellBasicId,
            Category = "StarShell",
            ResultTemplate = "CelestialLayer",
            Slots =
            [
                new()
                {
                    SlotId = "corona",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.CoronaPlasma],
                    MinMass = 1,
                    Required = true,
                },
                new()
                {
                    SlotId = "crust",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.MagnetarCrust],
                    MinMass = 0,
                    Required = false,
                },
            ],
        });
    }

    private static void RegisterPlanet(BlueprintRegistry reg)
    {
        reg.Register(new BlueprintDefinition
        {
            BlueprintId = PlanetBasicId,
            Category = "Planet",
            ResultTemplate = "Planet",
            Slots =
            [
                new() { SlotId = "core",  Kind = SlotKind.Module, AcceptsCategory = "PlanetCore",  Required = true },
                new() { SlotId = "shell", Kind = SlotKind.Module, AcceptsCategory = "PlanetShell", Required = true },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = PlanetCoreBasicId,
            Category = "PlanetCore",
            ResultTemplate = "CelestialLayer",
            Slots =
            [
                new()
                {
                    SlotId = "mantle",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.BasaltRegolith, SubstanceLedgers.DeepCoreSlurry],
                    MinMass = 1,
                    Required = true,
                },
                new()
                {
                    SlotId = "veins",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.IronVeins, SubstanceLedgers.MetallicHydrogen],
                    MinMass = 0,
                    Required = false,
                },
                new()
                {
                    SlotId = "isotopes",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.RadShale],
                    MinMass = 0,
                    Required = false,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = PlanetShellBasicId,
            Category = "PlanetShell",
            ResultTemplate = "CelestialLayer",
            Slots =
            [
                new()
                {
                    SlotId = "surface",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.SilicateSand, SubstanceLedgers.CloudGas],
                    MinMass = 1,
                    Required = true,
                },
                new()
                {
                    SlotId = "atmosphere",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Permafrost, SubstanceLedgers.StormAmmonia],
                    MinMass = 0,
                    Required = false,
                },
                new()
                {
                    SlotId = "biosphere",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.FertileSilt],
                    MinMass = 0,
                    Required = false,
                },
            ],
        });
    }
}
