using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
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
                properties = (store?.Catalog().Values ?? PropertyCatalog.BuiltIn)
                    .Select(property => Describe(property, store?.IsOverridden(property.Id) == true)),
            }));

        app.MapPost("/api/dev/properties", (PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var substances = SubstancesOf(req);
            var errors = PropertyRules.ValidateDraft(req.Title, substances);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            return Results.Ok(Describe(store.Add(req.Title, substances), false));
        });

        app.MapPut("/api/dev/properties/{id}", (string id, PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!PropertyId.IsDraftId(id) && PropertyCatalog.BuiltIn.All(p => p.Id != id))
                return Results.NotFound(new { error = "Свойство не найдено" });
            var substances = SubstancesOf(req);
            var errors = PropertyRules.ValidateDraft(req.Title, substances);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            var saved = store.Update(id, req.Title, substances);
            return saved == null
                ? Results.NotFound(new { error = "Свойство не найдено" })
                : Results.Ok(Describe(saved, store.IsOverridden(saved.Id)));
        });

        app.MapDelete("/api/dev/properties/{id}", (string id, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!PropertyId.IsDraftId(id) && PropertyCatalog.BuiltIn.All(p => p.Id != id))
                return Results.NotFound(new { error = "Свойство не найдено" });
            return store.Delete(id) || !PropertyId.IsDraftId(id)
                ? Results.Ok(new { id, deleted = true })
                : Results.NotFound(new { error = "Черновик не найден" });
        });

        return app;
    }

    private static bool HasKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл свойств не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static List<LedgerId> SubstancesOf(PropertyDraftRequest req) =>
        (req.Substances ?? []).Select(id => new LedgerId(id)).ToList();

    private static object Describe(GameProperty property, bool edited) => new
    {
        id = property.Id,
        title = property.Title,
        builtIn = property.BuiltIn,
        edited = edited,
        draft = property.IsDraft,
        reader = property.Reader,
        substances = property.Substances,
    };
}
