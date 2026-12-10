using System.Text.Json;

namespace Izotope.Server.Features.Properties.Mechanics;

/// <summary>Запрос калькулятора скорости: параметры свойства и три массы.</summary>
public sealed class SpeedCalcRequest
{
    public Dictionary<string, string>? Params { get; init; }
    public JsonElement UsefulMass { get; init; }
    public JsonElement Mass { get; init; }
    public JsonElement CargoMass { get; init; }
    public JsonElement TotalMass { get; init; }
    public ulong? Seed { get; init; }
}
