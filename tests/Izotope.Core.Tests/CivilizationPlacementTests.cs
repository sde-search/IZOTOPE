using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class CivilizationPlacementTests
{
    [Fact]
    public void Placement_is_deterministic_for_same_seed_and_entity()
    {
        for (long id = 1; id <= 200; id++)
        {
            var entityId = new EntityId((ulong)id);
            Assert.Equal(
                CivilizationPlacement.IsSpaceCivilization(42, entityId),
                CivilizationPlacement.IsSpaceCivilization(42, entityId));
            Assert.Equal(
                CivilizationPlacement.HasPlanetCivilization(42, entityId),
                CivilizationPlacement.HasPlanetCivilization(42, entityId));
        }
    }

    [Fact]
    public void Space_civilizations_are_about_ten_percent_of_stars()
    {
        var count = 0;
        for (long id = 1; id <= 10_000; id++)
        {
            if (CivilizationPlacement.IsSpaceCivilization(42, new EntityId((ulong)id)))
                count++;
        }

        Assert.InRange(count, 700, 1300);
    }

    [Fact]
    public void Planet_civilizations_are_about_ten_percent_of_planets()
    {
        var count = 0;
        for (long id = 1; id <= 10_000; id++)
        {
            if (CivilizationPlacement.HasPlanetCivilization(42, new EntityId((ulong)id)))
                count++;
        }

        Assert.InRange(count, 700, 1300);
    }

    [Fact]
    public void Space_and_planet_domains_differ()
    {
        var differs = false;
        for (long id = 1; id <= 1_000 && !differs; id++)
        {
            var entityId = new EntityId((ulong)id);
            differs = CivilizationPlacement.IsSpaceCivilization(42, entityId)
                != CivilizationPlacement.HasPlanetCivilization(42, entityId);
        }

        Assert.True(differs);
    }

    [Fact]
    public void Changing_seed_changes_selection()
    {
        var differs = false;
        for (long id = 1; id <= 1_000 && !differs; id++)
        {
            var entityId = new EntityId((ulong)id);
            differs = CivilizationPlacement.IsSpaceCivilization(42, entityId)
                != CivilizationPlacement.IsSpaceCivilization(43, entityId);
        }

        Assert.True(differs);
    }
}
