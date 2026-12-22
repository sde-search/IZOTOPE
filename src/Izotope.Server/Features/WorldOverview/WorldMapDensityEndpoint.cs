using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.World;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Тепловой слой плотности ресурсов для технической карты (только админ):
/// GET /api/world/map/density?ledgerId=0 (все ресурсы), 1..8 (прекурсоры), 301..314 (конгломераты Яруса 3).
/// </summary>
public static class WorldMapDensityEndpoint
{
    private const long CellSize = 125_000;

    public static IEndpointRouteBuilder MapWorldMapDensity(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/world/map/density", HandleAsync);
        return app;
    }

    /// <summary>Обработчик GET /api/world/map/density: админ-авторизация, затем слой плотности.</summary>
    public static async Task<IResult> HandleAsync(HttpContext http, IServiceProvider services)
    {
        var denied = MapAccessGuard.Authorize(http);
        if (denied != null)
            return denied;

        var repo = services.GetService<WorldRepository>();
        if (repo == null)
            return Results.Ok(new { cellSize = CellSize, cells = Array.Empty<object>(), hotspots = Array.Empty<object>() });

        var ledgerStr = http.Request.Query["ledgerId"].FirstOrDefault() ?? "0";
        if (!uint.TryParse(ledgerStr, out var ledgerId))
            ledgerId = 0;

        var metaRepo = services.GetService<WorldMetadataRepository>();
        var metaJson = metaRepo != null ? await metaRepo.GetAsync("genesis_config", http.RequestAborted) : null;
        var cfg = LoadConfig(metaJson);
        var hotspots = SpiralHotspotBuilder.Build(
            cfg.Seed, cfg.Radius, cfg.CoreRadius, cfg.ArmCount, cfg.ArmTwist, cfg.HotspotCount);
        var profile = new RegionalCompositionProfile(cfg.Seed, cfg.Radius, cfg.ProvinceScale, hotspots);

        // Предвычисляем долю выбранного прекурсора в каждом конгломерате Яруса 3 (если запрошен 1..8)
        var precWeightByTier3 = new Dictionary<uint, (UInt128 Num, UInt128 Den)>();
        if (ledgerId is >= 1 and <= 8)
        {
            var precLedger = new LedgerId(ledgerId);
            foreach (var c3 in SubstanceLedgers.Tier3)
            {
                var (batch, precs) = RecipeRegistry.GetExactBatch(c3);
                if (precs.TryGetValue(precLedger, out var qty) && qty > UInt128.Zero)
                    precWeightByTier3[c3.Value] = (qty, batch);
            }
        }

        var points = await repo.GetAllMapPointsAsync(http.RequestAborted);
        var grid = new Dictionary<(long Gx, long Gy), UInt128>();
        UInt128 totalMass = UInt128.Zero;
        UInt128 maxCell = UInt128.Zero;

        foreach (var p in points)
        {
            var tpl = EntityTemplates.FromMapKind(p.Kind);
            if (tpl == null || !EntityTemplates.HasCapability(tpl, EntityCapabilities.IsExtractable))
                continue;

            var entityMass = cfg.Masses.GetValueOrDefault(tpl, UInt128.Zero);
            if (entityMass == UInt128.Zero) continue;

            UInt128 contrib = UInt128.Zero;
            if (ledgerId == 0)
            {
                contrib = entityMass;
            }
            else
            {
                var shares = profile.GetComposition(tpl, p.X, p.Y);
                foreach (var (sub, w) in shares)
                {
                    var subMass = (entityMass * w) / 1_000;
                    if (ledgerId >= 301)
                    {
                        if (sub.Value == ledgerId)
                            contrib += subMass;
                    }
                    else if (precWeightByTier3.TryGetValue(sub.Value, out var ratio))
                    {
                        contrib += (subMass * ratio.Num) / ratio.Den;
                    }
                }
            }

            if (contrib == UInt128.Zero) continue;

            var gx = (long)Math.Floor((double)p.X / CellSize);
            var gy = (long)Math.Floor((double)p.Y / CellSize);
            var key = (gx, gy);
            var next = grid.GetValueOrDefault(key, UInt128.Zero) + contrib;
            grid[key] = next;
            totalMass += contrib;
            if (next > maxCell) maxCell = next;
        }

        var cells = new List<long[]>(grid.Count);
        foreach (var ((gx, gy), mass) in grid)
        {
            var intensity = maxCell > UInt128.Zero
                ? (long)((mass * 1_000) / maxCell)
                : 0L;
            if (intensity > 0)
                cells.Add([gx, gy, intensity]);
        }

        var spotDtos = hotspots.Select(h => new long[] { h.X, h.Y, h.Radius, h.Kind }).ToArray();
        var label = ledgerId == 0
            ? "Все ресурсы (общая масса)"
            : $"{SubstanceNames.GetName(new LedgerId(ledgerId))} ({ledgerId})";

        return Results.Ok(new
        {
            ledgerId,
            label,
            cellSize = CellSize,
            totalMass = totalMass.ToString(),
            maxCellMass = maxCell.ToString(),
            cells,
            hotspots = spotDtos,
        });
}

private sealed record DensityConfig(
    int Seed,
    long Radius,
    long CoreRadius,
    int ArmCount,
    double ArmTwist,
    int HotspotCount,
    long ProvinceScale,
    Dictionary<string, UInt128> Masses);

private static DensityConfig LoadConfig(string? dbConfigJson)
{
    var masses = new Dictionary<string, UInt128>(StringComparer.Ordinal)
    {
        [EntityTemplates.Star] = UInt128.Parse("2000000000000000000"),
        [EntityTemplates.RockyPlanet] = UInt128.Parse("170000000000000000"),
        [EntityTemplates.GasPlanet] = UInt128.Parse("350000000000000000"),
    };
    var seed = 42;
    long radius = 5_000_000, coreRadius = 800_000, provinceScale = 450_000;
    var armCount = 4;
    var armTwist = 3.0;
    var hotspotCount = 20;

    string? jsonSource = dbConfigJson;
    if (string.IsNullOrWhiteSpace(jsonSource))
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(path))
            {
                jsonSource = File.ReadAllText(path);
                break;
            }
            dir = dir.Parent;
        }
    }

    if (!string.IsNullOrWhiteSpace(jsonSource))
    {
        using var doc = JsonDocument.Parse(jsonSource);
        var root = doc.RootElement;
        if (root.TryGetProperty("seed", out var s)) seed = s.GetInt32();
        if (root.TryGetProperty("spiralGalaxy", out var sg))
        {
            if (sg.TryGetProperty("radius", out var v)) radius = v.GetInt64();
            if (sg.TryGetProperty("coreRadius", out v)) coreRadius = v.GetInt64();
            if (sg.TryGetProperty("armCount", out v)) armCount = v.GetInt32();
            if (sg.TryGetProperty("armTwist", out v)) armTwist = v.GetDouble();
            if (sg.TryGetProperty("hotspotCount", out v)) hotspotCount = v.GetInt32();
            if (sg.TryGetProperty("provinceNoiseScale", out v)) provinceScale = v.GetInt64();
        }
        if (root.TryGetProperty("entityMasses", out var em))
        {
            foreach (var prop in em.EnumerateObject())
                if (prop.Value.GetString() is { } txt) masses[prop.Name] = UInt128.Parse(txt);
        }
        // Канонический источник масс тел — spawn[].mass (issue #99), поверх legacy entityMasses.
        if (root.TryGetProperty("spawn", out var spawn) && spawn.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in spawn.EnumerateArray())
            {
                if (!entry.TryGetProperty("placement", out var placement)
                    || placement.ValueKind != JsonValueKind.String
                    || !entry.TryGetProperty("mass", out var massEl)
                    || massEl.ValueKind != JsonValueKind.String
                    || massEl.GetString() is not { } massText
                    || !UInt128.TryParse(massText, out var mass)
                    || mass == UInt128.Zero)
                    continue;
                var place = placement.GetString();
                if (string.Equals(place, "star", StringComparison.Ordinal))
                    masses[EntityTemplates.Star] = mass;
                else if (string.Equals(place, "planet", StringComparison.Ordinal))
                {
                    masses[EntityTemplates.Planet] = mass;
                    masses[EntityTemplates.RockyPlanet] = mass;
                    masses[EntityTemplates.GasPlanet] = mass;
                }
            }
        }
    }

    return new DensityConfig(seed, radius, coreRadius, armCount, armTwist, hotspotCount, provinceScale, masses);
    }
}
