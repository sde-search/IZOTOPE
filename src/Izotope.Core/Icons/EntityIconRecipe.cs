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

    /// <summary>
    /// Описывает визуальный стиль иконки по тем же правилам, что и Render:
    /// цвета — из Palette по seed, кольца — только у газовой планеты при seed % 3 == 0.
    /// Строго целочисленно, без float/double/decimal.
    /// </summary>
    public static EntityVisualDescriptor Describe(int mapKind, long entityId)
    {
        var seed = (int)(entityId & 0x7FFFFFFF);
        var primaryKey = Colors[Mod(seed, Colors.Length)];
        var accentKey = Colors[Mod(seed / 8, Colors.Length)];
        var (pr, pg, pb) = Palette.GetColor(primaryKey);
        var (ar, ag, ab) = Palette.GetColor(accentKey);
        var shape = mapKind switch
        {
            EntityTemplates.MapKindStar => "star",
            EntityTemplates.MapKindGasPlanet => "gas",
            EntityTemplates.MapKindRockyPlanet => "planet",
            EntityTemplates.MapKindPlayerShip => "ship",
            EntityTemplates.MapKindBuiltObject => "triangle",
            EntityTemplates.MapKindCivilization => "station",
            _ => "unknown",
        };
        var hasRings = mapKind == EntityTemplates.MapKindGasPlanet && Mod(seed, 3) == 0;
        return new EntityVisualDescriptor(
            $"#{pr:x2}{pg:x2}{pb:x2}",
            $"#{ar:x2}{ag:x2}{ab:x2}",
            hasRings,
            shape);
    }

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

        if (mapKind == EntityTemplates.MapKindCivilization)
        {
            // Issue #84: иконка Civilization (MapKindCivilization=5) для радара/Атласа/карты — в NPC-2/NPC-7.
            return ObjectIcon.Render(new ObjectParams
            {
                Base = "station",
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
