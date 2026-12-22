using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Fuel;

/// <summary>
/// Топливная обработка в часовом тике.
/// Профиль берётся из свойства `fuel` корабля (иначе дефолты FuelSettings),
/// модификаторы — из свойств `fuel.economy` и глобальных DI:
/// - в полёте: burn_substance → waste_substance (+надбавка за receive и массу); при пустом баке — дрейф;
/// - на стоянке: harvest_substance с ближайшей звезды → burn_substance в бак;
/// - harvest_radius ограничивает дистанцию до звезды (0 — без ограничения).
/// Ёмкость бака (TankCapacity) берётся из ShipStatsProvider (свойство tank).
/// Фазы 100/200 зовут IFlightFuelBurner / IIdleFuelHarvester, не этот тип.
/// </summary>
public sealed class FuelTurnHandler : IFlightFuelBurner, IIdleFuelHarvester, IRealtimeIdleHarvestReporter, IRealtimeFlightFuelBurner
{
    private readonly ILedgerService? _ledger;
    private readonly AntennaRepository? _antennaRepo;
    private readonly WorldRepository? _worldRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly ShipStatsProvider? _shipStats;
    private readonly ShipFuelProfile? _fuelProfile;
    private readonly INotificationService? _notifications;

    public FuelTurnHandler(
        ILedgerService? ledger = null,
        AntennaRepository? antennaRepo = null,
        WorldRepository? worldRepo = null,
        PlayerEventRepository? eventsRepo = null,
        ShipStatsProvider? shipStats = null,
        ShipFuelProfile? fuelProfile = null,
        INotificationService? notifications = null)
    {
        _ledger = ledger;
        _antennaRepo = antennaRepo;
        _worldRepo = worldRepo;
        _eventsRepo = eventsRepo;
        _shipStats = shipStats;
        _fuelProfile = fuelProfile;
        _notifications = notifications;
    }

