using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Scan;

public static partial class SignalEndpoint
{
    private static async Task<(IResult? Error, UInt128 Cost, UInt128 CargoProtiumAfter)> ChargeScanAsync(
        HttpContext http,
        string kind,
        AuthenticatedPlayer player,
        string idem,
        long targetId,
        ScannerSpec spec,
        FuelSettings settings,
        WorldRepository? world,
        PropertyFileStore properties,
        ShipStatsProvider shipStats,
        ShipFuelProfile fuelProfile,
        ScannerCargoFuelService? scannerFuel,
        ILedgerService? ledger,
        CancellationToken ct)
    {
        if (kind == "scan_pulse")
        {
            if (ledger == null)
            {
                return (Results.Json(new { error = "Леджер не подключён" }, statusCode: 503),
                    UInt128.Zero, UInt128.Zero);
            }

            var fuelService = scannerFuel
                ?? http.RequestServices.GetService<ScannerCargoFuelService>()
                ?? new ScannerCargoFuelService(world, properties, ledger, shipStats, fuelProfile);
            var spend = await fuelService.SpendPulseAsync(
                targetId,
                $"signal:{kind}:{player.PlayerId}:{idem.Trim()}",
                ct);
            return spend.Status switch
            {
                ScannerCargoFuelService.SpendStatus.Ok => (null, spend.Cost, spend.CargoProtium),
                ScannerCargoFuelService.SpendStatus.NoCargo => (Results.Conflict(new
                {
                    error = "У сущности нет трюма для питания сканера",
                    code = "no_cargo",
                }), UInt128.Zero, UInt128.Zero),
                ScannerCargoFuelService.SpendStatus.Insufficient => (Results.Conflict(new
                {
                    error = $"В трюме недостаточно Protium 101: нужно {spend.Cost}, в трюме {spend.CargoProtiumBefore}",
                    code = "insufficient_cargo_protium",
                    need = spend.Cost.ToString(),
                    available = spend.CargoProtiumBefore.ToString(),
                }), UInt128.Zero, UInt128.Zero),
                ScannerCargoFuelService.SpendStatus.Unavailable => (Results.Json(new
                {
                    error = "Сервис топлива или сущность недоступны",
                    code = "scan_fuel_unavailable",
                }, statusCode: 503), UInt128.Zero, UInt128.Zero),
                _ => (Results.Json(new { error = "Леджер не подключён" }, statusCode: 503),
                    UInt128.Zero, UInt128.Zero),
            };
        }

        var energyCost = ScannerPhysics.ComputePulseEnergyCost(spec, FuelMath.PulseCost(settings));
        var burnLedger = new LedgerId(settings.BurnSubstance);
        var wasteLedger = new LedgerId(settings.WasteSubstance);
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var shipEid = new EntityId((ulong)targetId);
            var balance = await ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
            if (balance.Value < energyCost)
            {
                return (Results.Conflict(new
                {
                    error = $"Недостаточно топлива (нужно {energyCost}, в баке {balance.Value})",
                }), UInt128.Zero, UInt128.Zero);
            }

            await ledger.ConvertSubstanceAsync(
                debitEntity: shipEid,
                debitLedger: burnLedger,
                creditEntity: shipEid,
                creditLedger: wasteLedger,
                amount: new QuantumMass(energyCost),
                idempotencyKey: $"signal:{kind}:{player.PlayerId}:{idem.Trim()}");
        }

        return (null, energyCost, UInt128.Zero);
    }

    private static IResult BuildWaveResult(
        string kind,
        long waveId,
        int angleStart,
        int angleEnd,
        int sectorWidth,
        int scannerPowerPercent,
        long speed,
        long speedPerSec,
        long maxRadius,
        UInt128 energyCost,
        UInt128 cargoProtiumAfter)
    {
        if (kind == "scan_pulse")
        {
            return Results.Ok(new
            {
                waveId,
                kind,
                angleStart,
                angleEnd,
                sectorWidth,
                scannerPowerPercent,
                speed,
                speedPerSec,
                maxRadius,
                energyCostStub = energyCost.ToString(),
                fuelSource = "cargo",
                fuelSpent = energyCost.ToString(),
                cargoProtium = cargoProtiumAfter.ToString(),
            });
        }

        return Results.Ok(new
        {
            waveId,
            kind,
            angleStart,
            angleEnd,
            sectorWidth,
            scannerPowerPercent,
            speed,
            speedPerSec,
            maxRadius,
            energyCostStub = energyCost.ToString(),
        });
    }
}
