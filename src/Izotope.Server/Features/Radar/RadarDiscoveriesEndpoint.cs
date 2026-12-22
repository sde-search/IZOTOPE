using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Mechanics;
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
/// Все открытые игроком тела со снимком состава: GET /api/radar/discoveries?entityId=.
/// Без лимита MaxContacts и без сырых координат.
/// </summary>
public static class RadarDiscoveriesEndpoint
{
    private const int DefaultLimit = 500;
    private const int MaxLimit = 500;

    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapRadarDiscoveriesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/radar/discoveries", HandleAsync);
        return app;
    }

    public static async Task<IResult> HandleAsync(
        HttpContext http,
        string? entityId,
        WorldRepository? world,
        PlayerDiscoveryRepository? discoveryRepo,
        NavigationRepository? navRepo,
        GlyphCodec codec,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (world == null || discoveryRepo == null || navRepo == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

        var (observer, error) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
        if (error != null)
            return error;

        var status = await navRepo.GetFullStatusAsync(observer!.Id, ct);
        var ox = status?.X ?? observer.X;
        var oy = status?.Y ?? observer.Y;

        var limit = ParseLimit(http.Request.Query["limit"].FirstOrDefault());
        var offset = ParseOffset(http.Request.Query["offset"].FirstOrDefault());

        var all = await discoveryRepo.GetForPlayerAsync(player.PlayerId, ct);
        var total = all.Count;
        var slice = all.Skip(offset).Take(limit).ToList();

        IReadOnlyList<WorldEntityRecord> entities = slice.Count == 0
            ? []
            : await world.GetEntitiesWithSlotsByIdsAsync(
                slice.Select(record => record.EntityId).ToList(), ct);
        var entityById = entities.ToDictionary(entity => entity.Id);

        var parentIds = new HashSet<long>();
        foreach (var record in slice)
        {
            if (entityById.TryGetValue(record.EntityId, out var entity)
                && entity.ParentEntityId is long parentId)
                parentIds.Add(parentId);
        }
        var parentNames = parentIds.Count == 0
            ? new Dictionary<long, string>()
            : await world.GetDisplayNamesByIdsAsync(parentIds, ct);

        var discoveries = new List<RadarDiscoveryDto>(slice.Count);
        foreach (var record in slice)
        {
            entityById.TryGetValue(record.EntityId, out var entity);
            var tx = entity?.X ?? record.TargetX;
            var ty = entity?.Y ?? record.TargetY;
            var (bearing, distance) = PolarProjection.Compute(ox, oy, tx, ty);

            var glyph = entity != null
                ? codec.EncodeStable(tx, ty)
                : (string.IsNullOrWhiteSpace(record.TargetGlyph)
                    ? codec.EncodeStable(tx, ty)
                    : record.TargetGlyph);
            var orbit = entity != null && MiningMath.IsPlanet(entity.TemplateName)
                ? OrbitInfoDto.TryCreate(entity.State)
                : null;
            var kind = string.IsNullOrWhiteSpace(record.EntityKind)
                ? entity?.TemplateName ?? "unknown"
                : record.EntityKind;
            var name = ResolveName(record, entity);
            var visual = EntityIconRecipe.Describe(EntityTemplates.GetMapKind(kind), record.EntityId);

            var (totalMass, tiers, composition, compositionSource) =
                ResolveComposition(record, entity);
            var (systemEntityId, systemName) = ResolveSystem(record.EntityId, kind, name, entity, parentNames);

            discoveries.Add(new RadarDiscoveryDto
            {
                EntityId = record.EntityId.ToString(CultureInfo.InvariantCulture),
                Name = name,
                Kind = kind,
                Glyph = glyph,
                Distance = distance,
                BearingDeg = bearing,
                PrimaryColor = visual.PrimaryHex,
                AccentColor = visual.AccentHex,
                HasRings = visual.HasRings,
                DiscoveredAtUtc = record.DiscoveredAtUtc,
                LastScannedAtUtc = record.LastScannedAtUtc,
                TotalMass = totalMass,
                Tiers = tiers,
                Composition = composition,
                CompositionSource = compositionSource,
                SystemEntityId = systemEntityId,
                SystemName = systemName,
                Orbit = orbit,
            });
        }

        return Results.Ok(new RadarDiscoveriesDto
        {
            ObserverEntityId = observer.Id.ToString(CultureInfo.InvariantCulture),
            Total = total,
            Discoveries = discoveries,
        });
    }

    private static int ParseLimit(string? raw)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return DefaultLimit;
        return Math.Clamp(parsed, 1, MaxLimit);
    }

    private static int ParseOffset(string? raw)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return 0;
        return Math.Max(0, parsed);
    }

    private static string ResolveName(PlayerDiscoveredEntityRecord record, WorldEntityRecord? entity)
    {
        if (!string.IsNullOrWhiteSpace(record.DisplayName))
            return record.DisplayName;
        if (entity != null && !string.IsNullOrWhiteSpace(entity.DisplayName))
            return entity.DisplayName;
        return string.IsNullOrWhiteSpace(record.EntityKind) ? "unknown" : record.EntityKind;
    }

    private static (string? TotalMass, IReadOnlyList<int> Tiers,
        IReadOnlyList<RadarContactSubstanceDto> Composition, string Source)
        ResolveComposition(PlayerDiscoveredEntityRecord record, WorldEntityRecord? entity)
    {
        if (!record.CompositionRevealed)
            return (null, [], [], "unscanned");

        var snapshot = RadarCompositionSnapshotBuilder.ParseSnapshot(record.CompositionSnapshotJson);
        if (snapshot != null)
        {
            return (
                snapshot.TotalMass ?? "0",
                snapshot.Tiers ?? [],
                snapshot.Composition ?? [],
                "snapshot");
        }

        if (entity != null)
        {
            var (totalMass, composition, tiers) = RadarCompositionSnapshotBuilder.Build(entity);
            return (totalMass, tiers, composition, "currentFallback");
        }

        return ("0", [], [], "currentFallback");
    }

    private static (string? SystemEntityId, string? SystemName) ResolveSystem(
        long entityId,
        string kind,
        string name,
        WorldEntityRecord? entity,
        IReadOnlyDictionary<long, string> parentNames)
    {
        if (entity?.ParentEntityId is long parentId)
        {
            var parentName = parentNames.TryGetValue(parentId, out var raw)
                && !string.IsNullOrWhiteSpace(raw)
                ? raw
                : null;
            return (parentId.ToString(CultureInfo.InvariantCulture), parentName);
        }

        if (EntityTemplates.GetMapKind(kind) == EntityTemplates.MapKindStar)
            return (entityId.ToString(CultureInfo.InvariantCulture), name);

        return (null, null);
    }
}
