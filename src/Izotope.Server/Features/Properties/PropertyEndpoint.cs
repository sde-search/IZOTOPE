using Izotope.Core.Blueprints;
using Izotope.Server.DI;
using Izotope.Core.Constants;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Properties;

/// <summary>
/// Конструктор свойств-каналов: сохранённые свойства, свободный ключ,
/// загрузка примеров и очистка. Встроенных карточек нет.
/// </summary>
public static class PropertyEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapPropertyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/properties", (PropertyFileStore? store) =>
            Results.Ok(new
            {
                properties = (store?.List() ?? []).Select(Describe),
            }));

        app.MapPost("/api/dev/properties", (
            PropertyDraftRequest req,
            HttpContext http,
            PropertyFileStore? store,
            PropertyMechanics? mechanics) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var substances = SubstancesOf(req);
            var mechanic = mechanics?.Find(req.Reader);
            var parameters = PropertyRules.NormalizeParameters(req.Parameters);
            var errors = PropertyRules.ValidateDraft(req.Title, substances, req.Reader, parameters, mechanic?.Parameters, req.Description);
            errors = errors.Concat(mechanic?.ValidateParameters(parameters) ?? []).ToList();
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var candidate = new GameProperty
            {
                Id = PropertyId.FromTitle(req.Title),
                Title = req.Title.Trim(),
                Reader = PropertyRules.NormalizeKey(req.Reader),
                Parameters = parameters,
                Substances = substances,
                Automatable = req.Automatable ?? false,
            };
            var channelErrors = PropertyRules.ValidateChannelParameters(
                store.List().Where(property => property.Id != candidate.Id).Append(candidate),
                key => mechanics?.Find(key)?.Parameters);
            if (channelErrors.Count > 0)
                return Results.BadRequest(new { error = channelErrors[0], errors = channelErrors });

            return Results.Ok(Describe(store.Add(
                req.Title, substances, req.Reader ?? "", parameters, req.Description,
                req.Automatable ?? false)));
        });

        app.MapPut("/api/dev/properties/{id}", (
            string id,
            PropertyDraftRequest req,
            HttpContext http,
            PropertyFileStore? store,
            PropertyMechanics? mechanics) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!store.Catalog().TryGetValue(id, out var current))
                return Results.NotFound(new { error = "Свойство не найдено" });

            var substances = SubstancesOf(req);
            var mechanic = mechanics?.Find(req.Reader);
            var parameters = req.Parameters == null
                ? current.Parameters
                : PropertyRules.NormalizeParameters(req.Parameters);
            var errors = PropertyRules.ValidateDraft(req.Title, substances, req.Reader, parameters, mechanic?.Parameters, req.Description);
            errors = errors.Concat(mechanic?.ValidateParameters(parameters) ?? []).ToList();
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var candidate = new GameProperty
            {
                Id = id,
                Title = req.Title.Trim(),
                Reader = PropertyRules.NormalizeKey(req.Reader),
                Parameters = parameters,
                Substances = substances,
                Automatable = req.Automatable ?? current.Automatable,
            };
            var channelErrors = PropertyRules.ValidateChannelParameters(
                store.List().Where(property => property.Id != id).Append(candidate),
                key => mechanics?.Find(key)?.Parameters);
            if (channelErrors.Count > 0)
                return Results.BadRequest(new { error = channelErrors[0], errors = channelErrors });

            var saved = store.Update(
                id, req.Title, substances, req.Reader ?? "", req.Parameters, req.Description,
                req.Automatable ?? current.Automatable);
            return saved == null
                ? Results.NotFound(new { error = "Свойство не найдено" })
                : Results.Ok(Describe(saved));
        });

        app.MapDelete("/api/dev/properties/{id}", (string id, HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            return store.Delete(id)
                ? Results.Ok(new { id, deleted = true })
                : Results.NotFound(new { error = "Свойство не найдено" });
        });

        app.MapPost("/api/dev/properties/seed-examples", (
            HttpContext http,
            PropertyFileStore? store,
            PropertyMechanics? mechanics) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            try
            {
                return Results.Ok(new { seeded = store.SeedExamples(mechanics) });
            }
            catch (InvalidOperationException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/dev/properties/clear-all", (HttpContext http, PropertyFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            return Results.Ok(new { cleared = store.ClearAll() });
        });

        return app;
    }

    private static bool HasKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл свойств не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static List<LedgerId> SubstancesOf(PropertyDraftRequest req) =>
        (req.Substances ?? []).Select(id => new LedgerId(id)).ToList();

    private static object Describe(GameProperty property) => new
    {
        id = property.Id,
        title = property.Title,
        draft = property.IsDraft,
        reader = property.Reader,
        description = property.Description,
        automatable = property.Automatable,
        @params = property.Parameters,
        substances = property.Substances,
    };
}
