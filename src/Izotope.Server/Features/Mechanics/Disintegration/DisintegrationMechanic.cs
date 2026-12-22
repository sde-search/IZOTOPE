using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>
/// Расщепление: шлак (216) перерабатывается в протий (101) строго в трюм источника,
/// потеря доли выхода уходит в энтропию. Тик идёт через MechanicTurnPhase.
/// </summary>
public sealed class DisintegrationMechanic : IMechanic, IStatefulMechanic, IAsyncTurnMechanic
{
    public const string KeyName = DisintegrationRules.Key;
    public const string Unit = "квант/ч";

    private readonly PropertyFileStore? _properties;

    public DisintegrationMechanic(PropertyFileStore? properties = null) =>
        _properties = properties;

    public string Key => KeyName;
    public string Title => "Расщепление";
    public string Description => "Перерабатывает шлак (216) в протий (101) в трюм источника с потерями в энтропию.";
    public IReadOnlyList<MechanicParameter> Parameters => DisintegrationSettings.Schema;
    public int StateVersion => 1;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = DisintegrationSettings.From(context.Parameters);
        var rate = DisintegrationMath.EffectiveRatePerHour(
            settings.RatePerHour, context.Channel.UsefulMass);
        return MechanicResult.Number(rate, Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        DisintegrationSettings.Validate(parameters);

    public string CreateInitialState(MechanicContext context) => DisintegrationStateJson.Empty;

    public string Migrate(string oldJson, int oldVersion) => oldJson;

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext context,
        CancellationToken ct = default) =>
        DisintegrationTick.AdvanceAsync(context, _properties?.Catalog(), ct);
}
