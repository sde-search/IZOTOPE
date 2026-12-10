using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Значение и вес для правил weighted/choice.</summary>
public sealed class RandomValue
{
    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Value { get; init; }

    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Weight { get; init; } = UInt128.One;
}
