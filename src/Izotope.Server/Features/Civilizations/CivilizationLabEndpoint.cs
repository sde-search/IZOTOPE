using Izotope.Core.Civilizations;
using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Civilizations;

/// <summary>
/// HTTP-API лаборатории цивилизаций: каталог NPC-цивилизаций в Data/civilizations.json.
/// Чтение доступно и на игровом сервере, мутации (POST/PUT/DELETE) отсекает DevWriteGuard
/// на игре и пропускает конструктор 5180/5181. Требуется Idempotency-Key.
/// </summary>
// Issue #114: CRUD /api/dev/civilizations для технической лаборатории цивилизаций.
public static class CivilizationLabEndpoint
{
    private const string NotFoundError = "Цивилизация не найдена";
    private const string NameTakenError = "Цивилизация с таким названием уже есть";

    // Issue #114: чтение списка/записи и мутации каталога цивилизаций (оба хоста).
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapCivilizationLabEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/civilizations", ([FromServices] CivilizationLabFileStore? store = null) =>
        {
            if (store == null)
                return Unavailable();
            return Results.Ok(new
            {
                civilizations = store.List().Select(Describe).ToList(),
            });
        });

        app.MapGet("/api/dev/civilizations/{id}", (string id, [FromServices] CivilizationLabFileStore? store = null) =>
        {
            if (store == null)
                return Unavailable();
            var found = store.Find(id);
            return found == null
                ? Results.NotFound(new { error = NotFoundError })
                : Results.Ok(Describe(found));
        });

        app.MapPost("/api/dev/civilizations", (
            CivilizationLabRequest req,
            HttpContext http,
            [FromServices] CivilizationLabFileStore? store = null) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var candidate = CivilizationDefinitionRules.Normalize(new CivilizationDefinition
            {
                Name = req.Name ?? "",
                Kind = req.Kind ?? CivilizationDefinitionRules.KindSpace,
                Description = req.Description ?? "",
                SystemPrompt = req.SystemPrompt ?? "",
                DevComment = req.DevComment ?? "",
                Enabled = req.Enabled ?? true,
                Greeting = req.Greeting ?? "",
                Attitude = req.Attitude ?? CivilizationDefinitionRules.AttitudeNeutral,
                Tags = req.Tags ?? [],
            });
            var errors = CivilizationDefinitionRules.Validate(candidate).ToList();
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            if (store.NameTaken(candidate.Name))
                return NameTaken();

            var id = GenerateId(store);
            var now = DateTimeOffset.UtcNow.ToString("O");
            var saved = store.Add(Create(candidate, id, now));
            return Results.Ok(Describe(saved));
        });

        app.MapPut("/api/dev/civilizations/{id}", (
            string id,
            CivilizationLabRequest req,
            HttpContext http,
            [FromServices] CivilizationLabFileStore? store = null) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var current = store.Find(id);
            if (current == null)
                return Results.NotFound(new { error = NotFoundError });

            var candidate = CivilizationDefinitionRules.Normalize(new CivilizationDefinition
            {
                Id = id,
                Name = req.Name ?? current.Name,
                Kind = req.Kind ?? current.Kind,
                Description = req.Description ?? current.Description,
                SystemPrompt = req.SystemPrompt ?? current.SystemPrompt,
                DevComment = req.DevComment ?? current.DevComment,
                Enabled = req.Enabled ?? current.Enabled,
                Greeting = req.Greeting ?? current.Greeting,
                Attitude = req.Attitude ?? current.Attitude,
                Tags = req.Tags ?? current.Tags,
            });
            var errors = CivilizationDefinitionRules.Validate(candidate).ToList();
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });
            if (store.NameTaken(candidate.Name, excludeId: id))
                return NameTaken();

            var updated = store.Update(Create(candidate, id, DateTimeOffset.UtcNow.ToString("O")));
            return updated == null
                ? Results.NotFound(new { error = NotFoundError })
                : Results.Ok(Describe(updated));
        });

        app.MapDelete("/api/dev/civilizations/{id}", (
            string id,
            HttpContext http,
            [FromServices] CivilizationLabFileStore? store = null) =>
        {
            if (store == null)
                return Unavailable();
            if (!HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            return store.Delete(id)
                ? Results.Ok(new { id, deleted = true })
                : Results.NotFound(new { error = NotFoundError });
        });

        return app;
    }

    private static bool HasIdempotencyKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    private static IResult Unavailable() =>
        Results.Json(new { error = "Файл цивилизаций не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static IResult NameTaken() =>
        Results.BadRequest(new { error = NameTakenError, errors = new[] { NameTakenError } });

    private static string GenerateId(CivilizationLabFileStore store)
    {
        string id;
        do
        {
            id = CivilizationDefinitionRules.IdPrefix + Guid.NewGuid().ToString("N")[..8];
        }
        while (store.Find(id) != null);
        return id;
    }

    private static CivilizationDefinition Create(CivilizationDefinition source, string id, string updatedAt) => new()
    {
        Id = id,
        Name = source.Name,
        Kind = source.Kind,
        Description = source.Description,
        SystemPrompt = source.SystemPrompt,
        DevComment = source.DevComment,
        Enabled = source.Enabled,
        Greeting = source.Greeting,
        Attitude = source.Attitude,
        Tags = source.Tags,
        UpdatedAt = updatedAt,
    };

    // Issue #114: единый JSON-вид записи (без служебных полей).
    private static object Describe(CivilizationDefinition definition) => new
    {
        id = definition.Id,
        name = definition.Name,
        kind = definition.Kind,
        description = definition.Description,
        systemPrompt = definition.SystemPrompt,
        devComment = definition.DevComment,
        enabled = definition.Enabled,
        greeting = definition.Greeting,
        attitude = definition.Attitude,
        tags = definition.Tags,
        updatedAt = definition.UpdatedAt,
    };
}
