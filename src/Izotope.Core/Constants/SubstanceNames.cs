namespace Izotope.Core.Constants;

/// <summary>
/// Человеко-читаемые названия веществ для вывода в консоль и диагностику.
/// </summary>
public static class SubstanceNames
{
    private static readonly Dictionary<uint, string> Precursors = new()
    {
        [1] = "Anchor", [2] = "Flow", [3] = "Bond", [4] = "Boundary",
        [5] = "Impulse", [6] = "Decay", [7] = "Signal", [8] = "Anomaly",
    };

    private static readonly Dictionary<uint, string> Compounds = new()
    {
        [101] = "Protium", [102] = "Bullder", [103] = "Circuit",
        [104] = "Aqua", [105] = "Nebulite", [106] = "Lithos",
        [107] = "Substrate", [108] = "Vita", [109] = "Helios",
    };

    public static string PrecursorName(LedgerId id) =>
        Precursors.GetValueOrDefault(id.Value, $"P{id.Value}");

    public static string CompoundName(LedgerId id) =>
        Compounds.GetValueOrDefault(id.Value, $"C{id.Value}");
}