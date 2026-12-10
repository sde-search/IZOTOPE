using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Properties.Mechanics;

/// <summary>
/// Первая механика: скорость из канала. Параметры приходят из свойства,
/// дефолты заданы схемой; ноль без покрытия.
/// </summary>
public sealed class SpeedMechanic : IMechanic
{
    public const string Unit = "ед/ч";

    private static readonly IReadOnlyList<MechanicParameter> Schema =
    [
        new()
        {
            Name = "base",
            Title = "Базовая скорость",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "42",
            Description = "Скорость при полном покрытии канала, ед/ч.",
        },
        new()
        {
            Name = "min",
            Title = "Минимум",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "1",
            Description = "Нижний предел при покрытии.",
        },
        new()
        {
            Name = "max",
            Title = "Максимум",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "420",
            Description = "Верхний предел.",
        },
    ];

    public string Key => "speed";
    public string Title => "движение";
    public string Description => "Скорость объекта, ед/ч";
    public IReadOnlyList<MechanicParameter> Parameters => Schema;

    public MechanicResult Evaluate(MechanicContext context)
    {
        if (context.Channel.CellsMass == UInt128.Zero || context.Channel.EfficiencyPermille <= 0)
            return MechanicResult.Number(0, Unit);

        var baseValue = Read(context.Parameters, "base", 42);
        var min = Read(context.Parameters, "min", 1);
        var max = Read(context.Parameters, "max", 420);
        if (max < min)
            max = min;

        var raw = (Int128)baseValue * context.Channel.EfficiencyPermille / 1000;
        if (raw < min)
            raw = min;
        if (raw > max)
            raw = max;

        return MechanicResult.Number((long)raw, Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();
        var baseValue = Read(parameters, "base", 42);
        var min = Read(parameters, "min", 1);
        var max = Read(parameters, "max", 420);

        if (baseValue < 0)
            errors.Add("Параметр «Базовая скорость»: не может быть отрицательным.");
        if (min < 0)
            errors.Add("Параметр «Минимум»: не может быть отрицательным.");
        if (max < min)
            errors.Add("Параметр «Максимум»: должен быть не меньше минимума.");

        return errors;
    }

    private static long Read(IReadOnlyDictionary<string, string> parameters, string name, long fallback) =>
        Schema.First(parameter => parameter.Name == name).ParseNumber(parameters) ?? fallback;
}
