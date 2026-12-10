using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>
/// Строитель: команда ставит заказ, часовой тик двигает очередь,
/// завершение создаёт объект из компонентов со счёта строителя.
/// </summary>
public sealed class ConstructionMechanic :
    ICommandMechanic,
    ITurnMechanic,
    IAsyncCommandMechanic,
    IAsyncTurnMechanic,
    IStatefulMechanic
{
    public const string KeyName = "construction";

    public string Key => KeyName;
    public string Title => "Постройка";
    public string Description => "Очередь строителя: космический корабль или наземная база из компонентов.";
    public IReadOnlyList<MechanicParameter> Parameters => ConstructionSettings.Schema;
    public int StateVersion => 1;

    public IReadOnlyList<CommandField> CommandSchema { get; } =
    [
        new()
        {
            Name = "blueprintId",
            Title = "Чертёж",
            Kind = CommandFieldKind.Text,
            Required = true,
            Description = "Id лабораторного чертежа цели.",
        },
        new()
        {
            Name = "components",
            Title = "Компоненты",
            Kind = CommandFieldKind.LedgerMap,
            Required = true,
            Description = "Вещество → количество; ровно состав чертежа.",
        },
        new()
        {
            Name = "targetEntityId",
            Title = "Площадка",
            Kind = CommandFieldKind.Entity,
            Required = false,
            Description = "Планета для ground-постройки.",
        },
    ];

    public MechanicResult Evaluate(MechanicContext context)
    {
        var state = ConstructionStateJson.Parse(context.StateJson);
        return MechanicResult.Number(state.Orders.Count, "заказов");
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        ConstructionSettings.Validate(parameters);

    public string CreateInitialState(MechanicContext context) => ConstructionStateJson.Empty;

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context) => [];

    IReadOnlyList<MechanicEffect> ITurnMechanic.OnTick(MechanicRuntimeContext context) => [];

    public Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct = default) =>
        ConstructionCommand.ExecuteAsync(context, ct);

    public Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext context,
        CancellationToken ct = default) =>
        ConstructionTick.AdvanceAsync(context, ct);
}
