using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Лаборатория чертежей разработчика:
/// GET/PUT/DELETE /api/dev/blueprints и список 58 веществ с их векторами.
/// </summary>
public static class CustomBlueprintEndpoint
{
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
                    name = SubstanceNames.CompoundName(id),
                    tier = SubstanceLedgers.GetTier(id),
                    density = t.Density,
                    conductivity = t.Conductivity,
                    thermalResistance = t.ThermalResistance,
                    shielding = t.Shielding,
                    energyOutput = t.EnergyOutput,
                    quantumFactor = t.QuantumFactor,
                    bioCompatibility = t.BioCompatibility,
                    decayPower = t.DecayPower,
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
            }));
        });

        app.MapGet("/api/dev/blueprints/{id}", (
            string id,
            LabBlueprintFileStore? files,
            PropertyFileStore? properties) =>
        {
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!CustomBlueprintId.IsLabId(id))
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var row = files.Find(id);
            if (row == null)
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (graph == null)
                return Results.Json(new { error = "Чертёж в базе повреждён" }, statusCode: StatusCodes.Status500InternalServerError);

            return Results.Ok(ToPayload(row.BlueprintId, row.Category, graph, properties));
        });

        app.MapPost("/api/dev/blueprints/preview", (
            LabBlueprintRequest req,
            HttpContext http,
            PropertyFileStore? properties) =>
        {
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = GraphOf(req, preview: true);
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = ErrorsOf(graph, category, properties);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var profile = ProfileOf(graph);
            return Results.Ok(new
            {
                traits = profile.Traits,
                objectStats = profile.Stats,
                properties = PropertyScores(graph, properties),
            });
        });

        app.MapPut("/api/dev/blueprints", async (
            LabBlueprintRequest req,
            HttpContext http,
            LabBlueprintFileStore? files,
            PropertyFileStore? properties,
            CancellationToken ct) =>
        {
            var repo = http.RequestServices.GetService<CustomBlueprintRepository>();
            if (files == null)
                return Results.Json(new { error = "Файл чертежей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = GraphOf(req, preview: false);
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = ErrorsOf(graph, category, properties);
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
            return Results.Ok(ToPayload(id, category, graph, properties));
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

    private static object ToPayload(string id, string category, BlueprintGraph graph, PropertyFileStore? store)
    {
        var profile = ProfileOf(graph);
        return new
        {
            blueprintId = id,
            name = graph.Name.Trim(),
            category,
            resultTemplate = BlueprintGraphRules.TemplateFor(category),
            nodes = graph.Nodes,
            links = graph.Links,
            properties = graph.Properties,
            traits = profile.Traits,
            objectStats = profile.Stats,
            propertyScores = PropertyScores(graph, store),
        };
    }

    private static BlueprintGraph GraphOf(LabBlueprintRequest req, bool preview) => new()
    {
        Name = preview && string.IsNullOrWhiteSpace(req.Name) ? "Просмотр" : req.Name ?? "",
        Nodes = req.Nodes ?? [],
        Links = req.Links ?? [],
        Properties = req.Properties ?? [],
    };

    private static List<string> ErrorsOf(BlueprintGraph graph, string category, PropertyFileStore? store)
    {
        var errors = BlueprintGraphRules.Validate(graph, category).ToList();
        var catalog = store?.Catalog()
            ?? PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);
        errors.AddRange(PropertyRules.ValidateUses(graph, graph.Properties, catalog));
        return errors;
    }

    private static IEnumerable<object> PropertyScores(BlueprintGraph graph, PropertyFileStore? store)
    {
        var catalog = store?.Catalog()
            ?? PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;
            if (property.IsDraft)
            {
                yield return new
                {
                    id = property.Id,
                    title = property.Title,
                    score = 0,
                    active = false,
                    pending = true,
                };
                continue;
            }

            var score = PropertyValue.Score(graph, property, use.Weights, MaterialTraitRegistry.Default);
            yield return new
            {
                id = property.Id,
                title = property.Title,
                score,
                active = score > 0,
                pending = false,
            };
        }
    }

    private static (object Traits, EntityComputedStatsDto Stats) ProfileOf(BlueprintGraph graph)
    {
        var sum = BlueprintGraphRules.SumTraits(graph, MaterialTraitRegistry.Default);
        return (new
        {
            slotCount = sum.SlotCount,
            linkCount = sum.LinkCount,
            density = sum.Density,
            conductivity = sum.Conductivity,
            thermalResistance = sum.ThermalResistance,
            shielding = sum.Shielding,
            energyOutput = sum.EnergyOutput,
            quantumFactor = sum.QuantumFactor,
            bioCompatibility = sum.BioCompatibility,
            decayPower = sum.DecayPower,
        }, EntityComputedStatsDto.From(BlueprintObjectStats.FromTraitSum(sum)));
    }
}
