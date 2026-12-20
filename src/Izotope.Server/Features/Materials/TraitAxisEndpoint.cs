using Izotope.Core.Blueprints;
using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Подписи восьми осей вещества. Ключ оси <c>density</c>…<c>decayPower</c> не меняется,
/// правится только отображаемое имя; сброс возвращает дефолт <c>axisNN</c>.
/// Запись живёт в <c>Data/trait_axis_names.json</c>.
/// </summary>
public static class TraitAxisEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapTraitAxisEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/trait-axes", (TraitAxisNameFileStore? store) =>
            Results.Ok(TraitAxes.All.Select(key => Describe(key, store))));

        app.MapPut("/api/dev/trait-axes/{key}", (
            string key,
            TraitAxisRequest req,
            HttpContext http,
            TraitAxisNameFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new
                {
                    error = "Нужен заголовок Idempotency-Key",
                    errors = new[] { "Нужен заголовок Idempotency-Key" },
                });
            if (!TraitAxes.IsKnown(key))
                return Results.NotFound(new { error = "Такой оси вещества нет" });

            var title = (req.Title ?? string.Empty).Trim();
            var errors = TraitAxisNames.ValidateTitle(title);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            store.Save(key, title);
            return Results.Ok(Describe(key, store));
        });

        app.MapDelete("/api/dev/trait-axes/{key}", (
            string key,
            HttpContext http,
            TraitAxisNameFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!TraitAxes.IsKnown(key))
                return Results.NotFound(new { error = "Такой оси вещества нет" });

            store.Reset(key);
            return Results.Ok(Describe(key, store));
        });

        return app;
    }

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл имён осей не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static object Describe(string key, TraitAxisNameFileStore? store) => new
    {
        key,
        title = TraitAxisNames.GetTitle(key),
        defaultTitle = TraitAxes.DefaultTitle(key),
        overridden = store?.IsOverridden(key) ?? TraitAxisNames.IsOverridden(key),
    };
}
