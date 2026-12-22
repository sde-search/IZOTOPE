using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Scan;

/// <summary>
/// Закон свойства «Межзвёздное сканирование» (reader/key scan):
/// линейная дальность (baseRange360 * 360 / width), масштаб от полезной массы S и цена ×2 от обычного импульса.
/// </summary>
public sealed class InterstellarScanMechanic : IMechanic
{
    public const string KeyName = "scan";
    public const string Unit = "ед.";

    public string Key => KeyName;
    public string Title => "Межзвёздное сканирование";
    public string Description =>
        "Межзвёздный импульс: далёкий луч по звёздам без раскрытия состава; цена ×2 от обычного скана.";

    public IReadOnlyList<MechanicParameter> Parameters => InterstellarScanSettings.Schema;

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = InterstellarScanSettings.From(
            context.Parameters,
            context.Channel.UsefulMass);
        return MechanicResult.Number(settings.BaseRange360, Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        InterstellarScanSettings.Validate(parameters);
}
