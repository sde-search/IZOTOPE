using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// API чертежей и установки модулей:
/// - GET  /api/blueprints         — каталог чертежей
/// - GET  /api/ship/blueprint     — дерево слотов корабля + ТТХ
/// - POST /api/blueprints/install — замена корневого чертежа корабля (full replacement)
/// </summary>
public static class BlueprintEndpoint
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IEndpointRouteBuilder MapBlueprintEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /api/blueprints — каталог всех чертежей
        app.MapGet("/api/blueprints", (LabBlueprintFileStore? lab) =>
        {
            var defs = BlueprintRegistry.Default.All
                .Select(def => (Def: def, Name: (string?)null, Source: "builtin",
                    Roles: (IReadOnlyList<string>)[]))
                .ToList();

            if (lab != null)
            {
                var rows = lab.List();
                foreach (var row in rows)
                {
                    var graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
                    if (graph == null || BlueprintGraphRules.Validate(graph, row.Category).Count > 0)
                        continue;
                    defs.Add((
                        BlueprintGraphRules.ToDefinition(row.BlueprintId, row.Category, graph),
                        row.DisplayName,
                        "lab",
                        graph.Roles));
                }
            }

            var catalog = defs.Select(item => new BlueprintCatalogResponse
            {
                BlueprintId = item.Def.BlueprintId,
                DisplayName = item.Name,
                Category = item.Def.Category,
                ResultTemplate = item.Def.ResultTemplate,
                Source = item.Source,
                Roles = item.Roles,
                Slots = item.Def.Slots.Select(s => new BlueprintSlotDto
                {
                    SlotId = s.SlotId,
                    Kind = s.Kind == SlotKind.Material ? "material" : "module",
                    Required = s.Required,
                    AcceptsCategory = s.AcceptsCategory,
                    AllowedLedgers = s.AllowedLedgers.Count > 0
                        ? s.AllowedLedgers.Select(l => l.Value).ToList()
                        : null,
                    MinMass = s.Kind == SlotKind.Material ? s.MinMass.ToString() : null,
                    MaxMass = s.Kind == SlotKind.Material ? s.MaxMass.ToString() : null,
                }).ToList(),
            }).ToList();

            return Results.Ok(catalog);
        });

        // GET /api/ship/blueprint — дерево слотов корабля + вычисленные ТТХ
        app.MapGet("/api/ship/blueprint", async (
            HttpContext http,
            WorldRepository worldRepo,
            ShipStatsProvider shipStats,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var record = await worldRepo.GetEntityWithSlotsAsync(player.ShipEntityId, ct);
            if (record == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var node = BlueprintSerializer.Deserialize(record.SlotsJson);
            if (node == null)
            {
                return Results.Ok(new
                {
                    blueprintId = "legacy",
                    stats = EntityComputedStatsDto.From(new EntityComputedStatsBuilder().Build()),
                });
            }

            var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
            var tree = BuildResponseTree(node, stats);
            return Results.Ok(tree);
        });

        // POST /api/blueprints/install — установка корневого чертежа.
        // В slots пишется только blueprintId: массы ячеек не материализуются,
        // пока сборка не делает переводы в TigerBeetle. Для lab-чертежей
        // источник — сначала файл конструкторов, затем БД.
        app.MapPost("/api/blueprints/install", async (
            HttpContext http,
            BlueprintInstallRequest req,
            WorldRepository worldRepo,
            PlayerEventRepository eventsRepo,
            CustomBlueprintRepository? labRepo,
            LabBlueprintFileStore? labFiles,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(idem))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var record = await worldRepo.GetEntityWithSlotsAsync(player.ShipEntityId, ct);
            if (record == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var registry = BlueprintRegistry.Default;
            var def = registry.Get(req.BlueprintId);
            SlotNode? computed = null;
            if (def == null && CustomBlueprintId.IsLabId(req.BlueprintId))
            {
                // Реестровый BlueprintValidator на lab-id не рассчитан: проверяем граф ячеек.
                foreach (var (graph, category) in await LoadLabGraphsAsync(req.BlueprintId, labRepo, labFiles, ct))
                {
                    if (BlueprintGraphRules.Validate(graph, category).Count > 0)
                        continue;
                    def = BlueprintGraphRules.ToDefinition(req.BlueprintId, category, graph);
                    computed = BlueprintGraphRules.ToSlotNode(graph, req.BlueprintId);
                    break;
                }
            }
            if (def == null)
                return Results.BadRequest(new { error = $"Неизвестный чертёж '{req.BlueprintId}'" });

            // Проверяем, что чертёж применим к кораблю
            if (def.Category != "Ship")
                return Results.BadRequest(new { error = $"Чертёж '{req.BlueprintId}' имеет категорию '{def.Category}', ожидается 'Ship'" });

            // Метаданные установки: объект помнит чертёж, но массы ячеек остаются предпросмотром.
            var metadata = new SlotNode { BlueprintId = req.BlueprintId };
            await worldRepo.UpdateSlotsAsync(player.ShipEntityId, BlueprintSerializer.Serialize(metadata), ct);

            var previewNode = computed ?? new SlotNode { BlueprintId = req.BlueprintId };
            var previewStats = EntityStatsCalculator.Default.Calculate(previewNode);

            var turn = await GetCurrentTurnSafeAsync(ct);
            await eventsRepo.AppendAsync(player.PlayerId, turn, "blueprint_install",
                $"Установлен корневой чертёж '{req.BlueprintId}' (массы ячеек не материализованы)");

            return Results.Ok(new
            {
                message = $"Корневой чертёж '{req.BlueprintId}' установлен",
                blueprintId = req.BlueprintId,
                applied = false,
                slots = SlotsOf(previewNode),
                totalMass = previewStats.TotalMass.ToString(),
                stats = EntityComputedStatsDto.From(previewStats),
                note = "Сборка и переводы в TigerBeetle ещё не реализованы; массы ячеек не материализуются",
            });
        });

        return app;
    }

    private static object SlotsOf(SlotNode node) => new
    {
        blueprintId = node.BlueprintId,
        materials = node.Materials.ToDictionary(
            pair => pair.Key,
            pair => new
            {
                ledgerId = pair.Value.LedgerId.Value,
                mass = pair.Value.Mass.ToString(),
            }),
    };

    private static async Task<IReadOnlyList<(BlueprintGraph Graph, string Category)>> LoadLabGraphsAsync(
        string blueprintId,
        CustomBlueprintRepository? repo,
        LabBlueprintFileStore? files,
        CancellationToken ct)
    {
        var graphs = new List<(BlueprintGraph Graph, string Category)>();

        // Файл первым: его пишут конструкторы на 5180, и он свежее копии в БД.
        if (files != null)
        {
            var row = files.Find(blueprintId);
            var graph = row == null ? null : CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (graph != null)
                graphs.Add((graph, row!.Category));
        }

        if (repo != null)
        {
            var row = await repo.FindAsync(blueprintId, ct);
            var graph = row == null ? null : CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (graph != null)
                graphs.Add((graph, row!.Category));
        }

        return graphs;
    }

    private static ShipBlueprintResponse BuildResponseTree(SlotNode node, EntityComputedStats stats)
    {
        var materials = node.Materials.Count > 0
            ? new Dictionary<string, MaterialSlotDto>(StringComparer.Ordinal)
            : (Dictionary<string, MaterialSlotDto>?)null;

        if (materials != null)
        {
            foreach (var (slotId, fill) in node.Materials)
                materials[slotId] = new MaterialSlotDto
                {
                    LedgerId = fill.LedgerId.Value,
                    Mass = fill.Mass.ToString(),
                };
        }

        var children = node.Children.Count > 0
            ? new Dictionary<string, ShipBlueprintResponse>(StringComparer.Ordinal)
            : (Dictionary<string, ShipBlueprintResponse>?)null;

        if (children != null)
        {
            foreach (var (slotId, child) in node.Children)
                children[slotId] = BuildResponseTree(child, stats);
        }

        return new ShipBlueprintResponse
        {
            BlueprintId = node.BlueprintId,
            Materials = materials,
            Children = children,
            Stats = EntityComputedStatsDto.From(stats),
        };
    }

    private static async Task<long> GetCurrentTurnSafeAsync(CancellationToken ct)
    {
        try { return 0; }
        catch { return 0; }
    }
}