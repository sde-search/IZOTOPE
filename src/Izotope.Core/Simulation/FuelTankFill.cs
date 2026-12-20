using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Явный объём Protium в баке. Счёт 101 один; fill — весь Protium в баке, включая
/// установленную ячейку 101 чертежа. Версия 2 в state; старые записи без версии
/// мигрируют добавлением установленной ячейки 101.
/// </summary>
public readonly record struct FuelTankFill(UInt128 Fill)
{
    public const string StateKey = "fuel.tank";
    public const int CurrentVersion = 2;

    // Issue #19: установленная ячейка 101 входит в бак; старые state мигрируют (+ячейка), v2 — точный fill.
    public static bool TryRead(string? fullStateJson, out UInt128 fill) =>
        TryReadState(fullStateJson, out fill, out _);

    public static bool TryReadState(string? fullStateJson, out UInt128 fill, out int version)
    {
        fill = UInt128.Zero;
        version = 1;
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

            if (tank.TryGetProperty("v", out var rawVersion))
            {
                if (rawVersion.ValueKind == JsonValueKind.Number && rawVersion.TryGetInt32(out var number))
                    version = number;
                else if (rawVersion.ValueKind == JsonValueKind.String
                    && int.TryParse(rawVersion.GetString(), out var parsed))
                    version = parsed;
            }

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

    public static UInt128 Resolve(
        string? fullStateJson,
        UInt128 balanceProtium,
        UInt128 installedProtium,
        UInt128 tankCapacity)
    {
        var total = balanceProtium;
        UInt128 fill;
        if (!TryReadState(fullStateJson, out fill, out var version))
        {
            fill = CargoLedger.ShipFuelReserve(total, tankCapacity);
        }
        else if (version < CurrentVersion)
        {
            var cell = installedProtium < total ? installedProtium : total;
            fill = fill > UInt128.MaxValue - cell ? UInt128.MaxValue : fill + cell;
        }

        if (fill > tankCapacity)
            fill = tankCapacity;
        if (fill > total)
            fill = total;
        return fill;
    }

    public static UInt128 CargoProtium(UInt128 balanceProtium, UInt128 fill) =>
        balanceProtium > fill ? balanceProtium - fill : UInt128.Zero;

    /// <summary>Сколько свободного (не ячеечного) протия занято баком — для FreeCargoMass.</summary>
    public static UInt128 FreeTankReserve(UInt128 fill, UInt128 installedProtium) =>
        fill > installedProtium ? fill - installedProtium : UInt128.Zero;

    public static UInt128 Reserve(
        string? entityState,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        UInt128 tankCapacity)
    {
        var total = balances.GetValueOrDefault(SubstanceLedgers.Protium);
        var installedProtium = installed.GetValueOrDefault(SubstanceLedgers.Protium);
        return Resolve(entityState, total, installedProtium, tankCapacity);
    }

    public string ToJson() =>
        JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["fill"] = Fill.ToString(),
            ["v"] = CurrentVersion.ToString(),
        });
}
