using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Фабрика деревьев слотов (SlotNode) для звёзд и планет по их фактическим массам веществ Яруса 3.
/// Гарантирует строгое совпадение FlattenTotalMaterials(node) с балансами TigerBeetle.
/// </summary>
public static class CelestialBlueprintFactory
{
    public static SlotNode? CreateForTemplate(
        string templateName,
        IReadOnlyDictionary<LedgerId, UInt128> actualMasses) =>
        templateName switch
        {
            EntityTemplates.Star => CreateStar(actualMasses),
            EntityTemplates.RockyPlanet or EntityTemplates.GasPlanet => CreatePlanet(actualMasses),
            EntityTemplates.PlayerShip => StarterShipBlueprintFactory.CreateStarterShip(),
            _ => null,
        };

    public static SlotNode CreateStar(IReadOnlyDictionary<LedgerId, UInt128> masses)
    {
        var coreMaterials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        TryPut(coreMaterials, "fusion", SubstanceLedgers.SolarCore, masses);
        TryPut(coreMaterials, "remnant", SubstanceLedgers.DwarfAsh, masses);

        var shellMaterials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        TryPut(shellMaterials, "corona", SubstanceLedgers.CoronaPlasma, masses);
        TryPut(shellMaterials, "crust", SubstanceLedgers.MagnetarCrust, masses);

        return new SlotNode
        {
            BlueprintId = CelestialBlueprintCatalog.StarBasicId,
            Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
            {
                ["core"] = new()
                {
                    BlueprintId = CelestialBlueprintCatalog.StarCoreBasicId,
                    Materials = coreMaterials,
                },
                ["shell"] = new()
                {
                    BlueprintId = CelestialBlueprintCatalog.StarShellBasicId,
                    Materials = shellMaterials,
                },
            },
        };
    }

    public static SlotNode CreatePlanet(IReadOnlyDictionary<LedgerId, UInt128> masses)
    {
        var coreMaterials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        TryPutFirst(coreMaterials, "mantle", SubstanceLedgers.BasaltRegolith, SubstanceLedgers.DeepCoreSlurry, masses);
        TryPutFirst(coreMaterials, "veins", SubstanceLedgers.IronVeins, SubstanceLedgers.MetallicHydrogen, masses);
        TryPut(coreMaterials, "isotopes", SubstanceLedgers.RadShale, masses);

        var shellMaterials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        TryPutFirst(shellMaterials, "surface", SubstanceLedgers.SilicateSand, SubstanceLedgers.CloudGas, masses);
        TryPutFirst(shellMaterials, "atmosphere", SubstanceLedgers.Permafrost, SubstanceLedgers.StormAmmonia, masses);
        TryPut(shellMaterials, "biosphere", SubstanceLedgers.FertileSilt, masses);

        return new SlotNode
        {
            BlueprintId = CelestialBlueprintCatalog.PlanetBasicId,
            Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
            {
                ["core"] = new()
                {
                    BlueprintId = CelestialBlueprintCatalog.PlanetCoreBasicId,
                    Materials = coreMaterials,
                },
                ["shell"] = new()
                {
                    BlueprintId = CelestialBlueprintCatalog.PlanetShellBasicId,
                    Materials = shellMaterials,
                },
            },
        };
    }

    private static void TryPut(
        Dictionary<string, MaterialFill> target,
        string slotId,
        LedgerId ledger,
        IReadOnlyDictionary<LedgerId, UInt128> masses)
    {
        if (masses.TryGetValue(ledger, out var mass) && mass > UInt128.Zero)
            target[slotId] = new MaterialFill(ledger, mass);
    }

    private static void TryPutFirst(
        Dictionary<string, MaterialFill> target,
        string slotId,
        LedgerId primary,
        LedgerId secondary,
        IReadOnlyDictionary<LedgerId, UInt128> masses)
    {
        if (masses.TryGetValue(primary, out var m1) && m1 > UInt128.Zero)
            target[slotId] = new MaterialFill(primary, m1);
        else if (masses.TryGetValue(secondary, out var m2) && m2 > UInt128.Zero)
            target[slotId] = new MaterialFill(secondary, m2);
    }
}
