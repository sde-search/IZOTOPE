using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Simulation;

/// <summary>
/// Детерминированный отбор NPC-цивилизаций при Genesis (~10% звёзд и ~10% планет).
/// Использует только целочисленный хэш seed/entityId, без Random и без тика.
/// </summary>
// Issue #83: детерминированное размещение NPC-цивилизаций при Genesis (NPC-1).
public static class CivilizationPlacement
{
    // Issue #83: доли отбора 10% (1000/10000) для звёзд и планет.
    public const int ChanceScale = 10_000;
    public const int SpaceChance = 1_000;
    public const int PlanetChance = 1_000;

    // Issue #83: звёздная цивилизация — ~10% звёзд.
    public static bool IsSpaceCivilization(int worldSeed, EntityId starId) =>
        InChance("space-civ", worldSeed, starId, SpaceChance);

    // Issue #83: планетарная цивилизация — ~10% планет систем без звёздной.
    public static bool HasPlanetCivilization(int worldSeed, EntityId planetId) =>
        InChance("planet-civ", worldSeed, planetId, PlanetChance);

    private static bool InChance(string domain, int worldSeed, EntityId entityId, int chance)
    {
        var hash = RandomSeed.FromText(domain, unchecked((ulong)(uint)worldSeed), entityId.Value);
        return (int)(hash % (UInt128)ChanceScale) < chance;
    }
}
