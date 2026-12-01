using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Радар: GET /api/scan. Координаты в ответ не попадают.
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
            GlyphCodec codec,
            RadarOptions options) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var status = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (status == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var (x, y, _, _, _) = status.Value;
            var (mode, until) = await antennaRepo.GetAsync(player.ShipEntityId);
            var turn = await turns.GetCurrentTurnAsync();
            var online = turn >= until;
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

            var contacts = box
                .Where(c => RadarSweep.Hears(x, y, c.X, c.Y, radius))
                .Select(c => new
                {
                    glyph = codec.Encode(c.X, c.Y),
                    kind = RadarSweep.ContactKind(x, y, c.X, c.Y, c.TemplateName),
                })
                .OrderBy(c => c.glyph, StringComparer.Ordinal)
                .Take(options.MaxContacts)
                .ToArray();

            return Results.Ok(new
            {
                listening = true,
                exposed = ScanListening.Exposes(mode),
                radius,
                contacts,
            });
        });

        return app;
    }
}
