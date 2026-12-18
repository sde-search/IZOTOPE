using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры механики добычи `mining`.</summary>
public readonly record struct MiningSettings(
    long Tier1Rate,
    long Tier2Rate,
    long Tier3Rate,
    string CompositionTrait,
    long CompositionInfluencePermille,
    long Radius)
{
    public const string Key = "mining";

    private const long DefaultTier1Rate = 60;
    private const long DefaultTier2Rate = 40;
    private const long DefaultTier3Rate = 20;
    private const long DefaultCompositionInfluencePermille = 500;
    private const long DefaultRadius = 5000;

    private static readonly IReadOnlyList<string> TraitOptionLabels =
        TraitAxes.All.Select(TraitAxes.DefaultTitle).ToList();

    public static MiningSettings Default => From(new Dictionary<string, string>(StringComparer.Ordinal));

    public static MiningSettings From(
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        randomizer ??= Randomizer.Default;
        var influence = Number(
            parameters,
            "composition_influence_permille",
            DefaultCompositionInfluencePermille,
            randomizer,
            seed);
        if (influence < 0)
            influence = 0;
        if (influence > 1000)
            influence = 1000;

        return new MiningSettings(
            Number(parameters, "tier1_rate", DefaultTier1Rate, randomizer, seed),
            Number(parameters, "tier2_rate", DefaultTier2Rate, randomizer, seed),
            Number(parameters, "tier3_rate", DefaultTier3Rate, randomizer, seed),
            Trait(parameters),
            influence,
            Number(parameters, "radius", DefaultRadius, randomizer, seed));
    }

    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new MechanicParameter
        {
            Name = "tier1_rate",
            Title = "Скорость добычи T1",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "60",
            Description = "Сколько вещества яруса 1 добывает объект за час при полном покрытии.",
        },
        new MechanicParameter
        {
            Name = "tier2_rate",
            Title = "Скорость добычи T2",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "40",
            Description = "Сколько вещества яруса 2 добывает объект за час при полном покрытии.",
        },
        new MechanicParameter
        {
            Name = "tier3_rate",
            Title = "Скорость добычи T3",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "20",
            Description = "Сколько вещества яруса 3 добывает объект за час при полном покрытии.",
        },
        new MechanicParameter
        {
            Name = "composition_trait",
            Title = "Характеристика состава",
            Kind = MechanicParameterKind.Select,
            Options = TraitAxes.All,
            OptionLabels = TraitOptionLabels,
            DefaultValue = TraitAxes.DecayPower,
            Description = "Какая характеристика веществ в кормящих ячейках усиливает добычу.",
        },
        new MechanicParameter
        {
            Name = "composition_influence_permille",
            Title = "Влияние состава",
            Kind = MechanicParameterKind.Number,
            Unit = "‰",
            DefaultValue = "500",
            Description = "Насколько характеристика состава влияет на скорость: 0 — не влияет, 1000 — полностью.",
        },
        new MechanicParameter
        {
            Name = "radius",
            Title = "Радиус добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = "5000",
            Description = "На каком расстоянии объект может добывать цель.",
        },
    ];

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();

        if (RawNumber(parameters, "tier1_rate", DefaultTier1Rate) < 0)
            errors.Add("Параметр «Скорость добычи T1»: не может быть отрицательной.");
        if (RawNumber(parameters, "tier2_rate", DefaultTier2Rate) < 0)
            errors.Add("Параметр «Скорость добычи T2»: не может быть отрицательной.");
        if (RawNumber(parameters, "tier3_rate", DefaultTier3Rate) < 0)
            errors.Add("Параметр «Скорость добычи T3»: не может быть отрицательной.");

        var influence = RawNumber(
            parameters,
            "composition_influence_permille",
            DefaultCompositionInfluencePermille);
        if (influence is < 0 or > 1000)
            errors.Add("Параметр «Влияние состава»: должно быть от 0 до 1000 ‰.");

        if (RawNumber(parameters, "radius", DefaultRadius) < 0)
            errors.Add("Параметр «Радиус добычи»: не может быть отрицательным.");

        if (parameters.TryGetValue("composition_trait", out var trait)
            && !string.IsNullOrWhiteSpace(trait)
            && !TraitAxes.IsKnown(trait.Trim()))
        {
            errors.Add("Параметр «Характеристика состава»: неизвестная ось вещества.");
        }

        return errors;
    }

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

    private static long RawNumber(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        long fallback)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        return RandomParameter.ResolveNumber(raw, Randomizer.Default, 0, fallback);
    }

    private static string Trait(IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("composition_trait", out var raw) || string.IsNullOrWhiteSpace(raw))
            return TraitAxes.DecayPower;

        var value = raw.Trim();
        return TraitAxes.IsKnown(value) ? value : TraitAxes.DecayPower;
    }
}
