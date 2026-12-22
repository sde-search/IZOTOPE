using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

/// <summary>
/// Экстренная остановка корабля (issue #103, RT-17): в шлак 216 сжигается 50% бака
/// (fill / 2), остаток остаётся в state["fuel.tank"] (v2), курс снимается, накопители
/// дистанции/расхода обнуляются (сбор сохраняется), Active Set переводит корабль
/// в IdleHarvest. Установленная ячейка 101 в слотах и трюмный протий не трогаются.
/// </summary>
public sealed class NavigationStopService
{
    private readonly NavigationRepository? _navRepo;
    private readonly WorldRepository? _world;
    private readonly ILedgerService? _ledger;
    private readonly PropertyFileStore? _properties;
    private readonly ShipStatsProvider? _shipStats;
    private readonly EntityCommandGate? _gate;
    private readonly SimulationAccumulatorStore? _accumulators;
    private readonly ActiveEntityTracker? _tracker;
    private readonly PlayerEventRepository? _events;
    private readonly TurnStateRepository? _turns;
    private readonly IRealtimeBuffer? _realtime;
    private readonly ShipFuelProfile? _fuelProfile;
    private readonly AntennaRepository? _antennaRepo;
    private readonly GlyphCodec? _codec;

    public NavigationStopService(
        NavigationRepository? navRepo = null,
        WorldRepository? world = null,
        ILedgerService? ledger = null,
        PropertyFileStore? properties = null,
        ShipStatsProvider? shipStats = null,
        EntityCommandGate? gate = null,
        SimulationAccumulatorStore? accumulators = null,
        ActiveEntityTracker? tracker = null,
        PlayerEventRepository? events = null,
        TurnStateRepository? turns = null,
        IRealtimeBuffer? realtime = null,
        ShipFuelProfile? fuelProfile = null,
        AntennaRepository? antennaRepo = null,
        GlyphCodec? codec = null)
    {
        _navRepo = navRepo;
        _world = world;
        _ledger = ledger;
        _properties = properties;
        _shipStats = shipStats;
        _gate = gate;
        _accumulators = accumulators;
        _tracker = tracker;
        _events = events;
        _turns = turns;
        _realtime = realtime;
        _fuelProfile = fuelProfile;
        _antennaRepo = antennaRepo;
        _codec = codec;
    }

    public sealed record StopResult(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long EntityId = 0,
        UInt128 FuelBurned = default,
        UInt128 SlagProduced = default,
        UInt128 CargoProtiumAfter = default,
        UInt128 FillAfter = default);

    public static string ConvertIdempotencyKey(long playerId, long shipId, string idempotencyKey) =>
        $"nav:stop:{playerId}:{shipId}:{idempotencyKey.Trim()}";

    public async Task<StopResult> StopAsync(
        long shipId,
        long playerId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_navRepo == null || _world == null)
            return new StopResult(503, Error: "PostgreSQL не подключён");

        using var lease = _gate != null ? await _gate.AcquireAsync(shipId, ct) : null;

        var status = await _navRepo.GetFullStatusAsync(shipId, ct);
        if (status == null)
            return new StopResult(404, Error: "Корабль не найден");
        if (string.Equals(status.Mode, "idle", StringComparison.Ordinal))
            return new StopResult(409, Error: "Корабль не находится в пути", Code: "not_in_transit");

        var entity = await _world.GetEntityWithSlotsAsync(shipId, ct);
        if (entity == null)
            return new StopResult(404, Error: "Сущность не найдена.");

        if (_ledger == null)
            return new StopResult(503, Error: "Леджер не подключён");

        var shipEid = new EntityId((ulong)shipId);
        var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
        var installed = node == null
            ? new Dictionary<LedgerId, UInt128>()
            : BlueprintValidator.FlattenTotalMaterials(node);
        var installedProtium = installed.GetValueOrDefault(SubstanceLedgers.Protium);

