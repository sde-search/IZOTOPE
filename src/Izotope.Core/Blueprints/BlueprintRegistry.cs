using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Реестр чертежей сущностей и модулей.
/// Новые чертежи (станции, расщепители, клонилки, челноки) добавляются вызовом Register без правки ядра.
/// </summary>
public sealed class BlueprintRegistry
{
    public const string ShipStarterId     = "bp_ship_starter";
    public const string HullStandardId    = "bp_hull_standard";
    public const string EngineProtiumId   = "bp_engine_protium";
    public const string ScannerModularId  = "bp_scanner_modular";
    public const string TankStandardId    = "bp_tank_standard";
    public const string LifeSupportBasicId = "bp_lifesupport_basic";

    public static BlueprintRegistry Default { get; } = CreateDefault();

    private readonly Dictionary<string, BlueprintDefinition> _byId = new(StringComparer.Ordinal);

    public void Register(BlueprintDefinition definition) =>
        _byId[definition.BlueprintId] = definition;

    public BlueprintDefinition? Get(string blueprintId) =>
        _byId.TryGetValue(blueprintId, out var def) ? def : null;

    public IReadOnlyCollection<BlueprintDefinition> All => _byId.Values;

    private static BlueprintRegistry CreateDefault()
    {
        var reg = new BlueprintRegistry();

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = ShipStarterId,
            Category = "Ship",
            ResultTemplate = EntityTemplates.PlayerShip,
            Slots =
            [
                new() { SlotId = "hull",        Kind = SlotKind.Module, AcceptsCategory = "Hull",        Required = true },
                new() { SlotId = "engine",      Kind = SlotKind.Module, AcceptsCategory = "Engine",      Required = true },
                new() { SlotId = "scanner",     Kind = SlotKind.Module, AcceptsCategory = "Scanner",     Required = true },
                new() { SlotId = "tank",        Kind = SlotKind.Module, AcceptsCategory = "Tank",        Required = true },
                new() { SlotId = "lifesupport", Kind = SlotKind.Module, AcceptsCategory = "LifeSupport", Required = true },
                new() { SlotId = "utility",     Kind = SlotKind.Module, AcceptsCategory = "Utility",     Required = false },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = HullStandardId,
            Category = "Hull",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new()
                {
                    SlotId = "frame",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Bullder, SubstanceLedgers.ArmorPlate],
                    MinMass = 500_000,
                    MaxMass = 50_000_000,
                    Required = true,
                },
                new()
                {
                    SlotId = "coating",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Polymer, SubstanceLedgers.AeroGel, SubstanceLedgers.ArmorPlate],
                    MinMass = 0,
                    MaxMass = 20_000_000,
                    Required = false,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = EngineProtiumId,
            Category = "Engine",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new()
                {
                    SlotId = "chamber",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Bullder, SubstanceLedgers.Supercond, SubstanceLedgers.RadCore],
                    MinMass = 200_000,
                    MaxMass = 20_000_000,
                    Required = true,
                },
                new()
                {
                    SlotId = "insulation",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.AeroGel, SubstanceLedgers.Polymer],
                    MinMass = 0,
                    MaxMass = 10_000_000,
                    Required = false,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = ScannerModularId,
            Category = "Scanner",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new()
                {
                    SlotId = "logic",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Circuit, SubstanceLedgers.Silicium],
                    MinMass = 100_000,
                    MaxMass = 10_000_000,
                    Required = true,
                },
                new()
                {
                    SlotId = "optics",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.QuantumLens, SubstanceLedgers.Silicium],
                    MinMass = 0,
                    MaxMass = 10_000_000,
                    Required = false,
                },
                new()
                {
                    SlotId = "accelerator",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Supercond, SubstanceLedgers.Xenium, SubstanceLedgers.Signal, SubstanceLedgers.Anomaly],
                    MinMass = 0,
                    MaxMass = 100_000_000,
                    Required = false,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = TankStandardId,
            Category = "Tank",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new()
                {
                    SlotId = "shell",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Bullder, SubstanceLedgers.Polymer, SubstanceLedgers.ArmorPlate],
                    MinMass = 200_000,
                    MaxMass = 50_000_000,
                    Required = true,
                },
            ],
        });

        reg.Register(new BlueprintDefinition
        {
            BlueprintId = LifeSupportBasicId,
            Category = "LifeSupport",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new()
                {
                    SlotId = "crew",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Vita, SubstanceLedgers.BioGel],
                    MinMass = 100_000,
                    MaxMass = 10_000_000,
                    Required = true,
                },
            ],
        });

        ContainerBlueprint.Register(reg);
        CelestialBlueprintCatalog.RegisterAll(reg);

        return reg;
    }
}
