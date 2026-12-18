using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Общая база механик производства `craft.t1/t2/t3`: схема, превью, команда и тик.</summary>
public abstract class CraftMechanicBase : IAsyncCommandMechanic, IAsyncTurnMechanic, IStatefulMechanic
{
    public const string Unit = "квант/ч";

    public abstract int Tier { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }

    public IReadOnlyList<MechanicParameter> Parameters => CraftSettings.SchemaFor(Tier);

    public IReadOnlyList<CommandField> CommandSchema { get; } =
    [
        new()
        {
            Name = "blueprintId",
            Title = "Чертёж",
            Kind = CommandFieldKind.Text,
            Required = true,
            Description = "Id чертежа, который производится.",
        },
    ];

    public int StateVersion => 1;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = CraftSettings.From(Tier, context.Parameters, context.Randomizer, context.Seed);
        var active = context.Properties.FirstOrDefault(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader),
                Key,
                StringComparison.Ordinal))
            ?? context.Properties.FirstOrDefault();
        var share = (int)(active != null
            ? CraftMath.SpeedSubstanceSharePermille(settings.SpeedSubstance, context.Cells, active)
            : 0);
        return MechanicResult.Number(
            CraftMath.EffectiveRatePerHour(settings, context.Channel, share),
            Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        CraftSettings.Validate(Tier, parameters);

    public string CreateInitialState(MechanicContext context) => CraftStateJson.Empty;

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context) => [];

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct = default) =>
        CraftCommand.ExecuteAsync(Tier, Key, context, ct);

    public Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext context,
        CancellationToken ct = default) =>
        CraftTick.AdvanceAsync(Tier, Key, context, ct);
}
