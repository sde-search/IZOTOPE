using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Декларативное случайное значение: правило и его параметры.</summary>
[JsonConverter(typeof(RandomSpecJsonConverter))]
public sealed class RandomSpec
{
    public string Rule { get; init; } = "range";

    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Min { get; init; }

    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Max { get; init; }

    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Step { get; init; } = UInt128.One;

    public IReadOnlyList<RandomValue> Values { get; init; } = [];
}
