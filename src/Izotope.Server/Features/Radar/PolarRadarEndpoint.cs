using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Radar;

/// <summary>Эгоцентричный полярный радар наблюдателя: GET /api/radar/polar?entityId=.</summary>
public static partial class PolarRadarEndpoint
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapPolarRadarEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/radar/polar", HandleAsync);
        return app;
    }

    public static async Task<IResult> HandleAsync(
        HttpContext http,
        string? entityId,
        WorldRepository? world,
        RadarContactQuery? contactQuery,
        NavigationRepository? navRepo,
        AntennaRepository? antennaRepo,
        SignalWaveRepository? waveRepo,
        RadarEchoRepository? echoRepo,
        ExploredSectorRepository? exploredRepo,
        TurnStateRepository? turnRepo,
        RadarOptions options,
        RadarTimingOptions timing,
        GlyphCodec codec,
        ShipStatsProvider? shipStats = null,
        PlayerDiscoveryRepository? discoveryRepo = null,
        ShipFuelProfile? fuelProfile = null,
        ILedgerService? ledger = null,
        PropertyFileStore? propertyStore = null,
        ScannerCargoFuelService? scannerFuel = null,
        CancellationToken ct = default,
        string? scope = null,
        InterstellarScanService? interstellarScan = null,
        SimulationAccumulatorStore? accumulators = null)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (world == null || contactQuery == null || navRepo == null || antennaRepo == null
            || waveRepo == null || turnRepo == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

        var (entity, error) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
        if (error != null)
            return error;

        var shipId = entity!.Id;
        var serverUtc = DateTimeOffset.UtcNow;
        var turn = await turnRepo.GetCurrentTurnAsync(ct);
        var simSeconds = await turnRepo.GetSimSecondsAsync(ct);
        var nextTickUtc = await turnRepo.GetNextTickUtcAsync(ct);
        var status = await navRepo.GetFullStatusAsync(shipId, ct);
        var x = status?.X ?? entity.X;
        var y = status?.Y ?? entity.Y;
        var mode = status?.Mode ?? "idle";
        var (antennaMode, antennaUntilTurn, antennaUntilUtc) = await antennaRepo.GetWithUtcAsync(shipId, ct);
        var online = AntennaTiming.IsOnline(antennaUntilTurn, antennaUntilUtc, turn, serverUtc);
        var listening = online && Hears(antennaMode);
        var stats = shipStats != null ? await shipStats.GetShipStatsAsync(shipId, ct) : null;
        var maxSpeed = stats?.MaxSpeed ?? 0;
        var targetGlyph = status != null && status.Mode == "target"
            ? codec.EncodeStable(status.TargetX, status.TargetY)
            : null;
        var remaining = RemainingDistance(status, x, y, maxSpeed);
        var remainingSeconds = RemainingSeconds(status, x, y, maxSpeed);
        var inTransit = mode != "idle";
        var fuelService = scannerFuel
            ?? new ScannerCargoFuelService(world, propertyStore, ledger, shipStats, fuelProfile);
        var fuelQuote = await fuelService.GetQuoteAsync(shipId, ct);
        var isDrifting = inTransit && maxSpeed > 0 && IsTankEmpty(fuelQuote);
        var subUnitPermille = inTransit && accumulators != null
            ? (int)Math.Clamp(
                accumulators.Get(shipId).DistRemainder * 1000L
                    / IntegerRateAccumulator.SecondsPerHour,
                0L,
                999L)
            : 0;
        string? targetName = null;
        if (status?.TargetEntityId is long targetEntityId)
        {
            var names = await world.GetDisplayNamesByIdsAsync([targetEntityId], ct);
            names.TryGetValue(targetEntityId, out targetName);
        }
        double? targetBearingDeg = null;
        double? targetDistance = null;
        long? exactRemainingSeconds = null;
        if (status != null && string.Equals(status.Mode, "target", StringComparison.Ordinal))
        {
            var (bearing, distance) = PolarProjection.Compute(x, y, status.TargetX, status.TargetY);
            targetBearingDeg = bearing;
            targetDistance = distance;
            exactRemainingSeconds = RemainingSeconds(status, x, y, maxSpeed);
        }
        else if (status != null && string.Equals(status.Mode, "heading", StringComparison.Ordinal))
        {
            if (status.HeadingDeg.HasValue)
                targetBearingDeg = status.HeadingDeg.Value;
            exactRemainingSeconds = RemainingSeconds(status, x, y, maxSpeed);
            if (exactRemainingSeconds.HasValue && status.HeadingDeg.HasValue)
                targetDistance = maxSpeed * exactRemainingSeconds.Value / 3600.0;
        }
        var planetInfo = await new PlanetStatusService().ResolveAsync(world, entity, ct);
        var observer = new PolarObserverDto
        {
            EntityId = shipId.ToString(CultureInfo.InvariantCulture),
            DisplayName = string.IsNullOrWhiteSpace(entity.DisplayName) ? null : entity.DisplayName,
            TemplateName = string.IsNullOrWhiteSpace(entity.TemplateName) ? null : entity.TemplateName,
            CurrentGlyph = codec.EncodeStable(x, y),
            InTransit = inTransit,
            IsDrifting = isDrifting,
            CourseMode = mode,
            TargetGlyph = targetGlyph,
            TargetEntityId = status?.TargetEntityId?.ToString(CultureInfo.InvariantCulture),
            TargetName = string.IsNullOrWhiteSpace(targetName) ? null : targetName,
            TargetBearingDeg = targetBearingDeg,
            TargetDistance = targetDistance,
            RemainingSeconds = exactRemainingSeconds,
            PlanetStatus = planetInfo.Status,
            PlanetId = planetInfo.PlanetId?.ToString(CultureInfo.InvariantCulture),
            PlanetName = string.IsNullOrWhiteSpace(planetInfo.PlanetName) ? null : planetInfo.PlanetName,
            HeadingDeg = ResolveHeadingDeg(status, x, y),
            Speed = inTransit ? maxSpeed : 0,
            MaxSpeed = maxSpeed,
            SpeedUnit = "ед./ч",
            SubUnitPermille = subUnitPermille,
            RemainingDistance = remaining.ToString(CultureInfo.InvariantCulture),
            EstimatedArrivalUtc = remainingSeconds > 0
                ? serverUtc.AddSeconds(remainingSeconds)
                : null,
            Antenna = new PolarAntennaDto
            {
                Mode = antennaMode,
                Online = online,
                OfflineUntilTurn = antennaUntilTurn,
                Listening = listening,
                Exposed = Exposes(antennaMode),
            },
        };

        var normalizedScope = string.Equals(scope, "galaxy", StringComparison.OrdinalIgnoreCase)
            ? "galaxy"
            : "system";
        var contacts = await PolarRadarContacts.BuildAsync(
            world, contactQuery, exploredRepo, discoveryRepo, navRepo, options, codec, player,
            shipId, x, y, listening, turn, ct, normalizedScope);
        var waves = PolarRadarPayloads.Waves(
            await waveRepo.GetActiveWavesAsync(ct), shipId, x, y, listening,
            codec, options, timing, serverUtc);
        var echoes = PolarRadarPayloads.Echoes(
            echoRepo == null ? [] : await echoRepo.GetActiveForObserverAsync(shipId, ct),
            x, y, serverUtc);
        var activeScan = await waveRepo.GetActiveScanAsync(
            shipId, serverUtc, turn, timing.TickIntervalSeconds, ct);
        var pulseFuelCost = await ResolvePulseCostAsync(fuelProfile, shipId, ct);
        var interstellarService = interstellarScan
            ?? new InterstellarScanService(world, propertyStore, shipStats, fuelService);
        var interstellarInfo = await interstellarService.GetScannerInfoAsync(
            shipId, player.ShipEntityId, ct);

        return Results.Ok(new PolarRadarSnapshotDto
        {
            ServerUtc = serverUtc,
            CurrentTurn = turn,
            SimSeconds = simSeconds,
            NextTickUtc = nextTickUtc,
            TickIntervalSeconds = timing.TickIntervalSeconds,
            Observer = observer,
            PassiveRadius = options.NearPassiveRadius,
            Scanner = new PolarScannerDto
            {
                NearPassiveRadius = options.NearPassiveRadius,
                BaseRange360 = options.BaseRange360,
                MaxBeamRange = options.MaxBeamRange,
                MinSectorDeg = options.MinSectorDeg,
                ScannerPowerPercent = options.ScannerPowerPercent,
                PulseFuelCost = pulseFuelCost,
                CargoProtium = fuelQuote.CargoProtium.ToString(CultureInfo.InvariantCulture),
                HasCargo = fuelQuote.HasCargo,
                HasTank = fuelQuote.HasTank,
                EffectivePulseFuelCost = fuelQuote.PulseCost.ToString(CultureInfo.InvariantCulture),
                Interstellar = new PolarInterstellarScannerDto
                {
                    Available = interstellarInfo.Available,
                    Reason = interstellarInfo.Reason,
                    RequiresIdle = interstellarInfo.RequiresIdle,
                    BaseRange360 = interstellarInfo.BaseRange360,
                    MaxBeamRange = interstellarInfo.MaxBeamRange,
                    WaveSpeedUnitsPerSec = interstellarInfo.WaveSpeedUnitsPerSec,
                    PulseSubstanceId = checked((int)SubstanceLedgers.Protium.Value),
                    PulseCost = interstellarInfo.PulseCost.ToString(CultureInfo.InvariantCulture),
                    PulseCostMultiplier = interstellarInfo.PulseCostMultiplier,
                    AvailableProtium = interstellarInfo.AvailableProtium.ToString(CultureInfo.InvariantCulture),
                    ResourceSource = interstellarInfo.ResourceSource,
                    MountedModuleNames = interstellarInfo.MountedModuleNames,
                },
            },
            Contacts = contacts,
            Waves = waves,
            Echoes = echoes,
            ActiveScan = PolarRadarMapper.ToActiveScanDto(activeScan),
        });
    }
}
