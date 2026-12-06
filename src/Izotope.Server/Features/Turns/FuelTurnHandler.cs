using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Топливная обработка в часовом тике (через TigerBeetle):
/// - в полёте: Protium (101) → Slag (216) в трюм корабля (+3% за receive); при пустом баке — стоп в дрейф;
/// - на стоянке: сбор CoronaPlasma (302) с ближайшей звезды → Protium (101) в бак.
/// Ёмкость бака (TankCapacity) берётся из дерева слотов корабля (EntityStatsCalculator).
/// </summary>
public sealed class FuelTurnHandler
{
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly AntennaRepository? _antennaRepo;
    private readonly WorldRepository? _worldRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly IEnumerable<IFuelConsumptionModifier> _modifiers;
    private readonly ShipStatsProvider? _shipStats;

    public FuelTurnHandler(
        IEnumerable<IFuelConsumptionModifier> modifiers,
        TigerBeetleLedgerService? ledger = null,
        AntennaRepository? antennaRepo = null,
        WorldRepository? worldRepo = null,
        PlayerEventRepository? eventsRepo = null,
        ShipStatsProvider? shipStats = null)
    {
        _modifiers = modifiers;
        _ledger = ledger;
        _antennaRepo = antennaRepo;
        _worldRepo = worldRepo;
        _eventsRepo = eventsRepo;
        _shipStats = shipStats;
    }

    /// <summary>
    /// Списывает топливо за 1 час полёта. Возвращает false, если бак пуст (корабль переходит в дрейф).
    /// </summary>
    public async Task<bool> TryBurnForFlightAsync(long shipId, long currentTurn, CancellationToken ct = default)
    {
        if (_ledger == null) return true;

        var shipEid = new EntityId((ulong)shipId);
        var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
        var plan = FuelPhysics.ComputeFlightBurn(mode, _modifiers);
        var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium));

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

        var opKey = DeterministicTransferId.BuildTurnOperationKey(currentTurn, 100, shipEid, "flight-burn");
        await _ledger.ConvertSubstanceAsync(
            debitEntity: shipEid,
            debitLedger: SubstanceLedgers.Protium,
            creditEntity: shipEid,
            creditLedger: SubstanceLedgers.Slag,
            amount: new QuantumMass(plan.FuelToBurn),
            idempotencyKey: opKey);

        return true;
    }

    /// <summary>
    /// Накопление топлива на стоянке (со счёта ближайшей звезды в TigerBeetle).
    /// Ёмкость бака рассчитывается по дереву слотов каждого корабля.
    /// </summary>
    public async Task ProcessIdleHarvestAsync(
        HashSet<long> movingShipIds,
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
            var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium));

            // Ёмкость бака из дерева слотов (с фолбэком при отсутствии ShipStatsProvider)
            var tankCap = _shipStats != null
                ? (await _shipStats.GetShipStatsAsync(shipId, ct)).TankCapacity
                : new UInt128(0, FuelPhysics.DefaultTankCapacity);

            var harvest = FuelPhysics.ComputeIdleHarvest(balance.Value, tankCap, mode);
            if (harvest == UInt128.Zero) continue;

            var starId = await _worldRepo.FindNearestStarIdAsync(x, y, ct);
            if (!starId.HasValue) continue;

            var starEid = new EntityId((ulong)starId.Value);
            var starCorona = await _ledger.GetBalanceAsync(AccountId.From(starEid, SubstanceLedgers.CoronaPlasma));
            var actual = starCorona.Value < harvest ? starCorona.Value : harvest;
            if (actual == UInt128.Zero) continue;

            var opKey = DeterministicTransferId.BuildTurnOperationKey(currentTurn, 200, shipEid, "idle-harvest");
            await _ledger.ConvertSubstanceAsync(
                debitEntity: starEid,
                debitLedger: SubstanceLedgers.CoronaPlasma,
                creditEntity: shipEid,
                creditLedger: SubstanceLedgers.Protium,
                amount: new QuantumMass(actual),
                idempotencyKey: opKey);
        }
    }
}