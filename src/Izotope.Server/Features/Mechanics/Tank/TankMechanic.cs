using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Mechanics.Tank;

/// <summary>
/// Топливный бак: ёмкость из свойства и команда перекачки Protium трюм ↔ бак (Issue #17).
/// </summary>
public sealed class TankMechanic : ICommandMechanic, IAsyncCommandMechanic
{
    public const string KeyName = "tank";
    public const string CapacityParameter = "capacity";

    public string Key => KeyName;
    public string Title => "Топливный бак";
    public string Description => "Сколько топлива Protium помещается в бак. Перекачка Protium трюм↔бак.";
    public IReadOnlyList<MechanicParameter> Parameters { get; } =
    [
        new()
        {
            Name = CapacityParameter,
            Title = "Ёмкость",
            Kind = MechanicParameterKind.Number,
            Unit = "квант",
            DefaultValue = "10000",
            Description = "Сколько топлива помещается в бак, кванты.",
        },
    ];

    public IReadOnlyList<CommandField> CommandSchema { get; } =
    [
        new()
        {
            Name = "direction",
            Title = "Направление",
            Kind = CommandFieldKind.Select,
            Required = true,
            Options = [FuelTankPump.ToTank, FuelTankPump.ToCargo],
            OptionLabels = ["В бак", "В трюм"],
            Description = "to_tank — из трюма в бак; to_cargo — из бака в трюм. Счёт 101 не меняется.",
        },
        new()
        {
            Name = "amount",
            Title = "Количество",
            Kind = CommandFieldKind.Number,
            Required = true,
            Unit = "квант",
            Description = "Сколько квантов Protium переложить; больше нуля.",
        },
    ];

    public MechanicResult Evaluate(MechanicContext context)
    {
        var capacity = TankCapacity.CapacityFromParameters(
            context.Parameters, context.Randomizer, context.Seed);
        return MechanicResult.Number((long)capacity, "квант");
    }

    public IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context) => [];

    public Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct = default) =>
        TankPumpCommand.ExecuteAsync(context, ct);
}
