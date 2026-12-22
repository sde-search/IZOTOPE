using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Ai;

public sealed partial class AiMechanic
{
    private async Task<IReadOnlyList<MechanicEffect>?> TryFlyToAsync(
        MechanicRuntimeContext runtime,
        AiState state,
        WorldEntityRecord entity,
        AiStep step,
        CancellationToken ct)
    {
        var targetGlyph = string.IsNullOrWhiteSpace(step.ResolvedGlyph)
            ? step.Glyph
            : step.ResolvedGlyph;
        if (string.IsNullOrWhiteSpace(targetGlyph)
            || !_codec.TryDecode(targetGlyph, out var targetX, out var targetY))
        {
            // Issue #111: старая программа с объектным глифом без resolvedGlyph.
            if (string.IsNullOrWhiteSpace(step.Glyph)
                || !_codec.TryDecodeEntity(step.Glyph, out var entityId))
            {
                state.Status = "blocked";
                state.Message = "Глиф цели не читается.";
                return [Save(runtime, state, entity)];
            }

            var target = await runtime.World.GetEntityAsync(entityId, ct);
            if (target == null)
            {
                state.Status = "blocked";
                state.Message = "Глиф цели не читается.";
                return [Save(runtime, state, entity)];
            }

            // Issue #111: та же проверка тумана войны, что и при сохранении программы/курсе.
            var controller = entity.ControllerPlayerId ?? 0;
            var visible = target.Id == entity.Id
                || (controller > 0 && target.ControllerPlayerId == controller)
                || await runtime.World.IsEntityVisibleAsync(entityId, controller, ct);
            if (!visible)
            {
                state.Status = "blocked";
                state.Message = "Цель не открыта.";
                return [Save(runtime, state, entity)];
            }

            targetX = target.X;
            targetY = target.Y;
            if (state.Program != null && state.StepIndex >= 0 && state.StepIndex < state.Program.Steps.Count)
            {
                var frozen = state.Program.Steps.ToList();
                frozen[state.StepIndex] = frozen[state.StepIndex] with
                {
                    ResolvedGlyph = _codec.EncodeStable(targetX, targetY),
                };
                state.Program = new AiProgram
                {
                    Name = state.Program.Name,
                    Repeat = state.Program.Repeat,
                    Steps = frozen,
                };
                step = state.Program.Steps[state.StepIndex];
            }
        }

        if (entity.X == targetX && entity.Y == targetY)
        {
            state.StepIndex++;
            state.WaitTurns = 0;
            state.StuckTicks = 0;
            state.Status = "idle";
            state.Message = "";
            return null;
        }

        if (!HasSpeedLaw(runtime))
        {
            state.Status = "blocked";
            state.Message = "Нет свойства speed: полёт невозможен.";
            return [Save(runtime, state, entity)];
        }

        var currentGlyph = _codec.EncodeStable(entity.X, entity.Y);
        var stuck = state.LastTickTurn > 0
            && string.Equals(state.LastPositionGlyph, currentGlyph, StringComparison.Ordinal);
        if (runtime.DtSeconds != 3600)
        {
            state.StuckSeconds = stuck ? state.StuckSeconds + runtime.DtSeconds : 0;
            state.StuckTicks = 0;
            if (state.StuckSeconds >= 7200)
            {
                state.Status = "blocked";
                state.Message = "Корабль не движется: проверьте топливо и скорость.";
                return [Save(runtime, state, entity)];
            }
        }
        else
        {
            state.StuckTicks = stuck ? state.StuckTicks + 1 : 0;
            if (state.StuckTicks >= MaxStuckTicks)
            {
                state.Status = "blocked";
                state.Message = "Корабль не движется: проверьте топливо и скорость.";
                return [Save(runtime, state, entity)];
            }
        }

        state.Status = "flying";
        state.Message = $"Полёт к {step.Glyph}";
        return
        [
            new SetCourseEffect(runtime.EntityId, targetX, targetY),
            Save(runtime, state, entity),
        ];
    }
}
