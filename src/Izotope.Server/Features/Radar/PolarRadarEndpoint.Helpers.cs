using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Radar;

public static partial class PolarRadarEndpoint
{
    private static async Task<long> ResolvePulseCostAsync(
        ShipFuelProfile? profile,
        long shipId,
        CancellationToken ct)
    {
        if (profile == null)
            return (long)FuelSettings.Default.PulseCost;

        var data = await profile.GetAsync(shipId, ct);
        return Math.Min(long.MaxValue, (long)data.Settings.PulseCost);
    }

    /// <summary>
    /// Дрейф — только сущность со свойством tank при доступном леджере и нулевом
    /// фактическом fill (FuelTankFill.Resolve с актуальным балансом 101).
    /// Без tank или без леджера не считаем пустым из-за занулённого баланса.
    /// </summary>
    private static bool IsTankEmpty(ScannerCargoFuelService.Quote quote) =>
        quote.HasTank && quote.LedgerAvailable && quote.Fill == UInt128.Zero;

    private static UInt128 RemainingDistance(
        ActiveCourseRecord? status,
        long x,
        long y,
        long speed)
    {
        if (status == null || status.Mode == "idle")
            return UInt128.Zero;
        if (status.Mode == "target")
            return IntegerMath.Sqrt(WaveGeometry.DistSq(x, y, status.TargetX, status.TargetY));
        return new UInt128(0, (ulong)Math.Max(0L, status.RemainingHours ?? 0))
            * (ulong)Math.Max(0L, speed);
    }

    internal static int? ResolveHeadingDeg(ActiveCourseRecord? status, long x, long y)
    {
        if (status == null || status.Mode == "idle")
            return null;
        if (status.Mode == "heading")
            return status.HeadingDeg is { } heading ? ((heading % 360) + 360) % 360 : null;
        if (status.Mode != "target")
            return null;

        var (bearing, _) = PolarProjection.Compute(x, y, status.TargetX, status.TargetY);
        var rounded = (int)Math.Round(bearing, MidpointRounding.AwayFromZero);
        return ((rounded % 360) + 360) % 360;
    }

    private static long RemainingSeconds(ActiveCourseRecord? status, long x, long y, long speed)
    {
        if (status == null || status.Mode == "idle")
            return 0;
        if (status.Mode == "heading")
        {
            if (status.RemainingSeconds.HasValue)
                return Math.Max(0L, status.RemainingSeconds.Value);
            return Math.Max(0L, (status.RemainingHours ?? 0) * 3600L);
        }
        if (status.Mode == "target")
        {
            if (speed <= 0)
                return 0;
            var distance = RemainingDistance(status, x, y, speed);
            var scaled = distance * (UInt128)3600 + ((UInt128)(ulong)speed - 1);
            var seconds = scaled / (UInt128)(ulong)speed;
            return seconds > (UInt128)long.MaxValue ? long.MaxValue : (long)seconds;
        }

        return 0;
    }

    internal static (long VxMicroPerSec, long VyMicroPerSec) ResolveObserverVelocity(
        ActiveCourseRecord? status,
        long x,
        long y,
        long speed)
    {
        if (status == null || status.Mode == "idle" || speed <= 0)
            return (0, 0);
        if (status.Mode == "heading" && status.HeadingDeg.HasValue)
            return PolarMotionMath.HeadingVelocity(status.HeadingDeg.Value, speed);
        if (status.Mode == "target")
            return PolarMotionMath.VectorVelocity(status.TargetX - x, status.TargetY - y, speed);
        return (0, 0);
    }

    private static bool Hears(string mode) =>
        mode is "receive" or "radar-passive" or "radar-active";

    private static bool Exposes(string mode) =>
        mode is "transmit" or "radar-active";
}
