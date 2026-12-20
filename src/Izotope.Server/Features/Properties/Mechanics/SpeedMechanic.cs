using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Properties.Mechanics;

/// <summary>
/// Скорость из канала свойства `speed`: коэффициенты задаются свойством,
/// в коде только целочисленный закон.
/// </summary>
public sealed class SpeedMechanic : IMechanic, ISpeedLaw
{
    public const string Unit = "ед./ч";

    private static readonly IReadOnlyList<MechanicParameter> Schema =
    [
        new()
        {
            Name = "base",
            Title = "Базовая скорость, ед./ч",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "42",
            Unit = "ед./ч",
            Description = "С какой скоростью объект летит при полном покрытии и эталонной массе, ед./ч.",
        },
        new()
        {
            Name = "min",
            Title = "Минимум, ед./ч",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "1",
            Unit = "ед./ч",
            Description = "Ниже этой скорости объект не опускается, пока свойство работает, ед./ч.",
        },
        new()
        {
            Name = "max",
            Title = "Максимум, ед./ч",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "420",
            Unit = "ед./ч",
            Description = "Выше этой скорости объект не разгоняется, даже если масса позволяет, ед./ч.",
        },
        new()
        {
            Name = "reference_mass",
            Title = "Эталонная масса",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "1000",
            Unit = "квант",
            Description = "Эталонная масса только для кривых amount и sqrt; в ratio не участвует.",
        },
        new()
        {
            Name = "mass_mode",
            Title = "Что считать массой",
            Kind = MechanicParameterKind.Select,
            Options = ["total", "dry", "withoutCargo"],
            OptionLabels = ["Вся масса", "Корпус", "Корпус + топливо"],
            DefaultValue = "total",
            Description = "total — все балансы; dry — только установленный состав; withoutCargo — состав и топливо бака.",
        },
        new()
        {
            Name = "curve",
            Title = "Кривая массы",
            Kind = MechanicParameterKind.Select,
            Options = ["ratio", "amount", "sqrt"],
            OptionLabels = ["Доля", "Количество", "Корень"],
            DefaultValue = "ratio",
            Description = "ratio — скорость падает от отношения полезной массы к массе; amount — только от количества полезной массы; sqrt — мягкое падение.",
        },
        new()
        {
            Name = "useful_factor",
            Title = "Доля полезной массы",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "1000",
            Unit = "%",
            Description = "Сколько процентов полезной массы учитывать: 100 — вся, 50 — половина.",
        },
        new()
        {
            Name = "cargo_penalty",
            Title = "Штраф за груз",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "0",
            Unit = "%",
            Description = "Штраф как доля груза от общей массы: 20 при грузе 10% массы даёт 2%.",
        },
    ];

    public string Key => "speed";
    public string Title => "движение";
    public string Description => "Скорость объекта по свойству speed, ед/ч.";
    public IReadOnlyList<MechanicParameter> Parameters => Schema;

    public MechanicResult Evaluate(MechanicContext context)
    {
        if (context.Channel.CellsMass == UInt128.Zero || context.Channel.EfficiencyPermille <= 0)
            return MechanicResult.Number(0, Unit);

        var settings = SpeedSettings.From(context.Parameters, context.Randomizer, context.Seed);
        var speed = SpeedMath.Compute(
            settings,
            context.Channel.UsefulMass,
            context.TotalMass,
            context.TotalMass,
            context.CargoMass);
        return MechanicResult.Number(speed, Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        SpeedSettings.Validate(parameters);
}
