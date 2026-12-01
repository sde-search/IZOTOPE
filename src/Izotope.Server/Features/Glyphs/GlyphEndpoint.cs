using System.Text.Json;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Glyphs;

/// <summary>
/// Глифы координат: GET /api/glyphs/self, POST /api/glyphs/course.
/// </summary>
public static class GlyphEndpoint
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IEndpointRouteBuilder MapGlyphEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/glyphs/self", async (
            HttpContext http, NavigationRepository navRepo, TurnStateRepository turnRepo, GlyphCodec codec) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var status = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (status == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var (x, y, targetX, targetY, _) = status.Value;
            var turn = await turnRepo.GetCurrentTurnAsync();
            return Results.Ok(new
            {
                glyph = codec.Encode(x, y),
                inTransit = targetX.HasValue,
                targetGlyph = targetX.HasValue ? codec.Encode(targetX.Value, targetY!.Value) : null,
                currentTurn = turn,
            });
        });

        app.MapPost("/api/glyphs/course", async (
            HttpContext http,
            GlyphCourseRequest req,
            NavigationRepository navRepo,
            GlyphCodec codec,
            GlyphIdempotencyMemory memory) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(idem))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            if (memory.TryGet(idem, out var status, out var body))
                return Results.Text(body, "application/json", statusCode: status);

            var statusRow = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (statusRow == null)
                return Remember(memory, idem, 404, new { error = "Корабль не найден" });

            var (x, y, targetX, targetY, _) = statusRow.Value;
            if (targetX.HasValue)
                return Remember(memory, idem, 409, new { error = "Корабль уже в пути, смена курса невозможна" });

            if (!codec.TryDecode(req.Glyph, out var goalX, out var goalY))
                return Remember(memory, idem, 400, new { error = "Глиф не читается" });

            if (goalX == x && goalY == y)
                return Remember(memory, idem, 400, new { error = "Цель совпадает с текущей позицией" });

            const long speed = 42;
            await navRepo.SetCourseAsync(player.ShipEntityId, goalX, goalY, speed);
            return Remember(memory, idem, 200, new { message = "Курс проложен", glyph = codec.Encode(goalX, goalY), speed });
        });

        return app;
    }

    private static IResult Remember(GlyphIdempotencyMemory memory, string key, int status, object payload)
    {
        var body = JsonSerializer.Serialize(payload, Json);
        memory.Remember(key, status, body);
        return Results.Text(body, "application/json", statusCode: status);
    }
}
