using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Turns;
using Izotope.Server.Realtime;
using Npgsql;

namespace Izotope.Server.Tests;

public sealed class OrbitalMotionPhaseTests
{
    private static readonly GlyphCodec Codec = new("orbital-motion-test-secret");

    [Fact]
    public async Task Hourly_phase_moves_planet_anchor_and_discovery_atomically_and_idempotently()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discoveries = new PlayerDiscoveryRepository(test.ConnectionString);
        var grid = new SpatialGrid();
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        var anchor = new AnchorSpec(101, 5, 0);
        var oldGlyph = Codec.EncodeStable(1100, 0);
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 1000, 0),
            Row(101, EntityTemplates.Planet, 1100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
            Row(102, EntityTemplates.Base, 1105, 0, parent: 101,
                state: AnchorStateJson.WithAnchor("{}", anchor)),
            Row(99, EntityTemplates.Base, 1107, 0,
                state: AnchorStateJson.WithAnchor("{}", new AnchorSpec(102, 2, 0))),
        ]);
        Assert.True(await discoveries.RecordIfStaticAsync(
            1001, 101, EntityTemplates.Planet, 1100, 0, oldGlyph));

        var phase = new OrbitalMotionPhase(world, turns, grid, Codec);
        var first = await turns.BeginTickAsync(3600);
        Assert.False(first.Resumed);
        Assert.Equal(3600, first.SimSeconds);
        var ctx = new TurnTickContext(first.Turn) { DtSeconds = 3600, SimSeconds = first.SimSeconds };

        var expected = OrbitMath.Position(1000, 0, orbit, 3600);
        Assert.NotEqual((1100L, 0L), expected);

        await phase.ExecuteAsync(ctx);

        var planet = await world.GetEntityWithSlotsAsync(101);
        Assert.NotNull(planet);
        Assert.Equal(expected.X, planet!.X);
        Assert.Equal(expected.Y, planet.Y);
        // Якорь: смещение (5,0) от планеты, а не от старой точки.
        var station = await world.GetEntityWithSlotsAsync(102);
        Assert.NotNull(station);
        Assert.Equal(expected.X + 5, station!.X);
        Assert.Equal(expected.Y, station.Y);
        var nested = await world.GetEntityWithSlotsAsync(99);
        Assert.Equal(expected.X + 7, nested!.X);
        Assert.Equal(expected.Y, nested.Y);
        Assert.True(await world.HasChildrenAsync(101));

        var discovered = await discoveries.GetAsync(1001, 101);
        Assert.NotNull(discovered);
        Assert.Equal(expected.X, discovered!.TargetX);
        Assert.Equal(expected.Y, discovered.TargetY);
        Assert.Equal(Codec.EncodeStable(expected.X, expected.Y), discovered.TargetGlyph);
        Assert.Equal(1, await turns.GetOrbitLastHourAsync());

        var inGrid = grid.QueryBox(expected.X - 5, expected.X + 10, expected.Y - 5, expected.Y + 5);
        Assert.Contains(inGrid, item => item.Id == 101);
        Assert.Contains(inGrid, item => item.Id == 102);

        // Рестарт до закрытия тика не сдвигает ни ход, ни часы симуляции.
        var resumed = await turns.BeginTickAsync(3600);
        Assert.True(resumed.Resumed);
        Assert.Equal(first.Turn, resumed.Turn);
        Assert.Equal(3600, resumed.SimSeconds);
        // Повтор того же часа (рестарт/повтор фазы) ничего не двигает.
        await phase.ExecuteAsync(ctx);
        var afterRepeat = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal(expected.X, afterRepeat!.X);
        Assert.Equal(expected.Y, afterRepeat.Y);
        await turns.CompleteTickAsync(first.Turn);

        // Час 2: пол-оборота от t=0 — планета на (900, 0).
        var second = await turns.BeginTickAsync(3600);
        Assert.False(second.Resumed);
        var ctx2 = new TurnTickContext(second.Turn)
        {
            DtSeconds = 3600,
            SimSeconds = second.SimSeconds,
        };
        await phase.ExecuteAsync(ctx2);
        var moved = await world.GetEntityWithSlotsAsync(101);
        var expected2 = OrbitMath.Position(1000, 0, orbit, 7200);
        Assert.Equal(expected2.X, moved!.X);
        Assert.Equal(expected2.Y, moved.Y);
        Assert.Equal(2, await turns.GetOrbitLastHourAsync());
        await turns.CompleteTickAsync(second.Turn);
    }

    [Fact]
    public async Task Simulation_clock_accumulates_dt_and_resets_with_world()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var turns = new TurnStateRepository(test.ConnectionString);
        var world = new WorldRepository(test.ConnectionString);
        var first = await turns.BeginTickAsync(3600);
        Assert.False(first.Resumed);
        Assert.Equal(1, first.Turn);
        Assert.Equal(3600, first.SimSeconds);
        var resumed = await turns.BeginTickAsync(3600);
        Assert.True(resumed.Resumed);
        Assert.Equal(1, resumed.Turn);
        Assert.Equal(3600, resumed.SimSeconds);
        await turns.CompleteTickAsync(first.Turn);
        var second = await turns.BeginTickAsync(59);
        Assert.False(second.Resumed);
        Assert.Equal(2, second.Turn);
        Assert.Equal(3659, second.SimSeconds);
        await turns.CompleteTickAsync(second.Turn);
        await world.ApplyOrbitMovesAsync([], [], 1);
        Assert.Equal(1, await turns.GetOrbitLastHourAsync());

        await turns.ResetTurnAsync();
        Assert.Equal(0, await turns.GetCurrentTurnAsync());
        Assert.Equal(0, await turns.GetSimSecondsAsync());
        Assert.Equal(0, await turns.GetOrbitLastHourAsync());
    }

    [Fact]
    public async Task Orbital_phase_does_not_change_ledger_sums()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var transit = SubstanceLedgers.Protium;
        await test.Ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, transit);
        await test.Ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, transit);
        await test.Ledger.TransferAsync(
            AccountId.From(SystemEntityIds.BigBang, transit),
            AccountId.From(SystemEntityIds.FreeSpace, transit),
            new QuantumMass((UInt128)1000),
            test.Ledger.NextTransferId());

        var before = await test.QueryLedgerSumsAsync();
        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 1000, 0),
            Row(101, EntityTemplates.Planet, 1100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
        ]);
        var phase = new OrbitalMotionPhase(world, turns);
        var tick = await turns.BeginTickAsync(3600);
        await phase.ExecuteAsync(new TurnTickContext(tick.Turn)
        {
            DtSeconds = 3600,
            SimSeconds = tick.SimSeconds,
        });
        await turns.CompleteTickAsync(tick.Turn);
        var after = await test.QueryLedgerSumsAsync();
        Assert.Equal(before.Count, after.Count);
        foreach (var (ledgerId, sums) in before)
            Assert.Equal(sums, after[ledgerId]);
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
