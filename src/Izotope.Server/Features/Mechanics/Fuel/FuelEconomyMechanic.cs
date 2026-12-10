using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Fuel;

/// <summary>Экономия/перерасход топлива: модификатор расхода из свойства.</summary>
public sealed class FuelEconomyMechanic : IMechanic
{
    public const string KeyName = "fuel.economy";
    public const string DeltaParameter = "delta_permille";

    public string Key => KeyName;
    public string Title => "Экономия топлива";
    public string Description => "Изменяет расход топлива: минус экономит, плюс добавляет перерасход.";
    public IReadOnlyList<MechanicParameter> Parameters { get; } =
    [
        new()
        {
            Name = DeltaParameter,
            Title = "Изменение расхода",
            Kind = MechanicParameterKind.Number,
            Unit = "‰",
            DefaultValue = "0",
            Description = "-200 — экономия 20%, +50 — перерасход 5%.",
        },
    ];

    public MechanicResult Evaluate(MechanicContext context) =>
        MechanicResult.Number(Delta(context.Parameters, context.Randomizer, context.Seed), "‰");

    public static long Delta(
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        parameters.TryGetValue(DeltaParameter, out var raw);
        return RandomParameter.ResolveNumber(raw, randomizer ?? Randomizer.Default, seed, 0);
    }
}
