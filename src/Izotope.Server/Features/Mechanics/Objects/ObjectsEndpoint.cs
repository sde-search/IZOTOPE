using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Objects;

/// <summary>Список своих объектов для панели карты и страницы ИИ: GET /api/mechanics/objects.</summary>
public static class ObjectsEndpoint
{
    public static IEndpointRouteBuilder MapObjectsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/objects", async (
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            MechanicRegistry? mechanics,
            GlyphCodec codec,
            NavigationRepository? navigation = null,
            CancellationToken ct = default) =>
        {
            if (!TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (!HasRequiredServices(world, properties))
                return ServicesUnavailable();

            var entities = await world!.GetOwnedEntitiesAsync(
                player.PlayerId, player.ShipEntityId, ct);
            var modes = navigation != null
                ? await navigation.GetCourseModesAsync(entities.Select(entity => entity.Id).ToArray(), ct)
                : new Dictionary<long, string>();
            var entitiesList = entities.ToList();
            var mountedByParent = await world.GetMountedModulesByParentsAsync(
                entitiesList.Select(entity => entity.Id).ToArray(), ct);
            var parentIds = entitiesList
                .Where(entity => entity.ParentEntityId.HasValue)
                .Select(entity => entity.ParentEntityId!.Value)
                .Distinct()
                .ToArray();
            var parentNames = parentIds.Length > 0
                ? await world.GetDisplayNamesByIdsAsync(parentIds, ct)
                : new Dictionary<long, string>();
            var planetStatuses = await new PlanetStatusService().ResolveBatchAsync(world, entitiesList, ct);
            var objects = Describe(
                entitiesList, player.PlayerId, player.ShipEntityId, properties!.Catalog(), codec,
                mechanics, modes, mountedByParent, parentNames, planetStatuses);
            return Results.Ok(new { objects });
        });

        return app;
    }

    public static bool TryGetPlayer(
        HttpContext http,
        [NotNullWhen(true)] out AuthenticatedPlayer? player)
    {
        if (http.Items["Player"] is AuthenticatedPlayer found)
        {
            player = found;
            return true;
        }

        player = null;
        return false;
    }

    public static bool HasRequiredServices(
        WorldRepository? world,
        PropertyFileStore? properties) =>
        world != null && properties != null;

    public static IResult ServicesUnavailable() =>
        Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

    public static IReadOnlyList<OwnedObjectDto> Describe(
        IEnumerable<WorldEntityRecord> entities,
        long playerId,
        long shipId,
        IReadOnlyDictionary<string, GameProperty> catalog,
        GlyphCodec codec,
        MechanicRegistry? registry = null,
        IReadOnlyDictionary<long, string>? courseModes = null,
        IReadOnlyDictionary<long, IReadOnlyList<WorldEntityRecord>>? mountedByParent = null,
        IReadOnlyDictionary<long, string>? parentNames = null,
        IReadOnlyDictionary<long, PlanetStatusInfo>? planetStatuses = null)
    {
        ArgumentNullException.ThrowIfNull(codec);
        var entitiesList = entities.ToList();
        var knownNames = new Dictionary<long, string>();
        foreach (var entity in entitiesList)
            knownNames[entity.Id] = DisplayNameOf(entity);
        if (parentNames != null)
        {
            foreach (var (id, name) in parentNames)
                if (!string.IsNullOrWhiteSpace(name))
                    knownNames[id] = name;
        }

        var result = new List<OwnedObjectDto>();
        foreach (var entity in entitiesList)
        {
            if (entity.Id != shipId && entity.ControllerPlayerId != playerId)
                continue;
            var mechanics = MechanicsOf(entity, catalog).ToList();
            var attached = OwnedEntityRules.Attached(entity, catalog);
            var mountedRecords = mountedByParent != null
                && mountedByParent.TryGetValue(entity.Id, out var mountedList)
                ? mountedList
                : [];
            var mounted = mountedRecords.Select(module =>
            {
                var moduleMechanics = MechanicsOf(module, catalog);
                return new MountedModuleDto
                {
                    Id = module.Id.ToString(CultureInfo.InvariantCulture),
                    Name = DisplayNameOf(module),
                    BlueprintId = module.BlueprintId,
                    Mass = SumMass(module).ToString(CultureInfo.InvariantCulture),
                    Mechanics = moduleMechanics,
                };
            }).ToList();
            if (mounted.Any(module => module.Mechanics.Contains("scan", StringComparer.Ordinal))
                && !mechanics.Contains("scan", StringComparer.Ordinal))
                mechanics.Add("scan");
            if (mounted.Any(module => module.Mechanics.Contains("disintegration", StringComparer.Ordinal))
                && !mechanics.Contains("disintegration", StringComparer.Ordinal))
                mechanics.Add("disintegration");
            var parentId = entity.ParentEntityId;
            var parentName = parentId.HasValue && knownNames.TryGetValue(parentId.Value, out var foundName)
                ? foundName
                : null;
            var mode = courseModes != null && courseModes.TryGetValue(entity.Id, out var found)
                ? found
                : "idle";
            if (string.IsNullOrWhiteSpace(mode))
                mode = "idle";
            var planetInfo = planetStatuses != null && planetStatuses.TryGetValue(entity.Id, out var foundPlanet)
                ? foundPlanet
                : PlanetStatusInfo.Space;
            result.Add(new OwnedObjectDto
            {
                Id = entity.Id.ToString(CultureInfo.InvariantCulture),
                Name = string.IsNullOrWhiteSpace(entity.DisplayName)
                    ? entity.TemplateName
                    : entity.DisplayName,
                DisplayName = entity.DisplayName,
                TemplateName = entity.TemplateName,
                BlueprintId = entity.BlueprintId,
                Glyph = codec.EncodeStable(entity.X, entity.Y),
                ParentEntityId = parentId?.ToString(CultureInfo.InvariantCulture),
                ParentName = parentName,
                MountedModules = mounted,
                IsShip = entity.Id == shipId,
                HasAi = mechanics.Contains("ai", StringComparer.Ordinal),
                HasMining = mechanics.Any(key =>
                    key.StartsWith("mining.", StringComparison.Ordinal)),
                HasCargo = mechanics.Contains("cargo", StringComparer.Ordinal),
                HasSpeed = OwnedEntityRules.HasSpeedProperty(attached, registry),
                InTransit = !string.Equals(mode, "idle", StringComparison.OrdinalIgnoreCase),
                CourseMode = mode,
                PlanetStatus = planetInfo.Status,
                PlanetId = planetInfo.PlanetId?.ToString(CultureInfo.InvariantCulture),
                PlanetName = string.IsNullOrWhiteSpace(planetInfo.PlanetName) ? null : planetInfo.PlanetName,
                Mechanics = mechanics,
            });
        }

        return result;
    }

    private static string DisplayNameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.Id.ToString(CultureInfo.InvariantCulture)
            : entity.DisplayName.Trim();

    private static UInt128 SumMass(WorldEntityRecord entity)
    {
        var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
        if (node == null)
            return UInt128.Zero;
        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        var total = UInt128.Zero;
        foreach (var mass in materials.Values)
            total += mass;
        return total;
    }

    public static IReadOnlyList<string> MechanicsOf(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in entity.Properties)
        {
            if (!catalog.TryGetValue(id, out var property))
                continue;
            var key = PropertyRules.NormalizeKey(property.Reader);
            if (key.Length > 0 && seen.Add(key))
                keys.Add(key);
        }

        return keys;
    }
}
