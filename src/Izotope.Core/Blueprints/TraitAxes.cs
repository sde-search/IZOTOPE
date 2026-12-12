namespace Izotope.Core.Blueprints;

/// <summary>
/// Стабильные ключи восьми осей вещества. Ключ совпадает с полем
/// <see cref="MaterialTraits"/> и не меняется: подпись в интерфейсе — данные
/// (<c>Data/trait_axis_names.json</c>), дефолт — <c>axisNN</c>.
/// </summary>
public static class TraitAxes
{
    public const string Density = "density";
    public const string Conductivity = "conductivity";
    public const string ThermalResistance = "thermalResistance";
    public const string Shielding = "shielding";
    public const string EnergyOutput = "energyOutput";
    public const string QuantumFactor = "quantumFactor";
    public const string BioCompatibility = "bioCompatibility";
    public const string DecayPower = "decayPower";

    /// <summary>Канонический порядок осей: он же порядок полей и ползунков.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Density,
        Conductivity,
        ThermalResistance,
        Shielding,
        EnergyOutput,
        QuantumFactor,
        BioCompatibility,
        DecayPower,
    ];

    public static bool IsKnown(string? key) =>
        !string.IsNullOrEmpty(key) && All.Contains(key, StringComparer.Ordinal);

    /// <summary>Позиция оси в каноническом порядке; -1 для неизвестного ключа.</summary>
    public static int IndexOf(string key)
    {
        for (var index = 0; index < All.Count; index++)
        {
            if (string.Equals(All[index], key, StringComparison.Ordinal))
                return index;
        }

        return -1;
    }

    /// <summary>Дефолтная подпись: <c>axis00</c>…<c>axis07</c>; неизвестный ключ — как есть.</summary>
    public static string DefaultTitle(string key)
    {
        var index = IndexOf(key);
        return index < 0 ? key : $"axis{index:00}";
    }
}
