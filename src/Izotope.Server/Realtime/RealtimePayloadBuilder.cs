using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;

namespace Izotope.Server.Realtime;

/// <summary>Строит публичные payload'ы Real-Time событий без сырых координат.</summary>
public static class RealtimePayloadBuilder
{
    public static async Task<FuelUpdatedPayload?> BuildFuelUpdatedAsync(
        long entityId,
        WorldRepository? world,
        ILedgerService? ledger,
        PropertyFileStore? properties,
        IShipStatsProvider? shipStats,
        ShipFuelProfile? fuelProfile,
        NavigationRepository? navRepo,
        AntennaRepository? antennaRepo,
        CancellationToken ct = default)
    {
        if (world == null || ledger == null)
            return null;

        var shipEid = new EntityId((ulong)entityId);
        var balance = await ledger.GetBalanceAsync(
            AccountId.From(shipEid, SubstanceLedgers.Protium));
        var record = await world.GetEntityWithSlotsAsync(entityId, ct);
        var installed = InstalledProtium(record);
        var stats = shipStats != null
            ? await shipStats.GetShipStatsAsync(entityId, ct)
            : null;
        var tankCap = stats != null
            ? stats.TankCapacity
            : new UInt128(0, FuelPhysics.DefaultTankCapacity);
        var fill = FuelTankFill.Resolve(record?.State, balance.Value, installed, tankCap);
        var cargoProtium = FuelTankFill.CargoProtium(balance.Value, fill);
        var profile = fuelProfile != null
            ? await fuelProfile.GetAsync(entityId, ct)
            : new ShipFuelProfileData(
                FuelSettings.Default, [], UInt128.Zero, UInt128.Zero, UInt128.Zero,
                record?.State ?? "{}");
        var settings = profile.Settings;
        var nav = navRepo != null ? await navRepo.GetFullStatusAsync(entityId, ct) : null;
        var inTransit = nav != null && nav.Mode != "idle";
        var antennaMode = antennaRepo != null
            ? (await antennaRepo.GetAsync(entityId, ct)).Mode
            : "silence";
        var burn = inTransit
            ? FuelMath.ComputeFlightBurn(
                settings, antennaMode, profile.Modifiers,
                profile.Mass, profile.TotalMass, profile.CargoMass).FuelToBurn
            : UInt128.Zero;
        var harvest = UInt128.Zero;
        if (!inTransit)
        {
            var shipX = nav?.X ?? record?.X ?? 0;
            var shipY = nav?.Y ?? record?.Y ?? 0;
            var nearest = await world.FindNearestStarAsync(shipX, shipY, ct);
            if (nearest.HasValue
                && (settings.HarvestRadius <= 0
                    || FuelMath.WithinHarvestRadius(settings, nearest.Value.DistanceSquared)))
            {
                var distanceSq = new UInt128(0, (ulong)Math.Max(0L, nearest.Value.DistanceSquared));
                harvest = FuelMath.ComputeIdleHarvest(
                    settings, fill, tankCap, antennaMode, distanceSq);
            }
        }

        return new FuelUpdatedPayload
        {
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            AccountBalance101 = balance.Value.ToString(CultureInfo.InvariantCulture),
            InstalledCell101 = installed.ToString(CultureInfo.InvariantCulture),
            Fill = fill.ToString(CultureInfo.InvariantCulture),
            CargoProtium = cargoProtium.ToString(CultureInfo.InvariantCulture),
            TankCapacity = tankCap.ToString(CultureInfo.InvariantCulture),
            BurnPerHour = burn.ToString(CultureInfo.InvariantCulture),
            HarvestPerHour = harvest.ToString(CultureInfo.InvariantCulture),
            InTransit = inTransit,
            TotalMass = profile.TotalMass.ToString(CultureInfo.InvariantCulture),
        };
    }

    public static NavUpdatedPayload BuildNavUpdated(
        long entityId,
        GlyphCodec codec,
        long x,
        long y,
        long? targetX,
        long? targetY,
        string mode,
        int? headingDeg,
        long? remainingHours,
        long speed,
        long maxSpeed)
    {
        var inTransit = !string.Equals(mode, "idle", StringComparison.Ordinal);
        UInt128 remaining = UInt128.Zero;
        if (inTransit && targetX.HasValue && targetY.HasValue)
            remaining = IntegerMath.Sqrt(WaveGeometry.DistSq(x, y, targetX.Value, targetY.Value));
        else if (inTransit)
            remaining = new UInt128(0, (ulong)Math.Max(0L, remainingHours ?? 0))
                * (ulong)Math.Max(0L, speed);
        var estimated = inTransit && speed > 0
            ? (long)(remaining / (ulong)speed)
                + (remaining % (ulong)speed == UInt128.Zero ? 0 : 1)
            : 0;

        return new NavUpdatedPayload
        {
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            CurrentGlyph = codec.EncodeStable(x, y),
            TargetGlyph = targetX.HasValue && targetY.HasValue
                ? codec.EncodeStable(targetX.Value, targetY.Value)
                : null,
            CourseMode = mode,
            InTransit = inTransit,
            HeadingDeg = headingDeg,
            RemainingHours = remainingHours,
            RemainingDistance = remaining.ToString(CultureInfo.InvariantCulture),
            Speed = speed,
            MaxSpeed = maxSpeed,
            EstimatedHours = estimated,
        };
    }

    public static AntennaUpdatedPayload BuildAntennaUpdated(
        long entityId,
        string mode,
        long offlineUntilTurn,
        long currentTurn) => new()
    {
        EntityId = entityId.ToString(CultureInfo.InvariantCulture),
        Mode = mode,
        OfflineUntilTurn = offlineUntilTurn,
        Online = currentTurn >= offlineUntilTurn,
        CurrentTurn = currentTurn,
    };

    private static UInt128 InstalledProtium(WorldEntityRecord? entity)
    {
        var node = BlueprintSerializer.Deserialize(entity?.SlotsJson);
        return node == null
            ? UInt128.Zero
            : BlueprintValidator.FlattenTotalMaterials(node)
                .GetValueOrDefault(SubstanceLedgers.Protium);
    }
}
