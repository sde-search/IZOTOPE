using System.Globalization;
using Izotope.Core.Mechanics.Ai;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;

namespace Izotope.Server.Features.Mechanics.Ai;

public static partial class AiEndpointRules
{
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
    /// Issue #111: объектный глиф в fly_to фиксируется в координатную точку на момент команды
    /// с проверкой тумана войны; повторное сохранение той же программы сохраняет уже
    /// зафиксированную точку. Исходный glyph остаётся в программе.
    /// </summary>
    public static async Task<(AiProgram Program, string? Error)> ResolveFlyToStepsAsync(
        AiProgram program,
        AiProgram? existingProgram,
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

                var existingResolved = existingProgram?.Steps
                    .FirstOrDefault(candidate =>
                        string.Equals(candidate.Type, "fly_to", StringComparison.Ordinal)
                        && string.Equals(candidate.Glyph, step.Glyph, StringComparison.Ordinal)
                        && !string.IsNullOrWhiteSpace(candidate.ResolvedGlyph)
                        && codec.TryDecode(candidate.ResolvedGlyph, out _, out _))
                    ?.ResolvedGlyph;
                if (existingResolved != null)
                {
                    resolved = existingResolved;
                }
                else
                {
                    var target = await world.GetEntityWithSlotsAsync(entityId, ct);
                    var visible = target != null && (
                        target.Id == player.ShipEntityId
                        || target.ControllerPlayerId == player.PlayerId
                        || await discoveryRepo.GetAsync(player.PlayerId, target.Id, ct) != null);
                    if (!visible)
                        return (program, $"Шаг {i + 1} (fly_to): цель не найдена или не открыта.");
                    resolved = codec.EncodeStable(target!.X, target.Y);
                }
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
}
