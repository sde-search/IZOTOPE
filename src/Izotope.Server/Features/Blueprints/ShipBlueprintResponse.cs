using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// DTO характеристик сканера для ответа API.
/// Поля соответствуют полям ScannerSpec (record struct).
/// </summary>
public sealed class ScannerStatsDto
{
    public required string CircuitMass { get; init; }
    public required string QuantumLensMass { get; init; }
    public required string SupercondMass { get; init; }
    public required string XeniumMass { get; init; }
    public required string SignalMass { get; init; }
    public required string AnomalyMass { get; init; }
}

/// <summary>
/// DTO вычисляемых ТТХ сущности для ответа API.
/// Все UInt128 сериализуются строго как строки.
/// </summary>
public sealed class EntityComputedStatsDto
{
    public required string TotalMass { get; init; }
    public required long MaxSpeed { get; init; }
    public required string TankCapacity { get; init; }
    public required ScannerStatsDto ScannerSpec { get; init; }
    public long FuelDeltaPermille { get; init; }
    public long ShieldRating { get; init; }
    public long BioSupportRating { get; init; }

    public static EntityComputedStatsDto From(EntityComputedStats stats) => new()
    {
        TotalMass = stats.TotalMass.ToString(),
        MaxSpeed = stats.MaxSpeed,
        TankCapacity = stats.TankCapacity.ToString(),
        ScannerSpec = new()
        {
            CircuitMass = stats.ScannerSpec.CircuitMass.ToString(),
            QuantumLensMass = stats.ScannerSpec.QuantumLensMass.ToString(),
            SupercondMass = stats.ScannerSpec.SupercondMass.ToString(),
            XeniumMass = stats.ScannerSpec.XeniumMass.ToString(),
            SignalMass = stats.ScannerSpec.SignalMass.ToString(),
            AnomalyMass = stats.ScannerSpec.AnomalyMass.ToString(),
        },
        FuelDeltaPermille = stats.FuelDeltaPermille,
        ShieldRating = stats.ShieldRating,
        BioSupportRating = stats.BioSupportRating,
    };
}

/// <summary>
/// DTO материального заполнения слота для ответа API.
/// </summary>
public sealed class MaterialSlotDto
{
    public required uint LedgerId { get; init; }
    public required string Mass { get; init; }
}

/// <summary>
/// DTO дерева слотов корабля с вычисленными ТТХ (GET /api/ship/blueprint).
/// Рекурсивная структура: Children содержат вложенные модули.
/// </summary>
public sealed class ShipBlueprintResponse
{
    public required string BlueprintId { get; init; }
    public Dictionary<string, MaterialSlotDto>? Materials { get; init; }
    public Dictionary<string, ShipBlueprintResponse>? Children { get; init; }
    public required EntityComputedStatsDto Stats { get; init; }
}