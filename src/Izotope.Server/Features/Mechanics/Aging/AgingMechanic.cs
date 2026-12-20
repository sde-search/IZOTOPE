using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Mechanics.Aging;

/// <summary>Срок жизни объекта в часах; в real-time режиме проверяется периодически (AgingIntervalSeconds).</summary>
public sealed class AgingMechanic : IMechanic, IStatefulMechanic, ITurnMechanic
{
    public const string KeyName = "aging";
    public const string LifetimeParameter = "lifetime_ticks";
    public const string Unit = "тиков";
    private readonly SimulationOptions? _options;

    public AgingMechanic(SimulationOptions? options = null)
    {
        _options = options;
    }

    public string Key => KeyName;
    public string Title => "Старение";
    public string Description => "Срок жизни объекта в часах-тиках.";
    public int StateVersion => 1;

    public IReadOnlyList<MechanicParameter> Parameters { get; } =
    [
        new()
        {
            Name = LifetimeParameter,
            Title = "Срок жизни, тиков",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "48",
            Unit = "тик",
            Description = "Сколько часов (тиков) живёт объект.",
        },
    ];

    public MechanicResult Evaluate(MechanicContext context) =>
        MechanicResult.Number(Lifetime(context), Unit);

    public string CreateInitialState(MechanicContext context) =>
        Serialize(new AgingState { Lifetime = Lifetime(context) });

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context)
    {
        var state = Parse(context.StateJson);
        var interval = context.AgingIntervalSeconds > 0
            ? context.AgingIntervalSeconds
            : _options?.AgingIntervalSeconds ?? 0;
        if (interval > 0)
        {
            if (context.Turn < interval)
                return [];
            if (state.LastAgingTurn > 0 && context.Turn - state.LastAgingTurn < interval)
                return [];
            state.LastAgingTurn = context.Turn;
        }

        if (state.Lifetime <= 0)
            state.Lifetime = Lifetime(context.Context);

        state.Progress++;
        var effects = new List<MechanicEffect>();
        if (!state.Expired && state.Progress >= state.Lifetime)
        {
            state.Progress = state.Lifetime;
            state.Expired = true;
            effects.Add(new EmitEventEffect(KeyName, "Срок жизни истёк", context.EntityId));
        }

        effects.Add(new SetStateEffect(context.EntityId, KeyName, Serialize(state)));
        return effects;
    }

    private static long Lifetime(MechanicContext context) =>
        Math.Max(0, RandomParameter.ResolveNumber(
            context.Parameters.GetValueOrDefault(LifetimeParameter),
            context.Randomizer,
            context.Seed,
            48));

    private static AgingState Parse(string json)
    {
        try
        {
            var state = JsonSerializer.Deserialize<AgingState>(json, Json);
            return state ?? new AgingState();
        }
        catch (JsonException)
        {
            return new AgingState();
        }
    }

    private static string Serialize(AgingState state) =>
        JsonSerializer.Serialize(state, Json);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private sealed class AgingState
    {
        public long Lifetime { get; set; } = 48;
        public long Progress { get; set; }
        public bool Expired { get; set; }
        public long LastAgingTurn { get; set; }
    }
}
