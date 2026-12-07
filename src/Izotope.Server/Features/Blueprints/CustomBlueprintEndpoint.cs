using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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

        app.MapGet("/api/dev/blueprints", async (CustomBlueprintRepository? repo, CancellationToken ct) =>
        {
            if (repo == null)
                return Results.Json(new { error = "PostgreSQL не настроен" }, statusCode: StatusCodes.Status503ServiceUnavailable);

            var rows = await repo.ListAsync(ct);
            return Results.Ok(rows.Select(row => new
            {
                blueprintId = row.BlueprintId,
                name = row.DisplayName,
                category = row.Category,
                resultTemplate = row.ResultTemplate,
            }));
        });

        app.MapGet("/api/dev/blueprints/{id}", async (string id, CustomBlueprintRepository? repo, CancellationToken ct) =>
        {
            if (repo == null)
                return Results.Json(new { error = "PostgreSQL не настроен" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (!CustomBlueprintId.IsLabId(id))
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var row = await repo.FindAsync(id, ct);
            if (row == null)
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (graph == null)
                return Results.Json(new { error = "Чертёж в базе повреждён" }, statusCode: StatusCodes.Status500InternalServerError);

            return Results.Ok(ToPayload(row.BlueprintId, row.Category, graph));
        });

        app.MapPost("/api/dev/blueprints/preview", (
            LabBlueprintRequest req,
            HttpContext http) =>
        {
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = new BlueprintGraph
            {
                Name = string.IsNullOrWhiteSpace(req.Name) ? "Просмотр" : req.Name,
                Nodes = req.Nodes ?? [],
                Links = req.Links ?? [],
            };
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = BlueprintGraphRules.Validate(graph, category);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var profile = ProfileOf(graph);
            return Results.Ok(new { traits = profile.Traits, objectStats = profile.Stats });
        });

        app.MapPut("/api/dev/blueprints", async (
            LabBlueprintRequest req,
            HttpContext http,
            CustomBlueprintRepository? repo,
            CancellationToken ct) =>
        {
            if (repo == null)
                return Results.Json(new { error = "PostgreSQL не настроен" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var graph = new BlueprintGraph
            {
                Name = req.Name ?? "",
                Nodes = req.Nodes ?? [],
                Links = req.Links ?? [],
            };
            var category = string.IsNullOrWhiteSpace(req.Category) ? "Custom" : req.Category.Trim();
            var errors = BlueprintGraphRules.Validate(graph, category);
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
            await repo.UpsertAsync(stored, ct);
            return Results.Ok(ToPayload(id, category, graph));
        });

        app.MapDelete("/api/dev/blueprints/{id}", async (
            string id,
            HttpContext http,
            CustomBlueprintRepository? repo,
            CancellationToken ct) =>
        {
            if (repo == null)
                return Results.Json(new { error = "PostgreSQL не настроен" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!CustomBlueprintId.IsLabId(id))
                return Results.NotFound(new { error = "Лабораторный чертёж не найден" });

            var removed = await repo.DeleteAsync(id, ct);
            return removed
                ? Results.Ok(new { blueprintId = id, deleted = true })
                : Results.NotFound(new { error = "Лабораторный чертёж не найден" });
        });

        return app;
    }

    private static object ToPayload(string id, string category, BlueprintGraph graph)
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
            traits = profile.Traits,
            objectStats = profile.Stats,
        };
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
