using System.Globalization;
using Izotope.Core.Constants;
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

/// <summary>
/// Полная карточка обнаруженной цели: GET /api/radar/contact/{targetEntityId}?observerEntityId=.
/// Неразведанный объект вне NearPassiveRadius возвращает 403. Сырые x/y наружу не отдаются.
/// </summary>
public static class RadarContactEndpoint
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapRadarContactEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/radar/contact/{targetEntityId}", HandleAsync);
        return app;
    }

    public static async Task<IResult> HandleAsync(
        HttpContext http,
        string targetEntityId,
        string? observerEntityId,
        WorldRepository? world,
        PlayerDiscoveryRepository? discoveryRepo,
        NavigationRepository? navRepo,
        RadarOptions options,
        GlyphCodec codec,
        ShipStatsProvider? shipStats = null,
        ShipFuelProfile? fuelProfile = null,
        ILedgerService? ledger = null,
        PropertyFileStore? propertyStore = null,
        AntennaRepository? antennaRepo = null,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (world == null || discoveryRepo == null || navRepo == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

        if (!OwnedEntityRules.TryParseEntityId(targetEntityId, out var targetId))
            return Results.BadRequest(new { error = "targetEntityId: нужен EntityId строкой." });

        var (observer, error) = await OwnedEntityRules.ResolveAsync(observerEntityId, player, world, ct);
        if (error != null)
            return error;

        var target = await world.GetEntityWithSlotsAsync(targetId, ct);
        if (target == null)
            return Results.NotFound(new { error = $"Сущность {targetId} не найдена." });

        var status = await navRepo.GetFullStatusAsync(observer!.Id, ct);
        var ox = status?.X ?? observer.X;
        var oy = status?.Y ?? observer.Y;
        var (bearing, distance) = PolarProjection.Compute(ox, oy, target.X, target.Y);

        var source = await ResolveSourceAsync(
            target, observer, player, discoveryRepo, options, distance, ct);
        if (source.Source == null)
        {
            return Results.Json(
                new { error = "Цель не обнаружена: нужен скан, эхо или непосредственный контакт." },
                statusCode: StatusCodes.Status403Forbidden);
        }

        var (totalMass, composition, tiers) = RadarContactCompositionMath.Build(target);
        RadarContactNavigationDto? navigation = null;
        RadarContactFuelDto? fuel = null;
        RadarContactCargoDto? cargo = null;
        if (source.Source == "own")
        {
            var own = await RadarContactOwnBlocksBuilder.BuildAsync(
                target, navRepo, codec, shipStats, fuelProfile, ledger, propertyStore, antennaRepo, ct);
            navigation = own.Navigation;
            fuel = own.Fuel;
            cargo = own.Cargo;
        }

        return Results.Ok(new RadarContactDetailsDto
        {
            EntityId = target.Id.ToString(CultureInfo.InvariantCulture),
            Glyph = codec.EncodeStable(target.X, target.Y),
            Kind = target.TemplateName,
            Name = target.DisplayName,
            Source = source.Source,
            DiscoveredAtUtc = source.DiscoveredAtUtc,
            BearingDeg = bearing,
            Distance = distance,
            TotalMass = totalMass,
            BlueprintCode = target.BlueprintId,
            Extractable = EntityTemplates.HasCapability(target.TemplateName, EntityCapabilities.IsExtractable),
            Tiers = tiers,
            Composition = composition,
            Properties = target.Properties,
            Navigation = navigation,
            Fuel = fuel,
            Cargo = cargo,
        });
    }

    private static async Task<(string? Source, DateTimeOffset? DiscoveredAtUtc)> ResolveSourceAsync(
        WorldEntityRecord target,
        WorldEntityRecord observer,
        AuthenticatedPlayer player,
        PlayerDiscoveryRepository discoveryRepo,
        RadarOptions options,
        double distance,
        CancellationToken ct)
    {
        if (target.Id == observer.Id
            || target.Id == player.ShipEntityId
            || target.ControllerPlayerId == player.PlayerId)
            return ("own", null);

        var discovered = await discoveryRepo.GetAsync(player.PlayerId, target.Id, ct);
        if (discovered != null)
            return ("charted", discovered.DiscoveredAtUtc);

        if (distance <= Math.Max(0L, options.NearPassiveRadius))
            return ("passive", null);

        return (null, null);
    }
}
