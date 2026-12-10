using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Публичная карточка одной сущности мира: GET /api/world/entity/{id}.
/// Отдаёт чертёж, координаты и состав из слотов. Только чтение, без ключа игрока.
/// </summary>
public static class WorldEntityEndpoint
{
    public static IEndpointRouteBuilder MapWorldEntity(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/world/entity/{id:long}", async (long id, HttpContext http, IServiceProvider services) =>
        {
            var repo = services.GetService<WorldRepository>();
            if (repo == null)
                return Unavailable();

            var record = await repo.GetEntityWithSlotsAsync(id, http.RequestAborted);
            return DescribeOrNotFound(record, new EntityId((ulong)id));
        });

        return app;
    }

    /// <summary>
    /// Результат карточки: 404 для неизвестного id, иначе 200 с составом.
    /// Отдельный метод нужен, чтобы проверить коды без PostgreSQL.
    /// </summary>
    public static IResult DescribeOrNotFound(WorldEntityRecord? record, EntityId id)
    {
        if (record == null)
            return Results.Json(
                new { error = $"Сущность {id.Value} не найдена" },
                statusCode: StatusCodes.Status404NotFound);

        return Results.Ok(WorldEntityCompositionMath.Describe(record));
    }

    private static IResult Unavailable() =>
        Results.Json(
            new { error = "Мир не подключён: нет PostgreSQL" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
}
