using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>
/// Механика автоматизации: исполняет программу шагов fly_to/mine/wait на часовом тике.
/// Программа и состояние лежат в world_entities.state["ai"].
/// </summary>
public sealed class AiMechanic : IMechanic, IStatefulMechanic, IAsyncTurnMechanic
{
    public const string KeyName = "ai";
    private const int MaxStuckTicks = 2;

    public string Key => KeyName;
    public string Title => "Искусственный интеллект";
    public string Description =>
        "Автоматическая программа: полёт к глифу сектора, добыча автоматизируемым свойством и ожидание.";

    private readonly GlyphCodec _codec;

    public AiMechanic(GlyphCodec codec)
    {
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
    }

    public IReadOnlyList<MechanicParameter> Parameters => [];
    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) => [];

    public int StateVersion => 1;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var state = AiStateJson.Parse(context.StateJson);
        return MechanicResult.Flag(state.Program != null && state.Enabled);
    }

    public string CreateInitialState(MechanicContext context) => AiStateJson.Empty;

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public async Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext runtime,
        CancellationToken ct = default)
    {
        var state = AiStateJson.Parse(runtime.StateJson);
        if (!state.Enabled
            || state.Program == null
            || state.Program.Steps.Count == 0
            || state.Status is "completed" or "paused")
            return [];

        if (state.LastTickTurn >= runtime.Turn)
            return [];

        var entity = await runtime.World.GetEntityAsync(checked((long)runtime.EntityId.Value), ct);
        if (entity == null)
            return [];

        var steps = state.Program.Steps;
        var limit = steps.Count + 1;
        for (var iteration = 0; iteration < limit; iteration++)
        {
            if (state.StepIndex < 0 || state.StepIndex >= steps.Count)
            {
                if (state.Program.Repeat)
                {
                    state.StepIndex = 0;
                    state.WaitTurns = 0;
                    state.StuckTicks = 0;
                    state.Status = "idle";
                    state.Message = "";
                    continue;
                }

                state.Status = "completed";
                state.Message = "Программа завершена.";
                state.Enabled = true;
                return [Save(runtime, state, entity)];
            }

            var step = steps[state.StepIndex];
            switch (step.Type)
            {
                case "fly_to":
                {
                    if (string.IsNullOrWhiteSpace(step.Glyph)
                        || !_codec.TryDecode(step.Glyph, out var targetX, out var targetY))
                    {
                        state.Status = "blocked";
                        state.Message = "Глиф цели не читается.";
                        return [Save(runtime, state, entity)];
                    }

                    if (entity.X == targetX && entity.Y == targetY)
                    {
                        state.StepIndex++;
                        state.WaitTurns = 0;
                        state.StuckTicks = 0;
                        state.Status = "idle";
                        state.Message = "";
                        continue;
                    }

                    var currentGlyph = _codec.EncodeStable(entity.X, entity.Y);
                    var stuck = state.LastTickTurn > 0
                        && string.Equals(state.LastPositionGlyph, currentGlyph, StringComparison.Ordinal);
                    state.StuckTicks = stuck ? state.StuckTicks + 1 : 0;
                    if (state.StuckTicks >= MaxStuckTicks)
                    {
                        state.Status = "blocked";
                        state.Message = "Корабль не движется: проверьте топливо и скорость.";
                        return [Save(runtime, state, entity)];
                    }

                    state.Status = "flying";
                    state.Message = $"Полёт к {step.Glyph}";
                    return
                    [
                        new SetCourseEffect(runtime.EntityId, targetX, targetY),
                        Save(runtime, state, entity),
                    ];
                }

                case "mine":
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

                case "wait":
                {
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
                    continue;
                }

                default:
                    state.Status = "blocked";
                    state.Message = $"Неизвестный шаг программы: {step.Type}.";
                    return [Save(runtime, state, entity)];
            }
        }

        return [Save(runtime, state, entity)];
    }

    private SetStateEffect Save(
        MechanicRuntimeContext runtime,
        AiState state,
        WorldEntityRecord entity)
    {
        state.LastTickTurn = runtime.Turn;
        state.LastPositionGlyph = _codec.EncodeStable(entity.X, entity.Y);
        return new SetStateEffect(runtime.EntityId, KeyName, AiStateJson.Serialize(state));
    }
}
