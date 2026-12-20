using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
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
public sealed class FuelTurnHandler : IFlightFuelBurner, IIdleFuelHarvester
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
        var remainder = FuelEntropyRemainder.FromStateJson(profile.StateJson);
        var (nextRemainder, dust) = remainder.Accrue(plan.EntropyRemainder, currentTurn);
        if (balance.Value < plan.FuelToBurn)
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

        if (balance.Value < plan.FuelToBurn + dust)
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
        if (remaining.Value < balance.Value)
        {
            var tankCapacity = _shipStats != null
                ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
                : new UInt128(0, FuelPhysics.DefaultTankCapacity);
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
    public async Task ProcessIdleHarvestAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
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

            var harvest = FuelMath.ComputeIdleHarvest(settings, balance.Value, tankCap, mode);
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
        }
    }

    private Task<ShipFuelProfileData> ProfileAsync(long shipId, CancellationToken ct) =>
        _fuelProfile != null
            ? _fuelProfile.GetAsync(shipId, ct)
            : Task.FromResult(new ShipFuelProfileData(
                FuelSettings.Default, [], UInt128.Zero, UInt128.Zero, UInt128.Zero));
}
