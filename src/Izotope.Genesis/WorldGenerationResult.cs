using Izotope.Core.Constants;
using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Результат генерации мира.
/// </summary>
public sealed class WorldGenerationResult
{
    public int TotalStars { get; init; }
    public int TotalPlanets { get; init; }
    public bool HasPlayerShip { get; init; }
    public long PlayerShipId { get; init; }
    public long PlayerShipX { get; init; }
    public long PlayerShipY { get; init; }
    public int TotalCivilizations { get; init; }
    public int SpaceCivilizations { get; init; }
    public int PlanetCivilizations { get; init; }

    /// <summary>Сырой API-ключ стартового игрока (выводится один раз).</summary>
    public string? PlayerApiKey { get; init; }

    /// <summary>Итоговые массы на телах: нужны для сверки эмиссии.</summary>
    public IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> MintToEntity { get; init; } = [];

    /// <summary>Полный список сущностей после генерации (для детерминированных проверок).</summary>
    public IReadOnlyList<WorldEntityRecord> Entities { get; init; } = [];

    /// <summary>Построенный план синтеза (для детерминированных проверок).</summary>
    public GenesisSynthesisPlan? Plan { get; init; }
}