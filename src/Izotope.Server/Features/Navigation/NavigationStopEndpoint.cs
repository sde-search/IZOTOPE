using System.Globalization;
using System.Text;
using System.Text.Json;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Экстренная остановка корабля: POST /api/navigation/stop.
/// Требует Bearer и Idempotency-Key; тело { "entityId"?: "..." } необязательно.
/// </summary>
public static class NavigationStopEndpoint
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapNavigationStopEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/navigation/stop", HandleRouteAsync);
        return app;
    }

    private static async Task<IResult> HandleRouteAsync(
        HttpContext http,
        IServiceProvider services,
        CancellationToken ct)
    {
        NavigationStopRequest? request = null;
        if (http.Request.ContentLength is null or > 0)
        {
            try
            {
                using var reader = new StreamReader(
                    http.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var text = await reader.ReadToEndAsync(ct);
                if (!string.IsNullOrWhiteSpace(text))
                    request = JsonSerializer.Deserialize<NavigationStopRequest>(text, Json);
            }
            catch (JsonException)
            {
                return Results.BadRequest(new { error = "Тело запроса: ожидается JSON с полем entityId." });
            }
        }

        var world = services.GetService<WorldRepository>();
        var stopService = services.GetService<NavigationStopService>();
        return await HandleAsync(http, request, world, stopService, ct);
    }

    public static async Task<IResult> HandleAsync(
        HttpContext http,
        NavigationStopRequest? request,
        WorldRepository? world,
        NavigationStopService? stopService,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();

        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        if (world == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

        var (entity, accessError) = await OwnedEntityRules.ResolveAsync(
            request?.EntityId, player, world, ct);
        if (accessError != null)
            return accessError;

        if (stopService == null)
            return Results.Json(new { error = "Сервис остановки недоступен" }, statusCode: 503);

        var result = await stopService.StopAsync(entity!.Id, player.PlayerId, idem.Trim(), ct);
        if (result.StatusCode != 200)
        {
            return result.Code != null
                ? Results.Json(new { error = result.Error, code = result.Code }, statusCode: result.StatusCode)
                : Results.Json(new { error = result.Error }, statusCode: result.StatusCode);
        }

        return Results.Ok(new
        {
            entityId = result.EntityId.ToString(CultureInfo.InvariantCulture),
            mode = "idle",
            fuelBurned = result.FuelBurned.ToString(CultureInfo.InvariantCulture),
            slagProduced = result.SlagProduced.ToString(CultureInfo.InvariantCulture),
            fillAfter = result.FillAfter.ToString(CultureInfo.InvariantCulture),
            cargoProtiumAfter = result.CargoProtiumAfter.ToString(CultureInfo.InvariantCulture),
        });
    }
}
