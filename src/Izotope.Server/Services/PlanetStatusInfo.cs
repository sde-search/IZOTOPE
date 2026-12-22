namespace Izotope.Server.Services;

/// <summary>Положение корабля относительно планеты: space / orbit / landed.</summary>
public sealed record PlanetStatusInfo(string Status, long? PlanetId, string? PlanetName)
{
    public static PlanetStatusInfo Space { get; } = new("space", null, null);
}
