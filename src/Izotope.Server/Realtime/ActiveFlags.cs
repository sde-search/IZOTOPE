namespace Izotope.Server.Realtime;

/// <summary>Флаги активности сущности в Active Set симуляции.</summary>
[Flags]
public enum ActiveFlags
{
    None = 0,
    InTransit = 1,
    IdleHarvest = 2,
    Mining = 4,
    Craft = 8,
    Construction = 16,
    Ai = 32,
    HasWave = 64,
    Aging = 128,
    Disintegration = 256,
}
