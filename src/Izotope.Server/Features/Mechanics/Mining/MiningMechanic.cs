using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Добыча: чистая оценка скорости по тирам, составу и КПД канала.</summary>
public sealed class MiningMechanic : IMechanic
{
    public const string KeyName = "mining";
    public const string Unit = "квант/ч";

    public string Key => KeyName;
    public string Title => "Добыча";
    public string Description => "Добыча ресурсов T1–T3: скорость зависит от тира, состава и КПД канала.";
    public IReadOnlyList<MechanicParameter> Parameters => MiningSettings.Schema;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = MiningSettings.From(context.Parameters, context.Randomizer, context.Seed);
        var rate = MiningMath.RatePerHour(
            settings,
            context.Channel,
            context.Cells,
            context.Properties,
            context.Traits);
        return MechanicResult.Number(rate, Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        MiningSettings.Validate(parameters);
}
