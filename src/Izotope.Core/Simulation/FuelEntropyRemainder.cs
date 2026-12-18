using System.Text.Json;
using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный накопитель дробных остатков расхода топлива (‰ кванта).
/// 1000‰ накапливаются в 1 квант космической пыли для ENTROPY_SINK.
/// </summary>
public readonly record struct FuelEntropyRemainder(int Permille, long? LastTurn)
{
    public const string StateKey = "fuel.entropy";
    public const int Scale = 1000;

    public static FuelEntropyRemainder FromStateJson(string? stateJson)
    {
        if (string.IsNullOrWhiteSpace(stateJson))
            return default;

        try
        {
            using var doc = JsonDocument.Parse(stateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var fuel)
                || fuel.ValueKind != JsonValueKind.Object)
                return default;

            var permille = 0;
            if (fuel.TryGetProperty("remainderPermille", out var rem)
                && rem.TryGetInt32(out var parsedPermille))
                permille = Math.Clamp(parsedPermille, 0, Scale - 1);

            long? turn = null;
            if (fuel.TryGetProperty("lastTurn", out var last)
                && last.ValueKind == JsonValueKind.Number
                && last.TryGetInt64(out var parsedTurn))
                turn = parsedTurn;

            return new FuelEntropyRemainder(permille, turn);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>
    /// Добавляет дробный остаток часа; возвращает новое состояние и целые кванты пыли.
    /// Повторный вызов в тот же ход остаток не удваивает.
    /// </summary>
    public (FuelEntropyRemainder Next, UInt128 DustQuanta) Accrue(UInt128 remainderPermille, long turn)
    {
        if (LastTurn == turn)
            return (this, UInt128.Zero);

        var total = new UInt128(0, (ulong)Math.Max(0, Permille)) + remainderPermille;
        var dust = total / (UInt128)Scale;
        var next = new FuelEntropyRemainder((int)(total % (UInt128)Scale), turn);
        return (next, dust);
    }

    /// <summary>JSON значения для world_entities.state[StateKey].</summary>
    public string ToJson()
    {
        var body = new Dictionary<string, object?> { ["remainderPermille"] = Permille };
        if (LastTurn.HasValue)
            body["lastTurn"] = LastTurn.Value;
        return JsonSerializer.Serialize(body);
    }
}
