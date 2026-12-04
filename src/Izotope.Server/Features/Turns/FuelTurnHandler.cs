using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Топливная обработка в часовом тике (через TigerBeetle):
/// - в полёте: Protium (101) → Slag (216) в трюм корабля (+3% за receive); при пустом баке — стоп в дрейф;
/// - на стоянке: сбор CoronaPlasma (302) с ближайшей звезды → Protium (101) в бак (840/ч в silence, 100/ч при активной антенне).
/// </summary>
public sealed class FuelTurnHandler
{
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly AntennaRepository? _antennaRepo;
    private readonly WorldRepository? _worldRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly IEnumerable<IFuelConsumptionModifier> _modifiers;
    private ulong _seq = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public FuelTurnHandler(
        IEnumerable<IFuelConsumptionModifier> modifiers,
        TigerBeetleLedgerService? ledger = null,
        AntennaRepository? antennaRepo = null,
        WorldRepository? worldRepo = null,
        PlayerEventRepository? eventsRepo = null)
    {
        _modifiers = modifiers;
        _ledger = ledger;
        _antennaRepo = antennaRepo;
        _worldRepo = worldRepo;
        _eventsRepo = eventsRepo;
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

        await _ledger.CreateAccountAsync(shipEid, SubstanceLedgers.Slag);
        await _ledger.TransferBatchLinkedAsync([
            (AccountId.From(shipEid, SubstanceLedgers.Protium),
             AccountId.From(SystemEntityIds.SynthesisVault, SubstanceLedgers.Protium),
             new QuantumMass(plan.FuelToBurn), NextId()),
            (AccountId.From(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag),
             AccountId.From(shipEid, SubstanceLedgers.Slag),
             new QuantumMass(plan.SlagProduced), NextId()),
        ], linked: false);

        return true;
    }

    /// <summary>
    /// Накопление топлива на стоянке (со счёта ближайшей звезды в TigerBeetle).
    /// </summary>
    public async Task ProcessIdleHarvestAsync(HashSet<long> movingShipIds, CancellationToken ct = default)
    {
        if (_ledger == null || _worldRepo == null) return;

        var ships = await _worldRepo.GetAllPlayerShipsAsync(ct);
        var tankCap = new UInt128(0, FuelPhysics.DefaultTankCapacity);

        foreach (var (shipId, x, y) in ships)
        {
            if (movingShipIds.Contains(shipId)) continue;

            var shipEid = new EntityId((ulong)shipId);
            var mode = _antennaRepo != null ? (await _antennaRepo.GetAsync(shipId, ct)).Mode : "silence";
            var balance = await _ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium));
            var harvest = FuelPhysics.ComputeIdleHarvest(balance.Value, tankCap, mode);
            if (harvest == UInt128.Zero) continue;

            var starId = await _worldRepo.FindNearestStarIdAsync(x, y, ct);
            if (!starId.HasValue) continue;

            var starEid = new EntityId((ulong)starId.Value);
            var starCorona = await _ledger.GetBalanceAsync(AccountId.From(starEid, SubstanceLedgers.CoronaPlasma));
            var actual = starCorona.Value < harvest ? starCorona.Value : harvest;
            if (actual == UInt128.Zero) continue;

            await _ledger.CreateAccountAsync(shipEid, SubstanceLedgers.Protium);
            await _ledger.TransferBatchLinkedAsync([
                (AccountId.From(starEid, SubstanceLedgers.CoronaPlasma),
                 AccountId.From(SystemEntityIds.SynthesisVault, SubstanceLedgers.CoronaPlasma),
                 new QuantumMass(actual), NextId()),
                (AccountId.From(SystemEntityIds.SynthesisMint, SubstanceLedgers.Protium),
                 AccountId.From(shipEid, SubstanceLedgers.Protium),
                 new QuantumMass(actual), NextId()),
            ], linked: false);
        }
    }

    private UInt128 NextId() => new(0x4655454C_0001UL, Interlocked.Increment(ref _seq));
}
