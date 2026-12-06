namespace Izotope.Core.Constants;

/// <summary>
/// Префиксы ярусов для названий веществ.
///   T0 ⬡   — Прекурсоры (фундамент, 8 шт.)
///   T1 ▫   — Первичные соединения (12 шт.)
///   T2 ◻   — Промышленные материалы (16 шт.)
///   T3 ◆   — Природные конгломераты (22 шт.)
/// </summary>
public static class SubstanceNames
{
    private static readonly Dictionary<uint, string> T0 = new()
    {
        [1] = "⬡Anchor", [2] = "⬡Flow", [3] = "⬡Bond", [4] = "⬡Boundary",
        [5] = "⬡Impulse", [6] = "⬡Decay", [7] = "⬡Signal", [8] = "⬡Anomaly",
    };

    private static readonly Dictionary<uint, string> T1 = new()
    {
        [101] = "▫Protium", [102] = "▫Aqua", [103] = "▫Ferrum", [104] = "▫Silicium",
        [105] = "▫Carbon", [106] = "▫Nebulite", [107] = "▫Plasmite", [108] = "▫Isotope",
        [109] = "▫Aegis", [110] = "▫Catalyst", [111] = "▫Cryogen", [112] = "▫Xenium",
    };

    private static readonly Dictionary<uint, string> T2 = new()
    {
        [201] = "◻Bullder", [202] = "◻Circuit", [203] = "◻Lithos", [204] = "◻Substrate",
        [205] = "◻Vita", [206] = "◻Helios", [207] = "◻Polymer", [208] = "◻Supercond",
        [209] = "◻RadCore", [210] = "◻AeroGel", [211] = "◻BioGel", [212] = "◻SynthGas",
        [213] = "◻ArmorPlate", [214] = "◻QuantumLens", [215] = "◻HyperFuel", [216] = "◻Slag",
    };

    private static readonly Dictionary<uint, string> T3 = new()
    {
        [301] = "◆SolarCore", [302] = "◆CoronaPlasma", [303] = "◆MagnetarCrust", [304] = "◆DwarfAsh",
        [305] = "◆BasaltRegolith", [306] = "◆IronVeins", [307] = "◆SilicateSand", [308] = "◆RadShale",
        [309] = "◆FertileSilt", [310] = "◆Permafrost", [311] = "◆CloudGas", [312] = "◆StormAmmonia",
        [313] = "◆MetallicHydrogen", [314] = "◆DeepCoreSlurry", [315] = "◆Chondrite", [316] = "◆CometIce",
        [317] = "◆VoidDust", [318] = "◆DerelictScrap", [319] = "◆XenoCrystal", [320] = "◆SporeAmber",
        [321] = "◆TachyonCondensate", [322] = "◆EntropyShard",
    };

    /// <summary>Возвращает полное имя с префиксом яруса для любого LedgerId.</summary>
    public static string GetName(LedgerId id) => id.Value switch
    {
        >= 1 and <= 8 => T0.GetValueOrDefault(id.Value, $"⬡S{id.Value}"),
        >= 101 and <= 112 => T1.GetValueOrDefault(id.Value, $"▫C{id.Value}"),
        >= 201 and <= 216 => T2.GetValueOrDefault(id.Value, $"◻M{id.Value}"),
        >= 301 and <= 322 => T3.GetValueOrDefault(id.Value, $"◆N{id.Value}"),
        _ => $"?{id.Value}",
    };

    /// <summary>Только имя прекурсора (без префикса, для консоли/вертикальных выводов).</summary>
    public static string PrecursorName(LedgerId id) =>
        T0.TryGetValue(id.Value, out var n) ? n[1..] : $"P{id.Value}";

    /// <summary>Только базовое имя соединения (без префикса).</summary>
    public static string CompoundName(LedgerId id) => GetName(id)[1..];
}
