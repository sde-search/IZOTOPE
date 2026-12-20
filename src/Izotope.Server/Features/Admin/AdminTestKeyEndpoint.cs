using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Admin;

/// <summary>POST /api/admin/test-keys — новый тестовый игрок только в izotope_test.</summary>
public static class AdminTestKeyEndpoint
{
    [EndpointMapIgnore]
    public static IEndpointRouteBuilder MapAdminTestKeyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/test-keys", async (HttpContext http, CancellationToken ct) =>
        {
            var denied = AdminKeyGuard.Authorize(http.Request);
            if (denied != null) return denied;
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key." });

            var service = AdminTestKeyService.TryCreate();
            if (service is null)
            {
                return Results.Json(
                    new
                    {
                        error = "Нет строки подключения к test-БД (IZOTOPE_TEST_CONNECTION_STRING, /etc/izotope/test.env или /opt/izotope/test/test-db.env).",
                    },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            try
            {
                var (created, error) = await service.CreateAsync(ct);
                if (error != null)
                    return Results.BadRequest(new { error });
                return Results.Ok(created);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Results.Json(
                    new { error = "Не удалось обратиться к test-БД: " + ex.Message },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });
        return app;
    }
}
