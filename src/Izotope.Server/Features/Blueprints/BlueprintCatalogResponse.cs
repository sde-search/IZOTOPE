using Izotope.Core.Constants;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// DTO одного слота в каталоге чертежей (GET /api/blueprints).
/// </summary>
public sealed class BlueprintSlotDto
{
    public required string SlotId { get; init; }
    public required string Kind { get; init; }
    public bool Required { get; init; } = true;
    public string? AcceptsCategory { get; init; }
    public IReadOnlyList<uint>? AllowedLedgers { get; init; }
    public string? MinMass { get; init; }
    public string? MaxMass { get; init; }
}

/// <summary>
/// DTO одного чертежа в каталоге (GET /api/blueprints).
/// </summary>
public sealed class BlueprintCatalogResponse
{
    public required string BlueprintId { get; init; }
    public string? DisplayName { get; init; }
    public required string Category { get; init; }
    public required string ResultTemplate { get; init; }
    public string Source { get; init; } = "builtin";
    public IReadOnlyList<string> Roles { get; init; } = [];
    public required IReadOnlyList<BlueprintSlotDto> Slots { get; init; }
}