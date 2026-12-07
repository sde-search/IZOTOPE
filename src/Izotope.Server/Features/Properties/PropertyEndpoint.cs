using Izotope.Core.Blueprints;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Properties;

/// <summary>Конструктор свойств: встроенные способности и черновики без читателя.</summary>
public static class PropertyEndpoint
{
    public static IEndpointRouteBuilder MapPropertyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/properties", (PropertyFileStore? store) =>
            Results.Ok(new
            {
                axes = PropertyCatalog.Axes,
                roles = PropertyCatalog.Roles,
                properties = (store?.Catalog().Values ?? PropertyCatalog.BuiltIn).Select(Describe),
            }));

        app.MapPost("/api/dev/properties", (PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var axes = AxesOf(req);
            var errors = PropertyRules.ValidateDraft(req.Title, axes);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            return Results.Ok(Describe(store.Add(req.Title, axes)));
        });

        app.MapPut("/api/dev/properties/{id}", (string id, PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!PropertyId.IsDraftId(id))
                return Results.BadRequest(new { error = "Встроенное свойство не переписывается" });
            var axes = AxesOf(req);
            var errors = PropertyRules.ValidateDraft(req.Title, axes);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            var saved = store.Update(id, req.Title, axes);
            return saved == null
                ? Results.NotFound(new { error = "Черновик не найден" })
                : Results.Ok(Describe(saved));
        });

        app.MapDelete("/api/dev/properties/{id}", (string id, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!PropertyId.IsDraftId(id))
                return Results.BadRequest(new { error = "Встроенное свойство не удаляется" });
            return store.Delete(id)
                ? Results.Ok(new { id, deleted = true })
                : Results.NotFound(new { error = "Черновик не найден" });
        });

        return app;
    }

    private static bool HasKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл свойств не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static List<PropertyAxisRule> AxesOf(PropertyDraftRequest req) =>
        (req.Axes ?? []).Select(a => new PropertyAxisRule(a.Axis ?? "", a.Invert)).ToList();

    private static object Describe(GameProperty property) => new
    {
        id = property.Id,
        title = property.Title,
        builtIn = property.BuiltIn,
        draft = property.IsDraft,
        reader = property.Reader,
        readRoles = property.ReadRoles,
        axes = property.Axes.Select(a => new { axis = a.Axis, invert = a.Invert }),
        starterWeights = property.StarterWeights.Select(w => new { axis = w.Axis, weight = w.Weight }),
    };
}
