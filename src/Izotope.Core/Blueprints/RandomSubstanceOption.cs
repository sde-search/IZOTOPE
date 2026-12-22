using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>Вариант случайного вещества ячейки: LedgerId и вес (строкой в JSON).</summary>
public sealed class RandomSubstanceOption
{
    public uint LedgerId { get; init; }

    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Weight { get; init; } = UInt128.One;
}
