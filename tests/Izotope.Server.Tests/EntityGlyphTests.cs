using Izotope.Core.Constants;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Glyphs;
using Izotope.Server.Features.Mechanics.Ai;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Npgsql;

namespace Izotope.Core.Tests;

public sealed class EntityGlyphTests
{
    private static readonly GlyphCodec Codec = new("entity-glyph-test-secret");
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public async Task Course_by_object_glyph_fixes_point_and_checks_fog()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Row(40, EntityTemplates.RockyPlanet, 5000, 0),
            Row(41, EntityTemplates.RockyPlanet, 7000, 0),
        ]);
        await discovery.UpsertAsync(1001, 40, EntityTemplates.RockyPlanet,
            Codec.EncodeStable(5000, 0), 5000, 0, DateTimeOffset.UtcNow, CancellationToken.None);

        // Старый координатный глиф продолжает работать.
        var coordinate = await GlyphEndpoint.ResolveCourseGoalAsync(
            Codec.EncodeStable(123, -45), Player, world, discovery, Codec, CancellationToken.None);
        Assert.True(coordinate.Ok);
        Assert.Equal(123, coordinate.X);
        Assert.Equal(-45, coordinate.Y);

        // Объектный глиф открытой планеты даёт фиксированную точку на момент команды.
        var objectGlyph = Codec.EncodeEntity(40);
        var byObject = await GlyphEndpoint.ResolveCourseGoalAsync(
            objectGlyph, Player, world, discovery, Codec, CancellationToken.None);
        Assert.True(byObject.Ok);
        Assert.Equal(5000, byObject.X);
        Assert.Equal(0, byObject.Y);

        await nav.SetCourseAsync(10, byObject.X, byObject.Y, 5);
        await ExecAsync(test.ConnectionString, "UPDATE world_entities SET x = 5100, y = 30 WHERE id = 40");
        var status = await nav.GetFullStatusAsync(10);
        Assert.NotNull(status);
        Assert.Equal(5000, status!.TargetX);
        Assert.Equal(0, status.TargetY);
        var moved = await world.GetEntityWithSlotsAsync(40);
        Assert.Equal(5100, moved!.X);

        // Скрытая (неоткрытая) цель по объектному глифу — 404 без раскрытия.
        var hidden = await GlyphEndpoint.ResolveCourseGoalAsync(
            Codec.EncodeEntity(41), Player, world, discovery, Codec, CancellationToken.None);
        Assert.False(hidden.Ok);
        Assert.Equal(404, hidden.Status);
        Assert.Equal("Цель не найдена", hidden.Error);

        // Несуществующий объект, мусор и свой корабль.
        var missing = await GlyphEndpoint.ResolveCourseGoalAsync(
            Codec.EncodeEntity(999), Player, world, discovery, Codec, CancellationToken.None);
        Assert.Equal(404, missing.Status);
        var invalid = await GlyphEndpoint.ResolveCourseGoalAsync(
            "не глиф", Player, world, discovery, Codec, CancellationToken.None);
        Assert.Equal(400, invalid.Status);
        var own = await GlyphEndpoint.ResolveCourseGoalAsync(
            Codec.EncodeEntity(10), Player, world, discovery, Codec, CancellationToken.None);
        Assert.True(own.Ok);
        Assert.Equal(0, own.X);
        Assert.Equal(0, own.Y);
    }

    [Fact]
    public async Task Ai_fly_to_object_glyph_resolves_with_fog_and_keeps_fixed_point()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Row(40, EntityTemplates.RockyPlanet, 5000, 0),
            Row(41, EntityTemplates.RockyPlanet, 7000, 0),
        ]);
        await discovery.UpsertAsync(1001, 40, EntityTemplates.RockyPlanet,
            Codec.EncodeEntity(40), 5000, 0, DateTimeOffset.UtcNow, CancellationToken.None);

        var objectGlyph = Codec.EncodeEntity(40);
        var program = new AiProgram
        {
            Name = "Бот",
            Steps = [new AiStep { Type = "fly_to", Glyph = objectGlyph }],
        };
        var (resolved, error) = await AiEndpointRules.ResolveFlyToStepsAsync(
            program, null, Player, world, discovery, Codec, CancellationToken.None);
        Assert.Null(error);
        Assert.Equal(objectGlyph, resolved.Steps[0].Glyph);
        Assert.Equal(Codec.EncodeStable(5000, 0), resolved.Steps[0].ResolvedGlyph);

        // Повторное сохранение той же программы сохраняет уже зафиксированную точку.
        await ExecAsync(test.ConnectionString, "UPDATE world_entities SET x = 5100, y = 0 WHERE id = 40");
        var (resaved, resaveError) = await AiEndpointRules.ResolveFlyToStepsAsync(
            resolved, resolved, Player, world, discovery, Codec, CancellationToken.None);
        Assert.Null(resaveError);
        Assert.Equal(Codec.EncodeStable(5000, 0), resaved.Steps[0].ResolvedGlyph);
        // Новая команда (без существующей программы) фиксирует новую текущую точку.
        var (fresh, freshError) = await AiEndpointRules.ResolveFlyToStepsAsync(
            program, null, Player, world, discovery, Codec, CancellationToken.None);
        Assert.Null(freshError);
        Assert.Equal(Codec.EncodeStable(5100, 0), fresh.Steps[0].ResolvedGlyph);

        // Скрытая цель не принимается в программу.
        var hiddenProgram = new AiProgram
        {
            Steps = [new AiStep { Type = "fly_to", Glyph = Codec.EncodeEntity(41) }],
        };
        var (_, hiddenError) = await AiEndpointRules.ResolveFlyToStepsAsync(
            hiddenProgram, null, Player, world, discovery, Codec, CancellationToken.None);
        Assert.NotNull(hiddenError);
        Assert.Contains("не найдена", hiddenError, StringComparison.Ordinal);

        // Координатный глиф сохраняется без ResolvedGlyph.
        var coordinateProgram = new AiProgram
        {
            Steps = [new AiStep { Type = "fly_to", Glyph = Codec.EncodeStable(10, 20) }],
        };
        var (coordinate, coordinateError) = await AiEndpointRules.ResolveFlyToStepsAsync(
            coordinateProgram, null, Player, world, discovery, Codec, CancellationToken.None);
        Assert.Null(coordinateError);
        Assert.Null(coordinate.Steps[0].ResolvedGlyph);
    }

    [Fact]
    public async Task Charted_planet_keeps_object_glyph_after_hourly_orbit_move()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        var oldCoordinateGlyph = Codec.EncodeStable(100, 0);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Row(100, EntityTemplates.Star, 0, 0),
            Row(101, EntityTemplates.Planet, 100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
        ]);
        await discovery.UpsertAsync(1001, 101, EntityTemplates.Planet,
            oldCoordinateGlyph, 100, 0, DateTimeOffset.UtcNow, CancellationToken.None);

        var phase = new OrbitalMotionPhase(world, turns, null, Codec);
        var tick = await turns.BeginTickAsync(3600);
        await phase.ExecuteAsync(new TurnTickContext(tick.Turn)
        {
            DtSeconds = 3600,
            SimSeconds = tick.SimSeconds,
        });
        await turns.CompleteTickAsync(tick.Turn);

        var record = await discovery.GetAsync(1001, 101);
        Assert.NotNull(record);
        Assert.Equal(Codec.EncodeEntity(101), record!.TargetGlyph);
        Assert.NotEqual(oldCoordinateGlyph, record.TargetGlyph);
        var expected = OrbitMath.Position(0, 0, orbit, 3600);
        Assert.Equal(expected.X, record.TargetX);
        Assert.Equal(expected.Y, record.TargetY);
        // Глиф стабилен после повторного открытия/скана.
        Assert.True(await discovery.RecordIfStaticAsync(
            1001, 101, EntityTemplates.Planet, expected.X, expected.Y,
            Codec.EncodeEntity(101), CancellationToken.None));
        var again = await discovery.GetAsync(1001, 101);
        Assert.Equal(Codec.EncodeEntity(101), again!.TargetGlyph);
    }

    private static WorldEntityRecord Row(
        long id,
        string template,
        long x,
        long y,
        long? parent = null,
        long? controller = null,
        string state = "{}") => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = $"{template} {id}",
        X = x,
        Y = y,
        ParentEntityId = parent,
        ControllerPlayerId = controller,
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
