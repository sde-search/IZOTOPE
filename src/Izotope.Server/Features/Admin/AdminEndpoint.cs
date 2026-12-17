using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Izotope.Core.Simulation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// API страницы администрирования: статус test/prod, настройки мира, stop/start/restart
/// сервисов и пересборка мира. Мутации требуют X-Admin-Key и Idempotency-Key.
/// </summary>
public static class AdminEndpoint
{
    private const string AdminKeyEnv = "IZOTOPE_ADMIN_KEY";

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var control = new AdminControlService();
        var logs = new AdminLogsService();

        app.MapGet("/api/admin/auto-key", () =>
        {
            var key = Environment.GetEnvironmentVariable(AdminKeyEnv);
            if (string.IsNullOrWhiteSpace(key))
                return Results.Json(new { error = "Администрирование не настроено (нет IZOTOPE_ADMIN_KEY)." }, statusCode: 503);
            return Results.Ok(new { adminKey = key });
        });

        app.MapGet("/api/admin/overview", async (HttpRequest req, CancellationToken ct) =>
        {
            var denied = Authorize(req);
            if (denied != null) return denied;
            return Results.Ok(await control.GetOverviewAsync(ct));
        });

        app.MapGet("/api/admin/logs/sources", (HttpRequest req) =>
        {
            var denied = Authorize(req);
            if (denied != null) return denied;
            return Results.Ok(new { sources = logs.GetSources() });
        });

        app.MapGet("/api/admin/logs", async (HttpRequest req, CancellationToken ct) =>
        {
            var denied = Authorize(req);
            if (denied != null) return denied;
            var source = req.Query["source"].FirstOrDefault();
            var rawLines = req.Query["lines"].FirstOrDefault();
            if (!logs.TryValidateRequest(source, rawLines, out var lines, out var error))
                return Results.BadRequest(new { error });

            var result = await logs.ReadAsync(source!, lines, ct);
            return Results.Ok(new
            {
                source = result.Source,
                title = result.Title,
                lines = result.Lines,
                count = result.Count,
                linesLimit = result.LinesLimit,
                truncated = result.Truncated,
                error = result.Error,
            });
        });

        app.MapPut("/api/admin/settings/{env}", async (
            string env,
            HttpContext http,
            WorldSettings settings,
            CancellationToken ct) =>
        {
            var denied = Authorize(http.Request);
            if (denied != null) return denied;
            var keyError = RequireIdempotency(http.Request);
            if (keyError != null) return keyError;

            var (ok, conflict, message) = await control.SaveSettingsAsync(env, settings, ct);
            if (ok)
                return Results.Ok(new { ok = true, env, settings });
            return conflict
                ? Results.Json(new { error = message }, statusCode: StatusCodes.Status409Conflict)
                : Results.BadRequest(new { error = message });
        });

        app.MapPut("/api/admin/notifications", (HttpContext http, AdminNotificationRequest req) =>
        {
            var denied = Authorize(http.Request);
            if (denied != null) return denied;
            var keyError = RequireIdempotency(http.Request);
            if (keyError != null) return keyError;
            if (req.Test is null || req.Prod is null)
                return Results.BadRequest(new { error = "Укажите test и prod (true/false)." });

            var (ok, message) = control.SaveNotifications(req.Test.Value, req.Prod.Value);
            return ok
                ? Results.Ok(new { ok = true, test = req.Test.Value, prod = req.Prod.Value, message })
                : Results.BadRequest(new { error = message });
        });

        app.MapPost("/api/admin/service/{env}/{service}/{action}", async (
            string env,
            string service,
            string action,
            HttpContext http,
            CancellationToken ct) =>
        {
            var denied = Authorize(http.Request);
            if (denied != null) return denied;
            var keyError = RequireIdempotency(http.Request);
            if (keyError != null) return keyError;

            var (ok, message) = await control.ControlServiceAsync(env, service, action, ct);
            return ok
                ? Results.Ok(new { ok = true, env, service, action, message })
                : Results.BadRequest(new { error = message });
        });

        app.MapPost("/api/admin/world/{env}/regenerate", async (
            string env,
            HttpContext http,
            AdminRegenerateRequest request,
            CancellationToken ct) =>
        {
            var denied = Authorize(http.Request);
            if (denied != null) return denied;
            var keyError = RequireIdempotency(http.Request);
            if (keyError != null) return keyError;
            if (!string.Equals(request.Confirm, "REGENERATE", StringComparison.Ordinal))
                return Results.BadRequest(new { error = "Подтвердите пересборку: confirm = REGENERATE." });

            var (ok, message) = await control.StartRegenerationAsync(env, request.Settings, ct);
            return ok
                ? Results.Accepted($"/api/admin/overview", new { ok = true, env, message })
                : Results.BadRequest(new { error = message });
        });

        return app;
    }

    private static IResult? Authorize(HttpRequest request)
    {
        return AuthorizeWithKey(request, Environment.GetEnvironmentVariable(AdminKeyEnv));
    }

    /// <summary>Проверка X-Admin-Key (или Bearer) с заданным ожидаемым ключом; вынесена для тестов.</summary>
    public static IResult? AuthorizeWithKey(HttpRequest request, string? expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
            return Results.Json(new { error = "Администрирование не настроено (нет IZOTOPE_ADMIN_KEY)." }, statusCode: 503);

        var provided = request.Headers["X-Admin-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(provided))
        {
            var auth = request.Headers.Authorization.FirstOrDefault();
            if (auth != null && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                provided = auth["Bearer ".Length..].Trim();
        }
        if (string.IsNullOrWhiteSpace(provided))
            return Results.Unauthorized();

        var a = Encoding.UTF8.GetBytes(provided);
        var b = Encoding.UTF8.GetBytes(expected);
        if (a.Length != b.Length || !CryptographicOperations.FixedTimeEquals(a, b))
            return Results.Unauthorized();
        return null;
    }

    private static IResult? RequireIdempotency(HttpRequest request)
    {
        return string.IsNullOrWhiteSpace(request.Headers["Idempotency-Key"].FirstOrDefault())
            ? Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key." })
            : null;
    }
}
