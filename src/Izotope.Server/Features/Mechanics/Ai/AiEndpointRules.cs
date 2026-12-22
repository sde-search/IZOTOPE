using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Проверки и правила API механики ai, вынесенные для юнит-тестов.</summary>
public static class AiEndpointRules
{
    public const string MechanicKey = "ai";

    public static bool TryGetPlayer(HttpContext http, out AuthenticatedPlayer player)
    {
        if (http.Items["Player"] is AuthenticatedPlayer found)
        {
            player = found;
            return true;
        }

        player = null!;
        return false;
    }

    public static bool HasIdempotencyKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    public static IResult ServicesUnavailable() =>
        Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    public static bool TryParseEntityId(string? rawEntityId, out long entityId)
    {
        entityId = 0;
        if (string.IsNullOrWhiteSpace(rawEntityId))
            return false;

        if (!ulong.TryParse(rawEntityId.Trim(), out var requested)
            || requested == 0
            || requested > (ulong)long.MaxValue)
        {
            return false;
        }

        entityId = (long)requested;
        return true;
    }

    public static IResult? CheckEntityAccess(
        WorldEntityRecord? entity,
        long entityId,
        AuthenticatedPlayer player)
    {
        if (entity == null)
            return Results.NotFound(new { error = "Сущность не найдена." });
        if (entityId != player.ShipEntityId && entity.ControllerPlayerId != player.PlayerId)
        {
            return Results.Json(
                new { error = "Нет доступа к сущности." },
                statusCode: StatusCodes.Status403Forbidden);
        }

        return null;
    }

    public static async Task<(WorldEntityRecord? Entity, IResult? Error)> ResolveEntityAsync(
        string? rawEntityId,
        AuthenticatedPlayer player,
        WorldRepository world,
        CancellationToken ct)
    {
        var entityId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(rawEntityId))
        {
            if (!TryParseEntityId(rawEntityId, out entityId))
                return (null, Results.BadRequest(new { error = "entityId: нужен EntityId строкой." }));
        }

        var entity = await world.GetEntityWithSlotsAsync(entityId, ct);
        var error = CheckEntityAccess(entity, entityId, player);
        return (error == null ? entity : null, error);
    }

    public static List<GameProperty> Attached(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }

        return result;
    }

    public static bool HasAiProperty(IReadOnlyList<GameProperty> properties) =>
        properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            MechanicKey,
            StringComparison.Ordinal));

    public static AiState LoadState(WorldEntityRecord entity, GlyphCodec? codec = null)
    {
        var json = MechanicContextBuilder.ReadState(entity.State, MechanicKey);
        return AiStateJson.Parse(
            json,
            codec == null ? null : (x, y) => codec.EncodeStable(x, y));
    }

    public static IEnumerable<string> ValidateMineSteps(
        IReadOnlyList<AiStep> steps,
        IReadOnlyList<GameProperty> attached)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (!string.Equals(step.Type, "mine", StringComparison.Ordinal))
                continue;

            var property = attached.FirstOrDefault(candidate => string.Equals(
                PropertyRules.NormalizeKey(candidate.Reader),
                step.Property,
                StringComparison.Ordinal));
            if (property == null)
                yield return $"Шаг {i + 1} (mine): у сущности нет свойства «{step.Property}».";
            else if (!property.Automatable)
                yield return $"Шаг {i + 1} (mine): свойство «{step.Property}» не отмечено как «Доступно для ИИ».";
        }
    }


    public static IEnumerable<string> ValidateFlyToSteps(
        IReadOnlyList<AiStep> steps,
        GlyphCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (!string.Equals(step.Type, "fly_to", StringComparison.Ordinal))
                continue;

            if (string.IsNullOrWhiteSpace(step.Glyph)
                || (!codec.TryDecode(step.Glyph, out _, out _)
                    && !codec.TryDecodeEntity(step.Glyph, out _)))
            {
                yield return $"Шаг {i + 1} (fly_to): Глиф не читается.";
            }
        }
    }

    /// <summary>
    /// Объектный глиф в fly_to фиксируется в координатную точку на момент команды
    /// с проверкой тумана войны; сама программа по-прежнему хранит исходный глиф.
    /// </summary>
    public static async Task<(AiProgram Program, string? Error)> ResolveFlyToStepsAsync(
        AiProgram program,
        AuthenticatedPlayer player,
        WorldRepository world,
        PlayerDiscoveryRepository discoveryRepo,
        GlyphCodec codec,
        CancellationToken ct)
    {
        var steps = new List<AiStep>(program.Steps.Count);
        for (var i = 0; i < program.Steps.Count; i++)
        {
            var step = program.Steps[i];
            string? resolved = null;
            if (string.Equals(step.Type, "fly_to", StringComparison.Ordinal)
                && !codec.TryDecode(step.Glyph, out _, out _))
            {
                if (!codec.TryDecodeEntity(step.Glyph, out var entityId))
                    return (program, $"Шаг {i + 1} (fly_to): Глиф не читается.");
                var target = await world.GetEntityWithSlotsAsync(entityId, ct);
                var visible = target != null && (
                    target.Id == player.ShipEntityId
                    || target.ControllerPlayerId == player.PlayerId
                    || await discoveryRepo.GetAsync(player.PlayerId, target.Id, ct) != null);
                if (!visible)
                    return (program, $"Шаг {i + 1} (fly_to): цель не найдена или не открыта.");
                resolved = codec.EncodeStable(target!.X, target.Y);
            }

            steps.Add(step with { ResolvedGlyph = resolved });
        }

        return (new AiProgram
        {
            Name = program.Name,
            Repeat = program.Repeat,
            Steps = steps,
        }, null);
    }

    public static string EntityIdString(long entityId) =>
        entityId.ToString(CultureInfo.InvariantCulture);
}
