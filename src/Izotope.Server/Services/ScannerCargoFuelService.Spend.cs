using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Server.Services;

public sealed partial class ScannerCargoFuelService
{
    /// <summary>Обычный импульс: цена из свойства fuel и ScannerSpec (как раньше).</summary>
    public async Task<SpendResult> SpendPulseAsync(
        long entityId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_ledger == null || _world == null || _properties == null)
            return Unavailable();

        var quote = await GetQuoteAsync(entityId, ct);
        return await SpendQuoteAsync(entityId, quote, quote.PulseCost, idempotencyKey, ct);
    }

    /// <summary>Импульс с явной ценой (межзвёздный: обычная цена × pulseCostMultiplier).</summary>
    public async Task<SpendResult> SpendPulseAsync(
        long entityId,
        UInt128 pulseCost,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_ledger == null || _world == null || _properties == null)
            return Unavailable();

        var quote = await GetQuoteAsync(entityId, ct);
        return await SpendQuoteAsync(entityId, quote, pulseCost, idempotencyKey, ct);
    }

    private async Task<SpendResult> SpendQuoteAsync(
        long entityId,
        Quote quote,
        UInt128 pulseCost,
        string idempotencyKey,
        CancellationToken ct)
    {
        if (!quote.EntityFound)
        {
            return new SpendResult(
                SpendStatus.Unavailable, pulseCost, quote.CargoProtium,
                quote.CargoProtium, quote.HasCargo, quote.HasTank);
        }

        if (!quote.HasCargo)
        {
            return new SpendResult(
                SpendStatus.NoCargo, pulseCost, quote.CargoProtium,
                quote.CargoProtium, false, quote.HasTank);
        }

        var freeCargo = CargoLedger.Free(quote.BalanceProtium, quote.InstalledProtium);
        if (pulseCost > quote.CargoProtium || pulseCost > freeCargo)
        {
            return new SpendResult(
                SpendStatus.Insufficient, pulseCost, quote.CargoProtium,
                quote.CargoProtium, true, quote.HasTank);
        }

        if (pulseCost > UInt128.Zero)
        {
            var eid = new EntityId((ulong)entityId);
            await _ledger!.ConvertSubstanceAsync(
                debitEntity: eid,
                debitLedger: SubstanceLedgers.Protium,
                creditEntity: eid,
                creditLedger: SubstanceLedgers.Slag,
                amount: new QuantumMass(pulseCost),
                idempotencyKey: idempotencyKey);
        }

        return new SpendResult(
            SpendStatus.Ok,
            pulseCost,
            quote.CargoProtium - pulseCost,
            quote.CargoProtium,
            true,
            quote.HasTank);
    }

    private static SpendResult Unavailable() =>
        new(SpendStatus.Unavailable, UInt128.Zero, UInt128.Zero, UInt128.Zero, false, false);
}
