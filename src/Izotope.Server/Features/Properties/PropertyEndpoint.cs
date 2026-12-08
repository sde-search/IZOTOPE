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
                properties = (store?.Catalog().Values ?? PropertyCatalog.BuiltIn)
                    .Select(property => Describe(property, store?.IsOverridden(property.Id) == true)),
            }));

        app.MapPost("/api/dev/properties", (PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var axes = AxesOf(req);
            var weights = WeightsOf(req);
            var errors = ErrorsOf(req, axes, weights);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            return Results.Ok(Describe(store.Add(req.Title, axes, weights, req.Mode, req.Threshold), false));
        });

        app.MapPut("/api/dev/properties/{id}", (string id, PropertyDraftRequest req, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!PropertyId.IsDraftId(id) && PropertyCatalog.BuiltIn.All(p => p.Id != id))
                return Results.NotFound(new { error = "Свойство не найдено" });
            var axes = AxesOf(req);
            var weights = WeightsOf(req);
            var errors = ErrorsOf(req, axes, weights);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            var saved = store.Update(id, req.Title, axes, weights, req.Mode, req.Threshold);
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

    private static List<PropertyAxisRule> AxesOf(PropertyDraftRequest req) =>
        (req.Axes ?? []).Select(a => new PropertyAxisRule(a.Axis ?? "", a.Invert)).ToList();

    private static List<PropertyWeight> WeightsOf(PropertyDraftRequest req) =>
        (req.Weights ?? []).Select(w => new PropertyWeight(w.Axis ?? "", w.Weight)).ToList();

    private static List<string> ErrorsOf(PropertyDraftRequest req, List<PropertyAxisRule> axes, List<PropertyWeight> weights)
    {
        var errors = PropertyRules.ValidateDraft(req.Title, axes).ToList();
        if (!PropertyRules.KnownMode(req.Mode))
            errors.Add("Режим свойства: ratio, threshold или capacity.");
        if (req.Threshold is < 0 or > 1000)
            errors.Add("Порог свойства: от 0 до 1000.");
        var probe = new GameProperty { Id = "probe", Title = req.Title, Axes = axes };
        errors.AddRange(PropertyRules.ValidateWeights(probe, weights));
        return errors;
    }

    private static object Describe(GameProperty property, bool edited) => new
    {
        id = property.Id,
        title = property.Title,
        builtIn = property.BuiltIn,
        edited = edited,
        draft = property.IsDraft,
        reader = property.Reader,
        mode = property.Mode,
        threshold = property.Threshold,
        readRoles = property.ReadRoles,
        axes = property.Axes.Select(a => new { axis = a.Axis, invert = a.Invert }),
        starterWeights = property.StarterWeights.Select(w => new { axis = w.Axis, weight = w.Weight }),
    };
}
