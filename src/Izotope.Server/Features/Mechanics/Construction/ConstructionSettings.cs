using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Параметры свойства `construction`, уже проверенные схемой.</summary>
public sealed record ConstructionSettings(
    string Domain,
    string TickUnit,
    long Rate,
    long Queue,
    long Radius)
{
    public static ConstructionSettings From(
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        randomizer ??= Randomizer.Default;
        var domain = Value(parameters, "domain", "space");
        var tickUnit = Value(parameters, "tick_unit", "hour");
        return new ConstructionSettings(
            domain,
            tickUnit,
            Number(parameters, "rate", 100, randomizer, seed),
            Number(parameters, "queue", 3, randomizer, seed),
            Number(parameters, "radius", 5000, randomizer, seed));
    }

    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new()
        {
            Name = "domain",
            Title = "Домен",
            Kind = MechanicParameterKind.Select,
            Options = ["space", "ground"],
            OptionLabels = ["Космос", "Поверхность"],
            DefaultValue = "space",
            Description = "Что строим: корабль в космосе или базу на поверхности.",
        },
        new()
        {
            Name = "tick_unit",
            Title = "Единица тика",
            Kind = MechanicParameterKind.Select,
            Options = ["hour", "day"],
            OptionLabels = ["Час", "Сутки"],
            DefaultValue = "hour",
            Description = "Как часто строитель делает шаг: каждый час или раз в сутки.",
        },
        new()
        {
            Name = "rate",
            Title = "Скорость",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "100",
            Unit = "квант/тик",
            Description = "Сколько массы строитель обрабатывает за один шаг.",
        },
        new()
        {
            Name = "queue",
            Title = "Очередь",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "3",
            Unit = "заказ",
            Description = "Сколько заказов строитель может держать одновременно.",
        },
        new()
        {
            Name = "radius",
            Title = "Радиус",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "5000",
            Unit = "ед.",
            Description = "Насколько далеко от строителя можно выбрать площадку для базы.",
        },
    ];

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();
        if (Number(parameters, "rate", 100, Randomizer.Default, 0) < 0)
            errors.Add("Параметр «Скорость»: не может быть отрицательной.");
        if (Number(parameters, "queue", 3, Randomizer.Default, 0) < 0)
            errors.Add("Параметр «Очередь»: не может быть отрицательной.");
        if (Number(parameters, "radius", 5000, Randomizer.Default, 0) < 0)
            errors.Add("Параметр «Радиус»: не может быть отрицательным.");
        return errors;
    }

    private static string Value(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string fallback) =>
        parameters.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : fallback;

    private static long Number(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        long fallback,
        IRandomizer randomizer,
        ulong seed) =>
        parameters.TryGetValue(name, out var value)
            ? RandomParameter.ResolveNumber(value, randomizer, seed, fallback)
            : fallback;
}
