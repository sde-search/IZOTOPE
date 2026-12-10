using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Tank;

/// <summary>Топливный бак: ёмкость из свойства, без команд и состояния.</summary>
public sealed class TankMechanic : IMechanic
{
    public const string KeyName = "tank";
    public const string CapacityParameter = "capacity";

    public string Key => KeyName;
    public string Title => "Топливный бак";
    public string Description => "Сколько топлива Protium помещается в бак.";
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

    public MechanicResult Evaluate(MechanicContext context)
    {
        var capacity = TankCapacity.CapacityFromParameters(
            context.Parameters, context.Randomizer, context.Seed);
        return MechanicResult.Number((long)capacity, "квант");
    }
}
