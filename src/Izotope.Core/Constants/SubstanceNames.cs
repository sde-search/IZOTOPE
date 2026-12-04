namespace Izotope.Core.Constants;

/// <summary>
/// Названия всех 58 веществ реестра docs/substances.md.
/// </summary>
public static class SubstanceNames
{
    private static readonly Dictionary<uint, string> Names = new()
    {
        // Ярус 0
        [1] = "Anchor", [2] = "Flow", [3] = "Bond", [4] = "Boundary",
        [5] = "Impulse", [6] = "Decay", [7] = "Signal", [8] = "Anomaly",

        // Ярус 1
        [101] = "Protium", [102] = "Aqua", [103] = "Ferrum", [104] = "Silicium",
        [105] = "Carbon", [106] = "Nebulite", [107] = "Plasmite", [108] = "Isotope",
        [109] = "Aegis", [110] = "Catalyst", [111] = "Cryogen", [112] = "Xenium",

        // Ярус 2
        [201] = "Bullder", [202] = "Circuit", [203] = "Lithos", [204] = "Substrate",
        [205] = "Vita", [206] = "Helios", [207] = "Polymer", [208] = "Supercond",
        [209] = "RadCore", [210] = "AeroGel", [211] = "BioGel", [212] = "SynthGas",
        [213] = "ArmorPlate", [214] = "QuantumLens", [215] = "HyperFuel", [216] = "Slag",

        // Ярус 3
        [301] = "SolarCore", [302] = "CoronaPlasma", [303] = "MagnetarCrust", [304] = "DwarfAsh",
        [305] = "BasaltRegolith", [306] = "IronVeins", [307] = "SilicateSand", [308] = "RadShale",
        [309] = "FertileSilt", [310] = "Permafrost", [311] = "CloudGas", [312] = "StormAmmonia",
        [313] = "MetallicHydrogen", [314] = "DeepCoreSlurry", [315] = "Chondrite", [316] = "CometIce",
        [317] = "VoidDust", [318] = "DerelictScrap", [319] = "XenoCrystal", [320] = "SporeAmber",
        [321] = "TachyonCondensate", [322] = "EntropyShard",
    };

    public static string GetName(LedgerId id) =>
        Names.GetValueOrDefault(id.Value, $"S{id.Value}");

    public static string PrecursorName(LedgerId id) =>
        Names.GetValueOrDefault(id.Value, $"P{id.Value}");

    public static string CompoundName(LedgerId id) =>
        Names.GetValueOrDefault(id.Value, $"C{id.Value}");
}
