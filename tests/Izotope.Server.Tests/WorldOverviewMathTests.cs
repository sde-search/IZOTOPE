using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.WorldOverview;

namespace Izotope.Server.Tests;

public class WorldOverviewMathTests
{
    [Fact]
    public void Substance_locations_come_from_slots_not_from_a_placeholder()
    {
        var node = new SlotNode
        {
            BlueprintId = "bp_lab_test",
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                ["n2"] = new(SubstanceLedgers.StormAmmonia, new UInt128(0, 200)),
            },
        };
        var entity = new WorldEntityRecord
        {
            Id = 1,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "Планета",
            X = 10,
            Y = 20,
            SlotsJson = BlueprintSerializer.Serialize(node),
            BlueprintId = "bp_lab_test",
        };

        var locations = WorldOverviewMath.SubstanceLocations([entity], (x, y) => $"G{x}:{y}");
        var allocations = WorldOverviewMath.AllocatedByTemplate([entity]);

        Assert.Contains(locations, item =>
            item.SubstanceName == SubstanceNames.GetName(SubstanceLedgers.Protium)
            && item.Amount.Value == new UInt128(0, 100)
            && item.BlueprintId == "bp_lab_test"
            && item.Glyph == "G10:20");
        Assert.Equal(new UInt128(0, 300), Assert.Single(allocations).AllocatedMass.Value);
        Assert.Equal(EntityTemplates.Planet, Assert.Single(allocations).TemplateName);
    }

    [Fact]
    public void Player_ship_is_selected_by_players_ship_id()
    {
        var entities = new[]
        {
            new WorldEntityRecord { Id = 10, TemplateName = EntityTemplates.Ship, DisplayName = "S1" },
            new WorldEntityRecord { Id = 11, TemplateName = EntityTemplates.PlayerShip, DisplayName = "S2" },
        };
        var player = new Izotope.Infrastructure.Postgres.PlayerRecord { Id = 1001, ShipEntityId = 10 };

        var ship = WorldOverviewMath.PlayerShip(entities, player);

        Assert.NotNull(ship);
        Assert.Equal(10, ship!.Id);
    }

    [Fact]
    public void Ledger_conservation_includes_entity_balances()
    {
        var emitted = new UInt128(0, 1000);
        var free = new PostedAmounts(new UInt128(0, 300), UInt128.Zero);
        var vault = new PostedAmounts(new UInt128(0, 200), UInt128.Zero);
        var entropy = new PostedAmounts(new UInt128(0, 100), UInt128.Zero);
        var entity = new UInt128(0, 400);

        Assert.True(Izotope.Core.Simulation.LedgerConservation.IsPrecursorConserved(
            emitted, free, vault, entropy, entity));
        Assert.False(Izotope.Core.Simulation.LedgerConservation.IsPrecursorConserved(
            emitted, free, vault, entropy));
    }
}
