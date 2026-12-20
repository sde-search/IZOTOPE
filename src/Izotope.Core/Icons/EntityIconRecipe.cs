using Izotope.Core.Constants;

namespace Izotope.Core.Icons;

/// <summary>
/// Детерминированная 32×32 иконка сущности по виду карты и id.
/// Одинаковая пара (kind, entityId) всегда даёт тот же рисунок.
/// </summary>
public static class EntityIconRecipe
{
    private static readonly string[] Colors =
    [
        "anchor", "flow", "bond", "boundary", "impulse", "decay", "signal", "anomaly",
    ];

    public static IconRgba Render(byte mapKind, long entityId)
    {
        var seed = (int)(entityId & 0x7FFFFFFF);
        var primary = Colors[Mod(seed, Colors.Length)];
        var accent = Colors[Mod(seed / 8, Colors.Length)];

        if (mapKind == EntityTemplates.MapKindPlayerShip)
        {
            return ObjectIcon.Render(new ObjectParams
            {
                Base = "ship",
                Tier = 2,
                Primary = primary,
                Accent = accent,
                BgIndex = 232,
            });
        }

        if (mapKind == EntityTemplates.MapKindBuiltObject)
        {
            return ObjectIcon.Render(new ObjectParams
            {
                Base = "triangle",
                Tier = 2,
                Primary = primary,
                Accent = accent,
                BgIndex = 232,
            });
        }

        var star = mapKind == EntityTemplates.MapKindStar;
        var gas = mapKind == EntityTemplates.MapKindGasPlanet;
        return CelestialIcon.Render(new CelestialParams
        {
            Kind = star ? "star" : "planet",
            Radius = star ? 7 : 9,
            Primary = primary,
            Accent = accent,
            Pattern = star ? "flares" : (gas ? "bands" : "craters"),
            Rings = gas && Mod(seed, 3) == 0 ? "wide" : "none",
            Glow = star ? "strong" : "none",
            Seed = Mod(seed, 10_000),
            BgIndex = 232,
        });
    }

    private static int Mod(int value, int modulo)
    {
        var m = value % modulo;
        return m < 0 ? m + modulo : m;
    }
}
