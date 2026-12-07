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
        app.MapGet("/api/blueprints", async (CustomBlueprintRepository? lab, CancellationToken ct) =>
        {
            var defs = BlueprintRegistry.Default.All
                .Select(def => (Def: def, Name: (string?)null, Source: "builtin"))
                .ToList();

            if (lab != null)
            {
                var rows = await lab.ListAsync(ct);
                foreach (var row in rows)
                {
                    var graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
                    if (graph == null || BlueprintGraphRules.Validate(graph, row.Category).Count > 0)
                        continue;
                    defs.Add((
                        BlueprintGraphRules.ToDefinition(row.BlueprintId, row.Category, graph),
                        row.DisplayName,
                        "lab"));
                }
            }

            var catalog = defs.Select(item => new BlueprintCatalogResponse
            {
                BlueprintId = item.Def.BlueprintId,
                DisplayName = item.Name,
                Category = item.Def.Category,
                ResultTemplate = item.Def.ResultTemplate,
                Source = item.Source,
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

            var stats = EntityStatsCalculator.Default.Calculate(node);
            var tree = BuildResponseTree(node, stats);
            return Results.Ok(tree);
        });

        // POST /api/blueprints/install — установка чертежа (пока поддерживается
        // только полная замена корня через blueprintId; слот-уровень — в разработке)
        app.MapPost("/api/blueprints/install", async (
            HttpContext http,
            BlueprintInstallRequest req,
            WorldRepository worldRepo,
            PlayerEventRepository eventsRepo,
            ShipStatsProvider shipStats,
            CustomBlueprintRepository? lab,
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
            if (def == null && lab != null && CustomBlueprintId.IsLabId(req.BlueprintId))
            {
                var row = await lab.FindAsync(req.BlueprintId, ct);
                var graph = row == null ? null : CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
                if (row != null && graph != null && BlueprintGraphRules.Validate(graph, row.Category).Count == 0)
                    def = BlueprintGraphRules.ToDefinition(row.BlueprintId, row.Category, graph);
            }
            if (def == null)
                return Results.BadRequest(new { error = $"Неизвестный чертёж '{req.BlueprintId}'" });

            // Проверяем, что чертёж применим к кораблю
            if (def.Category != "Ship")
                return Results.BadRequest(new { error = $"Чертёж '{req.BlueprintId}' имеет категорию '{def.Category}', ожидается 'Ship'" });

            // Создаём пустой SlotNode для проверки и сохранения
            var emptyNode = new SlotNode { BlueprintId = req.BlueprintId };
            var validation = BlueprintValidator.Validate(emptyNode, registry);
            // Разрешаем только корабельные чертежи; слоты заполняются отдельно через модули
            // Пока сохраняем пустой скелет (слоты будут заполняться через последующие имплементации)
            var slotsJson = BlueprintSerializer.Serialize(emptyNode);
            await worldRepo.UpdateSlotsAsync(player.ShipEntityId, slotsJson, ct);

            var turn = await GetCurrentTurnSafeAsync(ct);
            await eventsRepo.AppendAsync(player.PlayerId, turn, "blueprint_install",
                $"Установлен корневой чертёж '{req.BlueprintId}'");

            var freshStats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);

            return Results.Ok(new
            {
                message = $"Корневой чертёж '{req.BlueprintId}' установлен",
                blueprintId = req.BlueprintId,
                stats = EntityComputedStatsDto.From(freshStats),
                note = "Заполнение слотов модулей пока через прямой апдейт БД; API слот-уровня — в разработке",
            });
        });

        return app;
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