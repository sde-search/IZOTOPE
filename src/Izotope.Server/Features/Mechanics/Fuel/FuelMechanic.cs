using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Mechanics.Fuel;

/// <summary>Топливо: расход и сбор из параметров свойства, без команд и состояния.</summary>
public sealed class FuelMechanic : IMechanic
{
    public const string KeyName = "fuel";

    public string Key => KeyName;
    public string Title => "Топливо";
    public string Description => "Расход в полёте, сбор на стоянке и цена импульса.";
    public IReadOnlyList<MechanicParameter> Parameters => FuelSettings.Schema;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = FuelSettings.From(
            context.Parameters, context.Randomizer, context.Seed);
        return MechanicResult.Number((long)settings.BurnPerHour, "квант/ч");
    }
}
