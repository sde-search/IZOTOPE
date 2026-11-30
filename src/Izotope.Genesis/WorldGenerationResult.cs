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
}