        var stats = _shipStats != null
            ? await _shipStats.GetShipStatsAsync(shipId, ct)
            : null;
        var attached = Attached(entity);
        var hullTank = stats?.TankCapacity
            ?? EntityStatsCalculator.Default
                .Calculate(node ?? new SlotNode { BlueprintId = entity.BlueprintId ?? "" })
                .TankCapacity;
        var tankCapacity = stats?.TankCapacity
            ?? TankCapacity.Resolve(attached, hullTank, Randomizer.Default, (ulong)shipId).Capacity;

        var balance101 = (await _ledger.GetBalanceAsync(
            AccountId.From(shipEid, SubstanceLedgers.Protium))).Value;
        var fill = FuelTankFill.Resolve(entity.State, balance101, installedProtium, tankCapacity);
        var burned = fill / 2;
        var fillAfter = fill - burned;
        var cargoProtiumAfter = FuelTankFill.CargoProtium(balance101, fill);

        if (burned > UInt128.Zero)
        {
            await _ledger.ConvertSubstanceAsync(
                debitEntity: shipEid,
                debitLedger: SubstanceLedgers.Protium,
                creditEntity: shipEid,
                creditLedger: SubstanceLedgers.Slag,
                amount: new QuantumMass(burned),
                idempotencyKey: ConvertIdempotencyKey(playerId, shipId, idempotencyKey));
        }

        await _world.UpdateMechanicStateAsync(
            shipId, FuelTankFill.StateKey, new FuelTankFill(fillAfter).ToJson(), ct);
        await _navRepo.ClearCourseAsync(shipId, ct);
        await _world.TryAnchorNearPlanetAsync(shipId, status.X, status.Y, ct);

        if (_accumulators != null)
        {
            _accumulators.Update(shipId, state =>
            {
                state.DistRemainder = 0;
                state.BurnRemainder = 0;
                state.HeadingRemX = 0;
                state.HeadingRemY = 0;
            });
            await _accumulators.CheckpointEntityAsync(shipId, ct);
        }

        if (_tracker != null)
        {
            _tracker.Remove(shipId, ActiveFlags.InTransit);
            _tracker.Add(shipId, ActiveFlags.IdleHarvest);
        }

        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        if (_events != null)
        {
            var text = fill > UInt128.Zero
                ? $"Экстренная остановка: сожжено 50% бака — {burned.ToString(CultureInfo.InvariantCulture)} Protium 101 → Slag 216, осталось {fillAfter.ToString(CultureInfo.InvariantCulture)}, курс снят"
                : "Экстренная остановка: бак пуст, курс снят";
            await _events.AppendAsync(playerId, turn, "stop", text, ct);
        }

        if (_realtime != null)
        {
            var stream = RealtimeStreams.Entity(shipId);
            if (_codec != null)
            {
                _realtime.Enqueue(
                    stream,
                    turn,
                    RealtimeEventTypes.NavUpdated,
                    RealtimePayloadBuilder.BuildNavUpdated(
                        shipId, _codec, status.X, status.Y, null, null, "idle",
                        null, null, 0, stats?.MaxSpeed ?? 0));
            }

            var fuelPayload = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                shipId, _world, _ledger, _properties, _shipStats, _fuelProfile, _navRepo, _antennaRepo, ct);
            if (fuelPayload != null)
                _realtime.Enqueue(stream, turn, RealtimeEventTypes.FuelUpdated, fuelPayload);

            if (burned > UInt128.Zero)
            {
                var cargoPayload = await RealtimeCargoPayloadBuilder.BuildAsync(
                    shipId,
                    _world,
                    _properties,
                    _ledger,
                    _shipStats,
                    [new ConvertSubstanceEffect(
                        shipEid, SubstanceLedgers.Protium, SubstanceLedgers.Slag, burned)],
                    "stop",
                    ct);
                if (cargoPayload != null)
                    _realtime.Enqueue(stream, turn, RealtimeEventTypes.CargoDelta, cargoPayload);
            }
        }

        return new StopResult(
            200,
            EntityId: shipId,
            FuelBurned: burned,
            SlagProduced: burned,
            CargoProtiumAfter: cargoProtiumAfter,
            FillAfter: fillAfter);
    }

    private IReadOnlyList<GameProperty> Attached(WorldEntityRecord entity)
    {
        if (_properties == null)
            return [];
        var catalog = _properties.Catalog();
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }

        return result;
    }
}
