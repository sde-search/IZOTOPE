using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Явный объём Protium в баке. Счёт 101 один; fill — сколько из свободного остатка в баке.
/// Нет ключа в state — как раньше: min(свободный 101, ёмкость).
/// </summary>
public readonly record struct FuelTankFill(UInt128 Fill)
{
    public const string StateKey = "fuel.tank";

    public static bool TryRead(string? fullStateJson, out UInt128 fill)
    {
        fill = UInt128.Zero;
        if (string.IsNullOrWhiteSpace(fullStateJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(fullStateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var tank)
                || tank.ValueKind != JsonValueKind.Object
                || !tank.TryGetProperty("fill", out var raw))
                return false;

            if (raw.ValueKind == JsonValueKind.String
                && UInt128.TryParse(raw.GetString(), out fill))
                return true;
            if (raw.ValueKind == JsonValueKind.Number
                && raw.TryGetUInt64(out var small))
            {
                fill = small;
                return true;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    // Issue #19: установленная ячейка Protium (101) не входит в freeProtium и не попадает в fill — бак может быть 0 при 101 в корпусе.
    public static UInt128 Resolve(string? fullStateJson, UInt128 freeProtium, UInt128 tankCapacity)
    {
        UInt128 fill;
        if (!TryRead(fullStateJson, out fill))
            fill = CargoLedger.ShipFuelReserve(freeProtium, tankCapacity);
        if (fill > tankCapacity)
            fill = tankCapacity;
        if (fill > freeProtium)
            fill = freeProtium;
        return fill;
    }

    public static UInt128 CargoProtium(UInt128 freeProtium, UInt128 fill) =>
        freeProtium > fill ? freeProtium - fill : UInt128.Zero;

    public static UInt128 Reserve(
        string? entityState,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        UInt128 tankCapacity)
    {
        var free = CargoLedger.Free(
            balances.GetValueOrDefault(SubstanceLedgers.Protium),
            installed.GetValueOrDefault(SubstanceLedgers.Protium));
        return Resolve(entityState, free, tankCapacity);
    }

    public string ToJson() =>
        JsonSerializer.Serialize(new Dictionary<string, string> { ["fill"] = Fill.ToString() });
}
