namespace Izotope.Core.Constants;

/// <summary>
/// Префиксы ярусов для названий веществ (латиница, стабильный машинный формат).
///   T0_ — Прекурсоры (фундамент, 8 шт.)
///   T1_ — Первичные соединения (12 шт.)
///   T2_ — Промышленные материалы (16 шт.)
///   T3_ — Природные конгломераты (22 шт.)
/// </summary>
public static class SubstanceNames
{
    private static readonly Dictionary<uint, string> T0 = new()
    {
        [1] = "T0_Anchor", [2] = "T0_Flow", [3] = "T0_Bond", [4] = "T0_Boundary",
        [5] = "T0_Impulse", [6] = "T0_Decay", [7] = "T0_Signal", [8] = "T0_Anomaly",
    };

    private static readonly Dictionary<uint, string> T1 = new()
    {
        [101] = "T1_Protium", [102] = "T1_Aqua", [103] = "T1_Ferrum", [104] = "T1_Silicium",
        [105] = "T1_Carbon", [106] = "T1_Nebulite", [107] = "T1_Plasmite", [108] = "T1_Isotope",
        [109] = "T1_Aegis", [110] = "T1_Catalyst", [111] = "T1_Cryogen", [112] = "T1_Xenium",
    };

    private static readonly Dictionary<uint, string> T2 = new()
    {
        [201] = "T2_Bullder", [202] = "T2_Circuit", [203] = "T2_Lithos", [204] = "T2_Substrate",
        [205] = "T2_Vita", [206] = "T2_Helios", [207] = "T2_Polymer", [208] = "T2_Supercond",
        [209] = "T2_RadCore", [210] = "T2_AeroGel", [211] = "T2_BioGel", [212] = "T2_SynthGas",
        [213] = "T2_ArmorPlate", [214] = "T2_QuantumLens", [215] = "T2_HyperFuel", [216] = "T2_Slag",
    };

    private static readonly Dictionary<uint, string> T3 = new()
    {
        [301] = "T3_SolarCore", [302] = "T3_CoronaPlasma", [303] = "T3_MagnetarCrust", [304] = "T3_DwarfAsh",
        [305] = "T3_BasaltRegolith", [306] = "T3_IronVeins", [307] = "T3_SilicateSand", [308] = "T3_RadShale",
        [309] = "T3_FertileSilt", [310] = "T3_Permafrost", [311] = "T3_CloudGas", [312] = "T3_StormAmmonia",
        [313] = "T3_MetallicHydrogen", [314] = "T3_DeepCoreSlurry", [315] = "T3_Chondrite", [316] = "T3_CometIce",
        [317] = "T3_VoidDust", [318] = "T3_DerelictScrap", [319] = "T3_XenoCrystal", [320] = "T3_SporeAmber",
        [321] = "T3_TachyonCondensate", [322] = "T3_EntropyShard",
    };

    /// <summary>Возвращает полное имя с префиксом яруса для любого LedgerId.</summary>
    public static string GetName(LedgerId id) => id.Value switch
    {
        >= 1 and <= 8 => T0.GetValueOrDefault(id.Value, $"T0_S{id.Value}"),
        >= 101 and <= 112 => T1.GetValueOrDefault(id.Value, $"T1_C{id.Value}"),
        >= 201 and <= 216 => T2.GetValueOrDefault(id.Value, $"T2_M{id.Value}"),
        >= 301 and <= 322 => T3.GetValueOrDefault(id.Value, $"T3_N{id.Value}"),
        _ => $"?{id.Value}",
    };

    /// <summary>Только имя прекурсора (без префикса, для консоли/вертикальных выводов).</summary>
    public static string PrecursorName(LedgerId id) =>
        T0.TryGetValue(id.Value, out var n) ? StripTier(n) : $"P{id.Value}";

    /// <summary>Только базовое имя соединения (без префикса яруса).</summary>
    public static string CompoundName(LedgerId id) => StripTier(GetName(id));

    /// <summary>Ярус вещества: 0..3 по диапазону LedgerId, или -1 для неизвестного.</summary>
    public static int TierOf(LedgerId id) => id.Value switch
    {
        >= 1 and <= 8 => 0,
        >= 101 and <= 112 => 1,
        >= 201 and <= 216 => 2,
        >= 301 and <= 322 => 3,
        _ => -1,
    };

    private static string StripTier(string name)
    {
        var separator = name.IndexOf('_');
        return separator < 0 ? name : name[(separator + 1)..];
    }
}
