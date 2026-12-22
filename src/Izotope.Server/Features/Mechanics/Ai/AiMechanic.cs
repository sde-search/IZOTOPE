using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>
/// Механика автоматизации: исполняет программу шагов fly_to/mine/wait на часовом тике.
/// Программа и состояние лежат в world_entities.state["ai"].
/// </summary>
public sealed partial class AiMechanic : IMechanic, IStatefulMechanic, IAsyncTurnMechanic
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
        var state = AiStateJson.Parse(context.StateJson, LegacyToGlyph);
        return MechanicResult.Flag(state.Program != null && state.Enabled);
    }

    public string CreateInitialState(MechanicContext context) => AiStateJson.Empty;

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public async Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext runtime,
        CancellationToken ct = default)
    {
        var state = AiStateJson.Parse(runtime.StateJson, LegacyToGlyph);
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
            var effects = step.Type switch
            {
                "fly_to" => await TryFlyToAsync(runtime, state, entity, step, ct),
                "mine" => await TryMineAsync(runtime, state, entity, step, ct),
                "wait" => TryWait(runtime, state, entity, step),
                _ => UnknownStep(runtime, state, entity, step),
            };
            if (effects != null)
                return effects;
        }

        return [Save(runtime, state, entity)];
    }

    private string LegacyToGlyph(long x, long y) => _codec.EncodeStable(x, y);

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
