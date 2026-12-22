using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Лаборатория чертежей разработчика: плоский список ячеек с массой.
/// GET/PUT/DELETE /api/dev/blueprints, превью с настоящими ТТХ и список 58 веществ.
/// </summary>
public static class CustomBlueprintEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapCustomBlueprintEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/blueprint-materials", () =>
        {
            var traits = MaterialTraitRegistry.Default;
            var rows = SubstanceLedgers.AllSubstances.Select(id =>
            {
                var t = traits.GetTraits(id);
                return new
                {
                    ledgerId = id.Value,
                    name = SubstanceNames.GetName(id),
                    tier = SubstanceLedgers.GetTier(id),
                    density = t.Density,
                    conductivity = t.Conductivity,
                    thermalResistance = t.ThermalResistance,
                    shielding = t.Shielding,
                    energyOutput = t.EnergyOutput,
                    quantumFactor = t.QuantumFactor,
                    bioCompatibility = t.BioCompatibility,
                    decayPower = t.DecayPower,
                    // Доли цели в этом веществе (промилле, 1000 = 100%). Нужны UI, чтобы
                    // считать покрытие свойства до ответа превью.
                    shares = SubstanceLedgers.AllSubstances
                        .Select(target => new
                        {
                            target = target.Value,
                            permille = SubstanceComposition.FeedSharePermille(id, target),
                        })
                        .Where(row => row.permille > 0)
                        .ToDictionary(row => row.target, row => row.permille),
                };
            });
            return Results.Ok(rows);
        });

        app.MapGet("/api/dev/blueprints", (LabBlueprintFileStore? files) =>
        {
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

            var rows = files.List();
            return Results.Ok(rows.Select(row => new
            {
                blueprintId = row.BlueprintId,
                name = row.DisplayName,
                category = row.Category,
                resultTemplate = row.ResultTemplate,
                roles = RolesOf(row),
            }));
        });

        app.MapGet("/api/dev/blueprints/{id}", (
            string id,
            LabBlueprintFileStore? files,
            PropertyFileStore? properties,
            PropertyMechanics? mechanics) =>
        {
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!CustomBlueprintId.IsLabId(id))
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var row = files.Find(id);
            if (row == null)
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var graph = TryDeserialize(row.DisplayName, row.GraphJson);
            if (graph == null)
                return Results.BadRequest(new { error = "Чертёж в базе повреждён" });

            var errors = ErrorsOf(graph, row.Category, properties, mechanics);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            return Results.Ok(CustomBlueprintPayload.ToPayload(row.BlueprintId, row.Category, graph, properties, mechanics));
        });

        app.MapGet("/api/dev/blueprints/{id}/samples", (
            string id,
            int? count,
            ulong? seed,
            LabBlueprintFileStore? files) =>
        {
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            var row = files.Find(id);
            if (row == null)
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });
            var graph = TryDeserialize(row.DisplayName, row.GraphJson);
            if (graph == null)
                return Results.BadRequest(new { error = "Чертёж повреждён" });

            var take = Math.Clamp(count ?? 3, 1, 10);
            var baseSeed = seed ?? 0;
            var samples = new List<object>();
            for (var index = 0; index < take; index++)
            {
                var cells = graph.Nodes.OrderBy(node => node.Id).Select(node =>
                {
                    var mass = node.Mass > UInt128.Zero || node.RandomMass == null
                        ? node.Mass
                        : Randomizer.Roll(
                            node.RandomMass,
                            RandomSeed.FromText(id, baseSeed, (ulong)index, (ulong)node.Id));
                    var ledgerId = BlueprintGraphRules.ResolveLedgerId(
                        node,
                        RandomSeed.FromText(id, baseSeed, (ulong)index, (ulong)node.Id, 1UL));
                    return (node, ledgerId, mass);
                }).ToList();
                var byLedger = cells
                    .GroupBy(cell => cell.ledgerId)
                    .OrderBy(group => group.Key)
                    .Select(group => new
                    {
                        ledgerId = group.Key,
                        name = SubstanceNames.GetName(new LedgerId(group.Key)),
                        mass = group.Aggregate(UInt128.Zero, (sum, cell) => sum + cell.mass).ToString(),
                    });
                samples.Add(new
                {
                    index,
                    totalMass = cells.Aggregate(UInt128.Zero, (sum, cell) => sum + cell.mass).ToString(),
                    cells = cells.Select(cell => new
                    {
                        id = cell.node.Id,
                        label = cell.node.Label,
                        ledgerId = cell.ledgerId,
                        name = SubstanceNames.GetName(new LedgerId(cell.ledgerId)),
                        tier = SubstanceLedgers.GetTier(new LedgerId(cell.ledgerId)),
                        mass = cell.mass.ToString(),
                    }),
                    byLedger,
                });
            }

            return Results.Ok(new
            {
                blueprintId = id,
                count = take,
                seed = baseSeed,
                samples,
            });
        });

        app.MapPost("/api/dev/blueprints/preview", (
            LabBlueprintRequest req,
            HttpContext http,
            PropertyFileStore? properties,
            PropertyMechanics? mechanics) =>
        {
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = GraphOf(req, preview: true);
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = ErrorsOf(graph, category, properties, mechanics);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            return Results.Ok(CustomBlueprintPayload.ToPayload(req.BlueprintId ?? "", category, graph, properties, mechanics));
        });

        app.MapPut("/api/dev/blueprints", async (
            LabBlueprintRequest req,
            HttpContext http,
            LabBlueprintFileStore? files,
            PropertyFileStore? properties,
            PropertyMechanics? mechanics,
            CancellationToken ct) =>
        {
            var repo = http.RequestServices.GetService<CustomBlueprintRepository>();
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = GraphOf(req, preview: false);
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = ErrorsOf(graph, category, properties, mechanics);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var id = CustomBlueprintId.IsLabId(req.BlueprintId)
                ? req.BlueprintId!
                : CustomBlueprintId.FromName(graph.Name);
            if (BlueprintRegistry.Default.Get(id) != null)
                return Results.BadRequest(new { error = "Этот идентификатор занят встроенным чертежом" });

            var stored = new StoredCustomBlueprint
            {
                BlueprintId = id,
                DisplayName = graph.Name.Trim(),
                Category = category,
                ResultTemplate = BlueprintGraphRules.TemplateFor(category),
                GraphJson = CustomBlueprintJson.Serialize(graph),
            };
            files.Upsert(stored);
            if (repo != null)
                await repo.UpsertAsync(stored, ct);
            return Results.Ok(CustomBlueprintPayload.ToPayload(id, category, graph, properties, mechanics));
        });

        app.MapDelete("/api/dev/blueprints/{id}", async (
            string id,
            HttpContext http,
            LabBlueprintFileStore? files,
            CancellationToken ct) =>
        {
            var repo = http.RequestServices.GetService<CustomBlueprintRepository>();
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!CustomBlueprintId.IsLabId(id))
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var removed = files.Delete(id);
            if (repo != null)
                await repo.DeleteAsync(id, ct);
            return removed
                ? Results.Ok(new { blueprintId = id, deleted = true })
                : Results.NotFound(new { error = "Лабораторный чертёж не найден" });
        });

        return app;
    }

    private static BlueprintGraph? TryDeserialize(string displayName, string graphJson)
    {
        try
        {
            return CustomBlueprintJson.Deserialize(displayName, graphJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static BlueprintGraph GraphOf(LabBlueprintRequest req, bool preview) => new()
    {
        Name = preview && string.IsNullOrWhiteSpace(req.Name) ? "Просмотр" : req.Name ?? "",
        Nodes = req.Nodes ?? [],
        Properties = req.Properties ?? [],
        Roles = req.Roles ?? [],
    };

    private static IReadOnlyList<string> RolesOf(StoredCustomBlueprint row)
    {
        try
        {
            return CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson)?.Roles ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static List<string> ErrorsOf(
        BlueprintGraph graph,
        string category,
        PropertyFileStore? store,
        PropertyMechanics? mechanics)
    {
        var errors = BlueprintGraphRules.Validate(graph, category).ToList();
        var catalog = store?.Catalog()
            ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        errors.AddRange(PropertyRules.ValidateUses(graph, graph.Properties, catalog));

        var attached = new List<GameProperty>();
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;
            attached.Add(property);
            var mechanic = mechanics?.Find(property.Reader);
            errors.AddRange(PropertyRules.ValidateParameters(property.Parameters, mechanic?.Parameters));
            errors.AddRange(mechanic?.ValidateParameters(property.Parameters) ?? []);
        }

        errors.AddRange(PropertyRules.ValidateChannelParameters(
            attached,
            key => mechanics?.Find(key)?.Parameters));

        if (attached.Count > 0)
        {
            var materials = new Dictionary<LedgerId, UInt128>();
            foreach (var node in graph.Nodes)
            {
                var mass = CellMassForValidation(node);
                if (mass == UInt128.Zero)
                    continue;
                var ledger = new LedgerId(node.LedgerId);
                materials[ledger] = materials.GetValueOrDefault(ledger, UInt128.Zero) + mass;
            }

            var hull = EntityStatsCalculator.Default
                .Calculate(BlueprintGraphRules.ToSlotNode(graph, "bp_preview"))
                .TankCapacity;
            var seed = (ulong)RandomSeed.FromText(graph.Name);
            var directErrors = FuelCapacityRules.Validate(materials, attached, hull, seed);
            errors.AddRange(directErrors);

            // Стартовый корабль в Genesis масштабируется на playerShip.mass, а capacity
            // бака из свойства остаётся абсолютной. Превью обязано ловить этот случай.
            if (directErrors.Count == 0 && IsPlayerStart(graph, category))
            {
                var targetMass = PlayerShipMass();
                var totalMass = materials.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value);
                if (targetMass > UInt128.Zero && totalMass > UInt128.Zero && targetMass != totalMass)
                {
                    var scaled = materials.ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value * targetMass / totalMass);
                    errors.AddRange(FuelCapacityRules.Validate(scaled, attached, hull, seed));
                }
            }
        }

        return errors;
    }

    private static bool IsPlayerStart(BlueprintGraph graph, string category) =>
        string.Equals(category, "Ship", StringComparison.OrdinalIgnoreCase)
        && graph.Roles.Any(role => string.Equals(role, "player_start", StringComparison.Ordinal));

    private static UInt128 PlayerShipMass()
    {
        foreach (var path in GenesisConfigCandidates())
        {
            try
            {
                if (!File.Exists(path))
                    continue;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("playerShip", out var ship)
                    && ship.TryGetProperty("mass", out var mass)
                    && UInt128.TryParse(mass.GetString(), out var value)
                    && value > UInt128.Zero)
                    return value;
            }
            catch (Exception)
            {
                // Битый/недоступный конфиг не должен ломать превью.
            }
        }

        return UInt128.Zero;
    }

    private static IEnumerable<string> GenesisConfigCandidates()
    {
        var env = Environment.GetEnvironmentVariable("IZOTOPE_GENESIS_CONFIG");
        if (!string.IsNullOrWhiteSpace(env))
            yield return env;
        yield return Path.Combine(Directory.GetCurrentDirectory(), "src", "Izotope.Genesis", "Data", "genesis_config.json");
        yield return Path.Combine(Directory.GetCurrentDirectory(), "..", "Izotope.Genesis", "Data", "genesis_config.json");
        yield return Path.Combine(AppContext.BaseDirectory, "..", "Izotope.Genesis", "Data", "genesis_config.json");
    }

    private static UInt128 CellMassForValidation(BlueprintGraphNode node)
    {
        if (node.Mass > UInt128.Zero || node.RandomMass == null)
            return node.Mass;

        return node.RandomMass.Rule == "range"
            ? node.RandomMass.Max
            : node.RandomMass.Values
                .Select(value => value.Value)
                .DefaultIfEmpty(UInt128.Zero)
                .Max();
    }

}
