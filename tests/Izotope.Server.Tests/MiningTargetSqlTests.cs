using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public class MiningTargetSqlTests
{
    [Fact]
    public async Task FindNearestAllowedTarget_filters_by_substance_radius_and_children()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(20, EntityTemplates.RockyPlanet, 100, 0),
            Entity(21, EntityTemplates.RockyPlanet, 500, 0),
            Entity(40, EntityTemplates.Base, 50, 0, controller: 1002),
            Entity(50, EntityTemplates.ShipModule, 101, 0, parent: 20),
        ]);

        var protium = SubstanceLedgers.Protium;
        var helios = SubstanceLedgers.Helios;
        await test.Ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, protium);
        await test.Ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, helios);
        await test.Ledger.CreateAccountAsync(new EntityId(20), helios);
        await test.Ledger.CreateAccountAsync(new EntityId(21), protium);
        await test.Ledger.TransferAsync(
            AccountId.From(SystemEntityIds.FreeSpace, helios),
            AccountId.From(new EntityId(20), helios),
            new QuantumMass((UInt128)1000),
            test.Ledger.NextTransferId());
        await test.Ledger.TransferAsync(
            AccountId.From(SystemEntityIds.FreeSpace, protium),
            AccountId.From(new EntityId(21), protium),
            new QuantumMass((UInt128)1000),
            test.Ledger.NextTransferId());

        var bySubstance = await world.FindNearestAllowedTargetAsync(
            10, 0, 0, 1000, "any", 1001, protium);
        Assert.NotNull(bySubstance);
        Assert.Equal(21, bySubstance!.Id);

        var nearestAny = await world.FindNearestAllowedTargetAsync(
            10, 0, 0, 1000, "any", 1001);
        Assert.NotNull(nearestAny);
        Assert.Equal(20, nearestAny!.Id);

        var starOnly = await world.FindNearestAllowedTargetAsync(
            10, 0, 0, 1000, "star", 1001, protium);
        Assert.Null(starOnly);

        var tooNear = await world.FindNearestAllowedTargetAsync(
            10, 0, 0, 100, "any", 1001, protium);
        Assert.Null(tooNear);

        Assert.True(await world.HasChildrenAsync(20));
        Assert.False(await world.HasChildrenAsync(21));
    }

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller = null,
        long? parent = null) =>
        new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = "{}",
            ControllerPlayerId = controller,
            ParentEntityId = parent,
        };
}
