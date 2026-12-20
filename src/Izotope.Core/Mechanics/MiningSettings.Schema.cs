using System.Globalization;
using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

public readonly partial record struct MiningSettings
{
    private static readonly string[] TargetValues = ["any", "star", "planet"];
    private static readonly string[] TargetLabels = ["Любая сущность", "Звезда", "Планета"];
    private static readonly string[] PickValues = ["lowest", "highest", "richest"];
    private static readonly string[] PickLabels = ["Меньший LedgerId", "Больший LedgerId", "Больше всего в цели"];

    private static readonly IReadOnlyList<MechanicParameter> Tier1Schema = BuildSchema(1);
    private static readonly IReadOnlyList<MechanicParameter> Tier2Schema = BuildSchema(2);
    private static readonly IReadOnlyList<MechanicParameter> Tier3Schema = BuildSchema(3);

    private static IReadOnlyList<MechanicParameter> BuildSchema(int tier) =>
    [
        new MechanicParameter
        {
            Name = "rate",
            Title = "Скорость добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = DefaultRate(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Сколько квантов в час добывает объект при полном покрытии свойства.",
        },
        new MechanicParameter
        {
            Name = "power_substance",
            Title = "Материал мощности",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultPowerSubstance(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Вещество яруса свойства, задающее мощность добытчика и радиус добычи.",
        },
        new MechanicParameter
        {
            Name = "min_radius_days",
            Title = "Мин. радиус добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "дн.",
            DefaultValue = DefaultMinRadiusDays(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Минимальный радиус добычи цели в днях пути (не меньше 1) — действует при нулевой доле материала мощности. Радиус действует на все разрешённые цели.",
        },
        new MechanicParameter
        {
            Name = "max_radius_days",
            Title = "Макс. радиус добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "дн.",
            DefaultValue = DefaultMaxRadiusDays(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Максимальный радиус добычи цели в днях пути — действует при полной (100%) доле материала мощности. Радиус действует на все разрешённые цели.",
        },
        new MechanicParameter
        {
            Name = "units_per_day",
            Title = "Единиц в дне",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = DefaultUnitsPerDay.ToString(CultureInfo.InvariantCulture),
            Description = "Сколько единиц координат в одном дне пути.",
        },
        new MechanicParameter
        {
            Name = "target",
            Title = "Цели",
            Kind = MechanicParameterKind.Select,
            Options = TargetValues,
            OptionLabels = TargetLabels,
            DefaultValue = "any",
            Description = "Какие цели разрешены: любая сущность кроме кораблей игроков, только звезда или только планета.",
        },
        new MechanicParameter
        {
            Name = "substance_pick",
            Title = "Выбор вещества цели",
            Kind = MechanicParameterKind.Select,
            Options = PickValues,
            OptionLabels = PickLabels,
            DefaultValue = "lowest",
            Description = "Устаревший параметр: не влияет на добычу — вещество выбирается в настройках объекта (1 майнер = 1 вещество своего тира).",
        },
    ];

    private static long Number(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        long fallback,
        IRandomizer randomizer,
        ulong seed)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var value = RandomParameter.ResolveNumber(raw, randomizer, seed, fallback);
        return value < 0 ? fallback : value;
    }

    private static long ValidateNumber(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string title,
        long fallback,
        List<string> errors,
        Action<long> check)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var text = raw.Trim();
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            && !RandomParameter.TryParse(text, out _))
        {
            errors.Add($"Параметр «{title}»: нужно целое число или корректный RandomSpec.");
            return fallback;
        }

        var value = RandomParameter.ResolveNumber(text, Randomizer.Default, 0, fallback);
        check(value);
        return value;
    }

    private static string Choice(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        IReadOnlyList<string> allowed,
        string fallback)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var value = raw.Trim();
        return allowed.Contains(value, StringComparer.Ordinal) ? value : fallback;
    }
}
