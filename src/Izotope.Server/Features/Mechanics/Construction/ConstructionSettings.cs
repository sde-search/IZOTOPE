using Izotope.Core.Blueprints;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Параметры свойства `construction`, уже проверенные схемой.</summary>
public sealed record ConstructionSettings(
    string Domain,
    string TickUnit,
    long Rate,
    long Queue,
    long Radius)
{
    public static ConstructionSettings From(IReadOnlyDictionary<string, string> parameters)
    {
        var domain = Value(parameters, "domain", "space");
        var tickUnit = Value(parameters, "tick_unit", "hour");
        return new ConstructionSettings(
            domain,
            tickUnit,
            Number(parameters, "rate", 100),
            Number(parameters, "queue", 3),
            Number(parameters, "radius", 5000));
    }

    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new()
        {
            Name = "domain",
            Title = "Домен",
            Kind = MechanicParameterKind.Select,
            Options = ["space", "ground"],
            DefaultValue = "space",
            Description = "space — космический корабль; ground — наземная база.",
        },
        new()
        {
            Name = "tick_unit",
            Title = "Единица тика",
            Kind = MechanicParameterKind.Select,
            Options = ["hour", "day"],
            DefaultValue = "hour",
            Description = "hour — прогресс каждый час; day — раз в 24 хода.",
        },
        new()
        {
            Name = "rate",
            Title = "Скорость",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "100",
            Description = "Масса, обрабатываемая за тик.",
        },
        new()
        {
            Name = "queue",
            Title = "Очередь",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "3",
            Description = "Максимум заказов в очереди.",
        },
        new()
        {
            Name = "radius",
            Title = "Радиус",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "5000",
            Description = "Радиус площадки для наземной постройки.",
        },
    ];

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();
        if (Number(parameters, "rate", 100) < 0)
            errors.Add("Параметр «Скорость»: не может быть отрицательной.");
        if (Number(parameters, "queue", 3) < 0)
            errors.Add("Параметр «Очередь»: не может быть отрицательной.");
        if (Number(parameters, "radius", 5000) < 0)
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
        long fallback) =>
        parameters.TryGetValue(name, out var value)
        && long.TryParse(value.Trim(), out var parsed)
            ? parsed
            : fallback;
}
