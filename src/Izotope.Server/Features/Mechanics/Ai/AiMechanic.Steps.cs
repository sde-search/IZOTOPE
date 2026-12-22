using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Шаги программы ИИ: fly_to, mine, wait. Возврат null — перейти к следующему шагу.</summary>
public sealed partial class AiMechanic
{
    private static bool HasSpeedLaw(MechanicRuntimeContext runtime)
    {
        var keys = runtime.SpeedLawKeys.Count > 0 ? runtime.SpeedLawKeys : ["speed"];
        return runtime.AllProperties.Any(property =>
        {
            var key = PropertyRules.NormalizeKey(property.Reader);
            return keys.Any(candidate => string.Equals(candidate, key, StringComparison.Ordinal));
        });
    }

    private async Task<IReadOnlyList<MechanicEffect>?> TryMineAsync(
        MechanicRuntimeContext runtime,
        AiState state,
        WorldEntityRecord entity,
        AiStep step,
        CancellationToken ct)
    {
        var property = runtime.AllProperties.FirstOrDefault(candidate =>
            string.Equals(
                PropertyRules.NormalizeKey(candidate.Reader),
                step.Property,
                StringComparison.Ordinal)
            && candidate.Automatable);
        if (property == null)
        {
            state.Status = "blocked";
            state.Message = $"Свойство {step.Property} не отмечено как «Доступно для ИИ».";
            return [Save(runtime, state, entity)];
        }

        var space = await AiCargo.ResolveAsync(
            runtime.World,
            entity,
            runtime.AllProperties,
            runtime.AllCells,
            runtime.Context.TotalMass,
            runtime.Randomizer,
            runtime.Seed,
            ct);
        if (space.HasCargo && space.Capacity > UInt128.Zero && space.Free == UInt128.Zero)
        {
            state.Status = "blocked";
            state.Message = "Трюм заполнен (cargo_full).";
            return [Save(runtime, state, entity)];
        }

        if (!MiningSubstances.TryTierOfKey(step.Property, out var tier, out var miningKey))
        {
            state.Status = "blocked";
            state.Message = $"Свойство {step.Property} не является каналом добычи.";
            return [Save(runtime, state, entity)];
        }

        // Issue: mining-port — шаг mine выбирает вещество канала
        var mining = MiningStateJson.Parse(
            MechanicContextBuilder.ReadState(entity.State, miningKey));
        var selected = MiningSubstances.ResolveSelected(tier, mining.SelectedSubstance);
        if (selected == null)
        {
            var picked = MiningSubstances.PickDefault(tier, property.Substances);
            if (picked == null)
            {
                state.Status = "blocked";
                state.Message = $"Нет допустимого вещества для {miningKey}.";
                return [Save(runtime, state, entity)];
            }

            selected = new LedgerId(picked.Value);
        }

        var miningJson = MiningStateJson.Serialize(
            mining with
            {
                SelectedSubstance = selected.Value.Value,
                Enabled = true,
            });
        state.Status = "mining";
        state.Message = $"Добыча: {step.Property}";
        return
        [
            new SetStateEffect(runtime.EntityId, miningKey, miningJson),
            Save(runtime, state, entity),
        ];
    }

    private IReadOnlyList<MechanicEffect>? TryWait(
        MechanicRuntimeContext runtime,
        AiState state,
        WorldEntityRecord entity,
        AiStep step)
    {
        if (runtime.DtSeconds != 3600)
        {
            if (state.WaitRemainingSeconds <= 0)
                state.WaitRemainingSeconds = Math.Max(1, step.Hours) * 3600L;
            state.WaitRemainingSeconds -= runtime.DtSeconds;
            if (state.WaitRemainingSeconds < 0)
                state.WaitRemainingSeconds = 0;
            if (state.WaitRemainingSeconds > 0)
            {
                state.Status = "waiting";
                state.Message = $"Ожидание: {(state.WaitRemainingSeconds + 3599) / 3600} ч.";
                return [Save(runtime, state, entity)];
            }

            state.WaitRemainingSeconds = 0;
            state.WaitTurns = 0;
            state.StepIndex++;
            state.Status = "idle";
            state.Message = "";
            return null;
        }

        if (state.WaitTurns <= 0)
        {
            state.WaitTurns = step.Hours;
            state.Status = "waiting";
            state.Message = $"Ожидание: {step.Hours} ч.";
            return [Save(runtime, state, entity)];
        }

        if (state.WaitTurns > 1)
        {
            state.WaitTurns--;
            state.Status = "waiting";
            state.Message = $"Ожидание: {state.WaitTurns} ч.";
            return [Save(runtime, state, entity)];
        }

        state.WaitTurns = 0;
        state.StepIndex++;
        state.Status = "idle";
        state.Message = "";
        return null;
    }

    private IReadOnlyList<MechanicEffect> UnknownStep(
        MechanicRuntimeContext runtime,
        AiState state,
        WorldEntityRecord entity,
        AiStep step)
    {
        state.Status = "blocked";
        state.Message = $"Неизвестный шаг программы: {step.Type}.";
        return [Save(runtime, state, entity)];
    }
}
