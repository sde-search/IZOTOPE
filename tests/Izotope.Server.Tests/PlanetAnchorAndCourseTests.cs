using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Npgsql;

namespace Izotope.Server.Tests;

public sealed class PlanetAnchorAndCourseTests
{
    [Fact]
    public async Task Shell_anchor_resolver_binds_station_to_planet_and_skips_movable_ship()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 0, 0),
            Row(101, EntityTemplates.Planet, 500, 600, parent: 100),
        ]);
        await ExecAsync(test.ConnectionString, "UPDATE world_state SET next_entity_id = 1000 WHERE id = 1");

        var handler = new BuildEntityEffectHandler();
        var context = new EffectContext
        {
            Turn = 1,
            World = world,
            Ledger = test.Ledger,
        };
        var baseEffect = new BuildEntityEffect(
            new EntityId(101),
            "bp_test_station",
            "Станция",
            "Base",
            500,
            600,
            new EntityId(101),
            new Dictionary<uint, UInt128>(),
            [],
            []);
        await handler.ApplyAsync(baseEffect, context, CancellationToken.None);
        var stationId = context.CreatedEntities[baseEffect];
        var station = await world.GetEntityWithSlotsAsync(stationId);
        Assert.NotNull(station);
        Assert.True(AnchorStateJson.TryRead(station!.State, out var anchor));
        Assert.Equal(101, anchor!.EntityId);
        Assert.Equal(0, anchor.Dx);
        Assert.Equal(0, anchor.Dy);

        var shipEffect = new BuildEntityEffect(
            new EntityId(101),
            "bp_test_ship",
            "Корабль",
            "Ship",
            500,
            600,
            new EntityId(101),
            new Dictionary<uint, UInt128>(),
            [],
            []);
        await handler.ApplyAsync(shipEffect, context, CancellationToken.None);
        var ship = await world.GetEntityWithSlotsAsync(context.CreatedEntities[shipEffect]);
        Assert.NotNull(ship);
        Assert.False(AnchorStateJson.TryRead(ship!.State, out _));
    }

    [Fact]
    public async Task Course_to_planet_stays_fixed_point_when_planet_moves()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.Ship, 0, 0),
            Row(20, EntityTemplates.Planet, 100, 0),
        ]);
        await nav.SetCourseAsync(10, 100, 0, 5);

        // Планета ушла по орбите, но курс игрока остаётся в заданную им точку (100, 0):
        // никакого автоследования за планетой нет, перехват игрок считает сам.
        await ExecAsync(test.ConnectionString,
            "UPDATE world_entities SET x = 140, y = 30 WHERE id = 20");

        var status = await nav.GetFullStatusAsync(10);
        Assert.NotNull(status);
        Assert.Equal("target", status!.Mode);
        Assert.Equal(100, status.TargetX);
        Assert.Equal(0, status.TargetY);
        var moved = await nav.GetFullStatusAsync(10);
        Assert.Equal(100, moved!.TargetX);
        Assert.Equal(0, moved.TargetY);
        var movedBasic = await nav.GetStatusAsync(10);
        Assert.NotNull(movedBasic);
        Assert.Equal(100, movedBasic.Value.TargetX ?? -1);
        Assert.Equal(0, movedBasic.Value.TargetY ?? -1);
        var active = await nav.GetActiveCourseDetailsAsync();
        var course = Assert.Single(active);
        Assert.Equal(100, course.TargetX);
        Assert.Equal(0, course.TargetY);
        var snapshot = await nav.GetActiveCoursesAsync();
        var snap = Assert.Single(snapshot);
        Assert.Equal(100, snap.TargetX);
        Assert.Equal(0, snap.TargetY);
        var details = await nav.GetDetailsByShipIdsAsync([10]);
        Assert.Equal(100, details[10].TargetX);
        Assert.Equal(0, details[10].TargetY);
    }

    private static WorldEntityRecord Row(
        long id,
        string template,
        long x,
        long y,
        long? parent = null,
        string state = "{}") => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = $"{template} {id}",
        X = x,
        Y = y,
        ParentEntityId = parent,
        State = state,
    };

    private static async Task ExecAsync(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
