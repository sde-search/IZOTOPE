using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Fuel;
using Izotope.Server.Features.Turns;
using Izotope.Server.Realtime;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class IdleHarvestAfterStopTests
{
    [Fact]
    public async Task Stopped_ship_harvests_corona_plasma_from_nearest_star()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "10000" });

            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001, slots: "{}",
                    properties: [tank.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"100\"}}"),
                Entity(20, EntityTemplates.Star, 1000, 0, controller: null),
            ]);

            var ledger = test.Ledger;
            var shipEid = new EntityId(10);
            var starEid = new EntityId(20);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 100);
            await CreditAsync(ledger, starEid, SubstanceLedgers.CoronaPlasma, 1000);
            // ConvertSubstanceAsync: остановка 101→216 и сбор 302→101 идут через сейф/чеканку синтеза.
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisVault, SubstanceLedgers.Protium);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisVault, SubstanceLedgers.CoronaPlasma);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Protium);

            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(10, 500, 500, 5, CancellationToken.None);
            var turns = new TurnStateRepository(test.ConnectionString);
            await turns.IncrementTurnAsync(ct: CancellationToken.None);
            var events = new PlayerEventRepository(test.ConnectionString);
            var accumulators = new SimulationAccumulatorStore();
            var tracker = new ActiveEntityTracker();
            tracker.Add(10, ActiveFlags.InTransit);
            var realtime = new RealtimeBuffer();
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var fuelProfile = new ShipFuelProfile(world, properties, ledger, null);
            var stop = new NavigationStopService(
                nav, world, ledger, properties, stats,
                gate: new EntityCommandGate(accumulators),
                accumulators: accumulators,
                tracker: tracker,
                events: events,
                turns: turns,
                realtime: realtime,
                fuelProfile: fuelProfile);

            var result = await stop.StopAsync(10, 1001, "idem-harvest", CancellationToken.None);

            Assert.Equal(200, result.StatusCode);
            Assert.Equal(new UInt128(0, 50), result.FuelBurned);
            Assert.Equal(new UInt128(0, 50), result.SlagProduced);
            Assert.Equal(UInt128.Zero, result.CargoProtiumAfter);
            Assert.Equal(new UInt128(0, 50), result.FillAfter);
            Assert.Equal("idle", (await nav.GetFullStatusAsync(10, CancellationToken.None))!.Mode);
            Assert.False(tracker.Has(10, ActiveFlags.InTransit));
            Assert.True(tracker.Has(10, ActiveFlags.IdleHarvest));
            Assert.Equal(
                new QuantumMass((UInt128)50),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)50),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Slag)));
            var stopped = await world.GetEntityWithSlotsAsync(10);
            Assert.True(FuelTankFill.TryReadState(stopped!.State, out var stoppedFill, out var stoppedVersion));
            Assert.Equal(new UInt128(0, 50), stoppedFill);
            Assert.Equal(FuelTankFill.CurrentVersion, stoppedVersion);
            Assert.Contains(
                RealtimeEventTypes.FuelUpdated,
                realtime.Drain().Select(item => item.Type));

            var handler = new FuelTurnHandler(
                ledger: ledger,
                antennaRepo: null,
                worldRepo: world,
                eventsRepo: null,
                shipStats: stats,
                fuelProfile: fuelProfile,
                notifications: null);
            var phase = new IdleFuelHarvestPhase([handler], accumulators);
            var startTurn = await turns.GetCurrentTurnAsync(CancellationToken.None);
            for (var i = 1; i <= 10; i++)
            {
                var ctx = new TurnTickContext(startTurn + i)
                {
                    DtSeconds = 1,
                    ServerUtc = DateTimeOffset.UtcNow,
                    Realtime = realtime,
                };
                await phase.ExecuteAsync(ctx, CancellationToken.None);
            }

            // 4200/ч (×5) за 1 с × 10 тиков: 42000 / 3600 = 11 квантов, остаток 2400.
            Assert.Equal(2400, accumulators.Get(10).HarvestRemainder);
            var afterHarvest = await world.GetEntityWithSlotsAsync(10);
            Assert.True(FuelTankFill.TryReadState(afterHarvest!.State, out var fill, out var version));
            Assert.Equal(new UInt128(0, 61), fill);
            Assert.Equal(FuelTankFill.CurrentVersion, version);
            Assert.Equal(
                new QuantumMass((UInt128)61),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)989),
                await ledger.GetBalanceAsync(AccountId.From(starEid, SubstanceLedgers.CoronaPlasma)));

            var harvestEvents = realtime.Drain();
            Assert.Equal(10, harvestEvents.Count);
            Assert.All(harvestEvents, item => Assert.Equal(RealtimeEventTypes.FuelUpdated, item.Type));
            var lastFuel = Assert.IsType<FuelUpdatedPayload>(harvestEvents[^1].Payload);
            Assert.Equal("61", lastFuel.Fill);
            Assert.Equal("4200", lastFuel.HarvestPerHour);
            Assert.Equal("0", lastFuel.BurnPerHour);
            Assert.False(lastFuel.InTransit);

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);

            // Корабль в movingShipIds — фаза 200 его пропускает, остаток и балансы не меняются.
            const long remainderBefore = 2400;
            for (var i = 1; i <= 3; i++)
            {
                var moving = new TurnTickContext(startTurn + 10 + i)
                {
                    DtSeconds = 1,
                    ServerUtc = DateTimeOffset.UtcNow,
                    Realtime = realtime,
                };
                moving.MovedShipIds.Add(10);
                await phase.ExecuteAsync(moving, CancellationToken.None);
            }

            Assert.Equal(remainderBefore, accumulators.Get(10).HarvestRemainder);
            Assert.Equal(
                new QuantumMass((UInt128)61),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)989),
                await ledger.GetBalanceAsync(AccountId.From(starEid, SubstanceLedgers.CoronaPlasma)));
            Assert.Empty(realtime.Drain());
            var still = await world.GetEntityWithSlotsAsync(10);
            Assert.True(FuelTankFill.TryReadState(still!.State, out var stillFill, out _));
            Assert.Equal(new UInt128(0, 61), stillFill);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Idle_harvest_rate_depends_on_distance_to_star()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 20_000, 0, controller: 1001, slots: "{}",
                    properties: [tank.Id], state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}"),
                Entity(11, EntityTemplates.PlayerShip, 40_000, 0, controller: 1002, slots: "{}",
                    properties: [tank.Id], state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}"),
                Entity(20, EntityTemplates.Star, 0, 0, controller: null),
            ]);
            var ledger = test.Ledger;
            var starEid = new EntityId(20);
            await CreditAsync(ledger, starEid, SubstanceLedgers.CoronaPlasma, 100_000);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisVault, SubstanceLedgers.CoronaPlasma);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Protium);

            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var fuelProfile = new ShipFuelProfile(world, properties, ledger, null);
            var handler = new FuelTurnHandler(
                ledger: ledger, antennaRepo: null, worldRepo: world, eventsRepo: null,
                shipStats: stats, fuelProfile: fuelProfile, notifications: null);

            await handler.ProcessIdleHarvestAsync(new HashSet<long>(), 5, CancellationToken.None);

            Assert.Equal(
                new QuantumMass((UInt128)4_200),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)1_050),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(11), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)(100_000 - 5_250)),
                await ledger.GetBalanceAsync(AccountId.From(starEid, SubstanceLedgers.CoronaPlasma)));

            var near = await world.GetEntityWithSlotsAsync(10);
            var far = await world.GetEntityWithSlotsAsync(11);
            Assert.True(FuelTankFill.TryReadState(near!.State, out var nearFill, out _));
            Assert.True(FuelTankFill.TryReadState(far!.State, out var farFill, out _));
            Assert.Equal(new UInt128(0, 4_200), nearFill);
            Assert.Equal(new UInt128(0, 1_050), farFill);

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static async Task CreditAsync(
        ILedgerService ledger,
        EntityId entity,
        LedgerId ledgerId,
        ulong amount)
    {
        await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, ledgerId);
        await ledger.CreateAccountAsync(entity, ledgerId);
        await ledger.TransferAsync(
            AccountId.From(SystemEntityIds.BigBang, ledgerId),
            AccountId.From(entity, ledgerId),
            new QuantumMass((UInt128)amount),
            ledger.NextTransferId());
    }

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller,
        string slots = "{}",
        string state = "{}",
        IReadOnlyList<string>? properties = null) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            State = state,
            ControllerPlayerId = controller,
            Properties = properties ?? [],
        };

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-idle-harvest-" + Guid.NewGuid().ToString("N") + ".json");
}
