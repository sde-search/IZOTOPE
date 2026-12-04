namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Компактная точка сущности для технической карты галактики.
/// Kind: 0 = Star, 1 = RockyPlanet, 2 = GasPlanet, 3 = PlayerShip, 255 = Other.
/// </summary>
public readonly record struct WorldMapPoint(
    long Id,
    byte Kind,
    string Name,
    long X,
    long Y);
