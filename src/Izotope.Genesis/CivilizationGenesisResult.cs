using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>Результат детерминированного отбора NPC-цивилизаций при Genesis.</summary>
public sealed class CivilizationGenesisResult
{
    public IReadOnlyList<WorldEntityRecord> All { get; init; } = [];
    public IReadOnlyList<WorldEntityRecord> Entities { get; init; } = [];
    public IReadOnlyList<CivilizationProfileRecord> Profiles { get; init; } = [];
    public int SpaceCount { get; init; }
    public int PlanetCount { get; init; }
    public int TotalCount => SpaceCount + PlanetCount;
}
