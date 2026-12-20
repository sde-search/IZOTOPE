using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Радар: GET /api/scan. Координаты в ответ не попадают.
/// Все просканированные точки фиксируются в глобальной explored_sectors и получают стабильные глифы.
/// </summary>
public static class ScanEndpoint
{
    public static IEndpointRouteBuilder MapScanEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/scan", async (
            HttpContext http,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turns,
            RadarContactQuery query,
            ExploredSectorRepository exploredRepo,
            PlayerEventRepository eventsRepo,
            GlyphCodec codec,
            RadarOptions options) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var status = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (status == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var (x, y, _, _, _) = status.Value;
            var (mode, untilTurn, untilUtc) = await antennaRepo.GetWithUtcAsync(player.ShipEntityId);
            var turn = await turns.GetCurrentTurnAsync();
            var online = AntennaTiming.IsOnline(untilTurn, untilUtc, turn, DateTimeOffset.UtcNow);
            var listening = ScanListening.Hears(mode, online);
            var radius = options.PassiveRadius;

            if (!listening)
            {
                return Results.Ok(new
                {
                    listening = false,
                    exposed = ScanListening.Exposes(mode),
                    radius,
                    contacts = Array.Empty<object>(),
                });
            }

            var box = await query.FindInBoxAsync(
                x, y, radius, player.ShipEntityId, options.CandidateCap);

            var heard = box
                .Where(c => RadarSweep.Hears(x, y, c.X, c.Y, radius))
                .ToList();

            var coordsToMark = heard.Select(c => (c.X, c.Y)).ToList();
            var newlyExplored = await exploredRepo.MarkManyExploredAsync(coordsToMark, player.PlayerId, turn);

            var contacts = heard
                .Select(c => new
                {
                    glyph = codec.EncodeStable(c.X, c.Y),
                    explored = true,
                    kind = RadarSweep.ContactKind(x, y, c.X, c.Y, c.TemplateName),
                })
                .OrderBy(c => c.glyph, StringComparer.Ordinal)
                .Take(options.MaxContacts)
                .ToArray();

            var identified = contacts.Where(c => c.kind != "unknown").Select(c => c.kind).ToArray();
            var detail = identified.Length > 0 ? $", опознано: {string.Join(", ", identified)}" : "";
            await eventsRepo.AppendAsync(
                player.PlayerId,
                turn,
                "scan",
                $"Скан (режим {mode}, радиус {radius}): найдено {contacts.Length} конт., новых исследованных: {newlyExplored}{detail}");

            return Results.Ok(new
            {
                listening = true,
                exposed = ScanListening.Exposes(mode),
                radius,
                newlyExplored,
                contacts,
            });
        });

        return app;
    }
}
