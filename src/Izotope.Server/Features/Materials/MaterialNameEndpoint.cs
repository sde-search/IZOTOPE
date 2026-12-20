using Izotope.Core.Constants;
using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Ручные имена 58 веществ. Меняется только часть после фиксированного префикса
/// <c>T{n}_</c>; сброс возвращает дефолт. Запись живёт в <c>Data/substance_names.json</c>.
/// </summary>
public static class MaterialNameEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapMaterialNameEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/dev/materials/{ledgerId:int}/name", (
            int ledgerId,
            MaterialNameRequest req,
            HttpContext http,
            SubstanceNameFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new
                {
                    error = "Нужен заголовок Idempotency-Key",
                    errors = new[] { "Нужен заголовок Idempotency-Key" },
                });
            if (!Known(ledgerId))
                return Results.BadRequest(new
                {
                    error = "Такого вещества в реестре 58 нет",
                    errors = new[] { "Такого вещества в реестре 58 нет" },
                });

            var id = new LedgerId((uint)ledgerId);
            var editable = (req.Name ?? string.Empty).Trim();
            var errors = SubstanceNames.ValidateEditableName(editable);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            store.Save(id.Value, editable);
            return Results.Ok(Describe(id));
        });

        app.MapDelete("/api/dev/materials/{ledgerId:int}/name", (
            int ledgerId,
            HttpContext http,
            SubstanceNameFileStore? store) =>
        {
            if (store == null)
                return Unavailable();
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!Known(ledgerId))
                return Results.BadRequest(new { error = "Такого вещества в реестре 58 нет" });

            var id = new LedgerId((uint)ledgerId);
            store.Reset(id.Value);
            return Results.Ok(Describe(id));
        });

        return app;
    }

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл имён не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static bool Known(int ledgerId) =>
        ledgerId > 0 && SubstanceLedgers.AllSubstances.Any(id => id.Value == (uint)ledgerId);

    private static object Describe(LedgerId id) => new
    {
        ledgerId = id.Value,
        name = SubstanceNames.GetName(id),
        defaultName = SubstanceNames.DefaultName(id),
        prefix = SubstanceNames.NamePrefix(id),
        editable = SubstanceNames.EditablePart(id),
        overridden = SubstanceNames.IsOverridden(id),
    };
}