    /// <summary>
    /// Списывает топливо за 1 час полёта. Возвращает false, если бак пуст (корабль переходит в дрейф).
    /// </summary>
    public async Task<bool> TryBurnForFlightAsync(long shipId, long currentTurn, CancellationToken ct = default)
    {
        if (_ledger == null) return true;

        var shipEid = new EntityId((ulong)shipId);
        var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
        var profile = await ProfileAsync(shipId, ct);
        var plan = FuelMath.ComputeFlightBurn(
            profile.Settings,
            mode,
            profile.Modifiers,
            profile.Mass,
            profile.TotalMass,
            profile.CargoMass);
        var burnLedger = new LedgerId(profile.Settings.BurnSubstance);
        var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
        var tankCapacity = _shipStats != null
            ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
            : new UInt128(0, FuelPhysics.DefaultTankCapacity);
        var record = _worldRepo != null
            ? await _worldRepo.GetEntityWithSlotsAsync(shipId, ct)
            : null;
        var installed = InstalledProtium(record);
        // Issue #19: fill включает установленную ячейку 101; жжём его, при fill < расхода — дрейф.
        var fill = FuelTankFill.Resolve(
            record?.State ?? profile.StateJson, balance.Value, installed, tankCapacity);
        var remainder = FuelEntropyRemainder.FromStateJson(profile.StateJson);
        var (nextRemainder, dust) = remainder.Accrue(plan.EntropyRemainder, currentTurn);
        if (fill < plan.FuelToBurn)
        {
            if (_eventsRepo != null)
            {
                await _eventsRepo.AppendByShipAsync(
                    shipId,
                    currentTurn,
                    "fuel_empty",
                    "Топливо исчерпано. Корабль перешёл в дрейф (накопление топлива запущено; можно передать SOS).",
                    ct);
            }
            return false;
        }

        if (fill < plan.FuelToBurn + dust)
        {
            dust = UInt128.Zero;
            nextRemainder = remainder;
        }

        var opKey = DeterministicTransferId.BuildTurnOperationKey(currentTurn, 100, shipEid, "flight-burn");
        await _ledger.ConvertSubstanceAsync(
            debitEntity: shipEid,
            debitLedger: burnLedger,
            creditEntity: shipEid,
            creditLedger: new LedgerId(profile.Settings.WasteSubstance),
            amount: new QuantumMass(plan.FuelToBurn),
            idempotencyKey: opKey,
            entropyDust: new QuantumMass(dust));

        if (_worldRepo != null
            && (nextRemainder.Permille != remainder.Permille || dust > UInt128.Zero))
        {
            await _worldRepo.UpdateMechanicStateAsync(
                shipId, FuelEntropyRemainder.StateKey, nextRemainder.ToJson(), ct);
        }

        var remaining = await _ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
        var spent = plan.FuelToBurn + dust;
        var nextFill = fill > spent ? fill - spent : UInt128.Zero;
        if (_worldRepo != null)
        {
            await _worldRepo.UpdateMechanicStateAsync(
                shipId, FuelTankFill.StateKey, new FuelTankFill(nextFill).ToJson(), ct);
        }

        if (remaining.Value < balance.Value)
        {
            if (tankCapacity > UInt128.Zero)
            {
                var bucketBefore = FuelNotificationMath.ConsumedBucket(balance.Value, tankCapacity);
                var bucketAfter = FuelNotificationMath.ConsumedBucket(remaining.Value, tankCapacity);
                if (bucketBefore > bucketAfter)
                {
                    var spentSteps = bucketBefore - bucketAfter;
                    var spentPercent = spentSteps * 10;
                    _ = _notifications?.NotifyAsync(
                        $"⛽ Топливо: осталось {remaining.Value} (бак {tankCapacity}) — израсходовано {spentPercent}% бака (корабль #{shipId}).");
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Накопление топлива на стоянке (со счёта ближайшей звезды в TigerBeetle).
    /// Ёмкость бака рассчитывается по свойству tank; радиус сбора — из свойства fuel.
    /// </summary>
    public Task ProcessIdleHarvestAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        CancellationToken ct = default) =>
        ProcessIdleHarvestCoreAsync(movingShipIds, currentTurn, null, ct);

    public async Task<bool> TryBurnForFlightDtAsync(
        long shipId,
        long currentTurn,
        long dtSeconds,
        DateTimeOffset serverUtc,
        SimulationAccumulatorStore? accumulators,
        CancellationToken ct = default)
    {
        if (dtSeconds >= IntegerRateAccumulator.SecondsPerHour || accumulators == null)
            return await TryBurnForFlightAsync(shipId, currentTurn, ct);
        if (_ledger == null) return true;

        var shipEid = new EntityId((ulong)shipId);
        var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
        var profile = await ProfileAsync(shipId, ct);
        var settings = profile.Settings;
        var burnLedger = new LedgerId(settings.BurnSubstance);
        var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
        var tankCapacity = _shipStats != null
            ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
            : new UInt128(0, FuelPhysics.DefaultTankCapacity);
        var record = _worldRepo != null ? await _worldRepo.GetEntityWithSlotsAsync(shipId, ct) : null;
        var installed = InstalledProtium(record);
        var fill = FuelTankFill.Resolve(record?.State ?? profile.StateJson, balance.Value, installed, tankCapacity);
        var remainder = accumulators.Get(shipId).BurnRemainder;
        var step = FuelMath.ComputeFlightBurnDt(
            settings, mode, profile.Modifiers, profile.Mass, profile.TotalMass, profile.CargoMass,
            dtSeconds, remainder);
        accumulators.Update(shipId, s => s.BurnRemainder = step.NewRemainder);

        if (fill == UInt128.Zero)
        {
            if (_eventsRepo != null)
            {
                await _eventsRepo.AppendByShipAsync(
                    shipId, currentTurn, "fuel_empty",
                    "Топливо исчерпано. Корабль перешёл в дрейф (накопление топлива запущено; можно передать SOS).",
                    ct);
            }
            return false;
        }

        if (step.WholeDelta == UInt128.Zero)
            return true;
        if (fill < step.WholeDelta)
            return false;

        await _ledger.ConvertSubstanceAsync(
            debitEntity: shipEid,
            debitLedger: burnLedger,
            creditEntity: shipEid,
            creditLedger: new LedgerId(settings.WasteSubstance),
            amount: new QuantumMass(step.WholeDelta),
            idempotencyKey: DeterministicTransferId.BuildTurnOperationKey(currentTurn, 100, shipEid, "flight-burn-dt"));
        var nextFill = fill > step.WholeDelta ? fill - step.WholeDelta : UInt128.Zero;
        if (_worldRepo != null)
            await _worldRepo.UpdateMechanicStateAsync(shipId, FuelTankFill.StateKey, new FuelTankFill(nextFill).ToJson(), ct);
        return true;
    }

    public Task ProcessIdleHarvestRealtimeAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        IRealtimeBuffer buffer,
        long dtSeconds,
        SimulationAccumulatorStore? accumulators,
        DateTimeOffset serverUtc,
        CancellationToken ct = default)
    {
        if (dtSeconds >= IntegerRateAccumulator.SecondsPerHour || accumulators == null)
            return ProcessIdleHarvestCoreAsync(movingShipIds, currentTurn, buffer, ct);
        return ProcessIdleHarvestDtAsync(movingShipIds, currentTurn, buffer, dtSeconds, accumulators, ct);
    }

    private async Task ProcessIdleHarvestDtAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        IRealtimeBuffer buffer,
        long dtSeconds,
        SimulationAccumulatorStore accumulators,
        CancellationToken ct)
    {
        if (_ledger == null || _worldRepo == null) return;
        var ships = await _worldRepo.GetAllPlayerShipsAsync(ct);
        foreach (var (shipId, x, y) in ships)
        {
            if (movingShipIds.Contains(shipId)) continue;
            var shipEid = new EntityId((ulong)shipId);
            var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
            var profile = await ProfileAsync(shipId, ct);
            var settings = profile.Settings;
            var burnLedger = new LedgerId(settings.BurnSubstance);
            var harvestLedger = new LedgerId(settings.HarvestSubstance);
            var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
            var tankCap = _shipStats != null
                ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
                : new UInt128(0, FuelPhysics.DefaultTankCapacity);
            var record = await _worldRepo.GetEntityWithSlotsAsync(shipId, ct);
            if (record != null && string.Equals(record.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
                continue;
            var installed = InstalledProtium(record);
            var fill = FuelTankFill.Resolve(record?.State, balance.Value, installed, tankCap);
            var harvestRem = accumulators.Get(shipId).HarvestRemainder;
            var step = FuelMath.ComputeIdleHarvestDt(settings, fill, tankCap, mode, dtSeconds, harvestRem);
            accumulators.Update(shipId, s => s.HarvestRemainder = step.NewRemainder);
            if (step.WholeDelta == UInt128.Zero) continue;

            var harvest = step.WholeDelta;
            long starId;
            if (settings.HarvestRadius > 0)
            {
                var nearest = await _worldRepo.FindNearestStarAsync(x, y, ct);
                if (!nearest.HasValue) continue;
                if (!FuelMath.WithinHarvestRadius(settings, nearest.Value.DistanceSquared)) continue;
                starId = nearest.Value.Id;
            }
            else
            {
                var found = await _worldRepo.FindNearestStarIdAsync(x, y, ct);
                if (!found.HasValue) continue;
                starId = found.Value;
            }
            var starEid = new EntityId((ulong)starId);
            var starCorona = await _ledger.GetBalanceAsync(AccountId.From(starEid, harvestLedger));
            var actual = starCorona.Value < harvest ? starCorona.Value : harvest;
            if (actual == UInt128.Zero) continue;
            await _ledger.ConvertSubstanceAsync(
                debitEntity: starEid, debitLedger: harvestLedger,
                creditEntity: shipEid, creditLedger: burnLedger,
                amount: new QuantumMass(actual),
                idempotencyKey: DeterministicTransferId.BuildTurnOperationKey(currentTurn, 200, shipEid, "idle-harvest-dt"));
            var nextFill = fill + actual;
            if (nextFill > tankCap) nextFill = tankCap;
            await _worldRepo.UpdateMechanicStateAsync(shipId, FuelTankFill.StateKey, new FuelTankFill(nextFill).ToJson(), ct);
            var updated = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                shipId, _worldRepo, _ledger, null, _shipStats, _fuelProfile, null, _antennaRepo, ct);
            if (updated != null)
                buffer.Enqueue(RealtimeStreams.Entity(shipId), currentTurn, RealtimeEventTypes.FuelUpdated, updated);
        }
    }

    private async Task ProcessIdleHarvestCoreAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct = default)
    {
        if (_ledger == null || _worldRepo == null) return;

        var ships = await _worldRepo.GetAllPlayerShipsAsync(ct);

        foreach (var (shipId, x, y) in ships)
        {
            if (movingShipIds.Contains(shipId)) continue;

            var shipEid = new EntityId((ulong)shipId);
            var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
            var profile = await ProfileAsync(shipId, ct);
            var settings = profile.Settings;
            var burnLedger = new LedgerId(settings.BurnSubstance);
            var harvestLedger = new LedgerId(settings.HarvestSubstance);
            var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));

            // Ёмкость бака из дерева слотов (с фолбэком при отсутствии ShipStatsProvider)
            var tankCap = _shipStats != null
                ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
                : new UInt128(0, FuelPhysics.DefaultTankCapacity);

            var record = await _worldRepo.GetEntityWithSlotsAsync(shipId, ct);
            if (record != null && string.Equals(record.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
                continue;
            var installed = InstalledProtium(record);
            // Issue #19: сбор пишет в fill (включая установленную ячейку 101).
            var fill = FuelTankFill.Resolve(record?.State, balance.Value, installed, tankCap);
            var harvest = FuelMath.ComputeIdleHarvest(settings, fill, tankCap, mode);
            if (harvest == UInt128.Zero) continue;

            long starId;
            if (settings.HarvestRadius > 0)
            {
                var nearest = await _worldRepo.FindNearestStarAsync(x, y, ct);
                if (!nearest.HasValue
                    || !FuelMath.WithinHarvestRadius(settings, nearest.Value.DistanceSquared))
                    continue;
                starId = nearest.Value.Id;
            }
            else
            {
                var found = await _worldRepo.FindNearestStarIdAsync(x, y, ct);
                if (!found.HasValue) continue;
                starId = found.Value;
            }

            var starEid = new EntityId((ulong)starId);
            var starCorona = await _ledger.GetBalanceAsync(AccountId.From(starEid, harvestLedger));
            var actual = starCorona.Value < harvest ? starCorona.Value : harvest;
            if (actual == UInt128.Zero) continue;

            var opKey = DeterministicTransferId.BuildTurnOperationKey(currentTurn, 200, shipEid, "idle-harvest");
            await _ledger.ConvertSubstanceAsync(
                debitEntity: starEid,
                debitLedger: harvestLedger,
                creditEntity: shipEid,
                creditLedger: burnLedger,
                amount: new QuantumMass(actual),
                idempotencyKey: opKey);

            var nextFill = fill + actual;
            if (nextFill > tankCap)
                nextFill = tankCap;
            await _worldRepo.UpdateMechanicStateAsync(
                shipId, FuelTankFill.StateKey, new FuelTankFill(nextFill).ToJson(), ct);
            if (realtime != null)
            {
                var updated = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                    shipId, _worldRepo, _ledger, null, _shipStats, _fuelProfile,
                    null, _antennaRepo, ct);
                if (updated != null)
                {
                    realtime.Enqueue(
                        RealtimeStreams.Entity(shipId),
                        currentTurn,
                        RealtimeEventTypes.FuelUpdated,
                        updated);
                }
            }
        }
    }

    private static UInt128 InstalledProtium(WorldEntityRecord? entity)
    {
        var node = BlueprintSerializer.Deserialize(entity?.SlotsJson);
        if (node == null)
            return UInt128.Zero;
        return BlueprintValidator.FlattenTotalMaterials(node)
            .GetValueOrDefault(SubstanceLedgers.Protium);
    }

    private Task<ShipFuelProfileData> ProfileAsync(long shipId, CancellationToken ct) =>
        _fuelProfile != null
            ? _fuelProfile.GetAsync(shipId, ct)
            : Task.FromResult(new ShipFuelProfileData(
                FuelSettings.Default, [], UInt128.Zero, UInt128.Zero, UInt128.Zero));
}
