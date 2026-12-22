using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Simulation;

/// <summary>
/// Параметры топливной системы из свойства `fuel`. Константы <see cref="FuelPhysics"/>
/// остаются только значениями по умолчанию; работают параметры свойства.
/// </summary>
public readonly record struct FuelSettings(
    ulong BurnPerHour,
    ulong ReceivePenaltyPermille,
    ulong HarvestSilence,
    ulong HarvestActive,
    ulong PulseCost,
    uint BurnSubstance,
    uint WasteSubstance,
    uint HarvestSubstance,
    long HarvestRadius,
    string MassMode,
    ulong ReferenceMass,
    string Curve,
    ulong CargoPenaltyPermille)
{
    public const string Key = "fuel";
    public const string OffMassMode = "off";

    public static FuelSettings Default => From(
        new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>Строит настройки из параметров свойства; число или RandomSpec.</summary>
    public static FuelSettings From(
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        var random = randomizer ?? Randomizer.Default;

        long Number(string name, long fallback)
        {
            if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
                return fallback;

            var value = RandomParameter.ResolveNumber(raw, random, seed, fallback);
            return value < 0 ? fallback : value;
        }

        uint Substance(string name, uint fallback)
        {
            if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
                return fallback;

            if (!uint.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                return fallback;

            return SubstanceLedgers.AllSubstances.Any(substance => substance.Value == id)
                ? id
                : fallback;
        }

        string Choice(string name, string fallback, params string[] allowed)
        {
            if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
                return fallback;

            var value = raw.Trim();
            return allowed.Contains(value, StringComparer.Ordinal) ? value : fallback;
        }

        return new FuelSettings(
            BurnPerHour: (ulong)Number("burn_per_hour", (long)FuelPhysics.BaseFlightBurnPerHour),
            ReceivePenaltyPermille: (ulong)Number("receive_penalty_permille", 30),
            HarvestSilence: (ulong)Number("harvest_silence", (long)FuelPhysics.IdleHarvestSilencePerHour),
            HarvestActive: (ulong)Number("harvest_active", (long)FuelPhysics.IdleHarvestActiveAntennaPerHour),
            PulseCost: (ulong)Number("pulse_cost", (long)FuelPhysics.BasePulseFuelCost),
            BurnSubstance: Substance("burn_substance", SubstanceLedgers.Protium.Value),
            WasteSubstance: Substance("waste_substance", SubstanceLedgers.Slag.Value),
            HarvestSubstance: Substance("harvest_substance", SubstanceLedgers.CoronaPlasma.Value),
            HarvestRadius: Number("harvest_radius", 0),
            MassMode: Choice("mass_mode", "total", "off", "total", "cargo"),
            ReferenceMass: (ulong)Number("reference_mass", 0),
            Curve: Choice("curve", "ratio", "ratio", "amount", "sqrt"),
            CargoPenaltyPermille: (ulong)Number("cargo_penalty_permille", 0));
    }

    /// <summary>
    /// Если опорная масса не задана (0), подставляет сухую массу корабля —
    /// тогда при пустом корабле множитель 1000‰, а груз/лишняя масса увеличивают расход.
    /// </summary>
    public FuelSettings WithDryMass(UInt128 dryMass)
    {
        if (ReferenceMass > 0 || dryMass == UInt128.Zero || dryMass > ulong.MaxValue)
            return this;

        return this with { ReferenceMass = (ulong)dryMass };
    }

    /// <summary>Берёт первое свойство с ключом `fuel`, иначе дефолты.</summary>
    public static FuelSettings Resolve(
        IReadOnlyList<GameProperty> properties,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        foreach (var property in properties)
        {
            if (string.Equals(
                    PropertyRules.NormalizeKey(property.Reader),
                    Key,
                    StringComparison.Ordinal))
                return From(property.Parameters, randomizer, seed);
        }

        return Default;
    }

    /// <summary>Схема параметров свойства: подписи, единицы и описания.</summary>
    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new()
        {
            Name = "burn_per_hour",
            Title = "Расход в полёте",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "410",
            Description = "Сколько топлива сгорает за час полёта.",
        },
        new()
        {
            Name = "receive_penalty_permille",
            Title = "Надбавка за приём",
            Kind = MechanicParameterKind.Number,
            Unit = "‰",
            DefaultValue = "30",
            Description = "Надбавка к расходу в режиме приёма: 30 = +3%.",
        },
        new()
        {
            Name = "harvest_silence",
            Title = "Сбор в молчании",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "4200",
            Description = "Базовая скорость сбора за час стоянки в молчании у звезды (до 20 000 ед.); дальше падает по расстоянию.",
        },
        new()
        {
            Name = "harvest_active",
            Title = "Сбор при антенне",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = "500",
            Description = "Базовая скорость сбора за час стоянки при активной антенне у звезды (до 20 000 ед.); дальше падает по расстоянию.",
        },
        new()
        {
            Name = "pulse_cost",
            Title = "Цена импульса",
            Kind = MechanicParameterKind.Number,
            Unit = "квант",
            DefaultValue = "100",
            Description = "Сколько топлива стоит один импульс сканера или сообщение чата.",
        },
        new()
        {
            Name = "burn_substance",
            Title = "Сгорающее вещество",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = "101",
            Description = "LedgerId топлива, которое расходуется.",
        },
        new()
        {
            Name = "waste_substance",
            Title = "Остаток сгорания",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = "216",
            Description = "LedgerId вещества, которое остаётся после сгорания.",
        },
        new()
        {
            Name = "harvest_substance",
            Title = "Собираемое вещество",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = "302",
            Description = "LedgerId вещества, которое собирается у звезды.",
        },
        new()
        {
            Name = "harvest_radius",
            Title = "Радиус сбора",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = "0",
            Description = "До какой дистанции до звезды идёт сбор; 0 — без ограничения.",
        },
        new()
        {
            Name = "mass_mode",
            Title = "Что учитывать в массе",
            Kind = MechanicParameterKind.Select,
            DefaultValue = "total",
            Options = ["off", "total", "cargo"],
            OptionLabels = ["Выключено", "Вся масса", "Только груз"],
            Description = "Влияет ли масса на расход топлива.",
        },
        new()
        {
            Name = "reference_mass",
            Title = "Опорная масса",
            Kind = MechanicParameterKind.Number,
            Unit = "квант",
            DefaultValue = "0",
            Description = "Масса, при которой расход не меняется; 0 — сухая масса корабля (сумма ячеек чертежа).",
        },
        new()
        {
            Name = "curve",
            Title = "Кривая массы",
            Kind = MechanicParameterKind.Select,
            DefaultValue = "ratio",
            Options = ["ratio", "amount", "sqrt"],
            OptionLabels = ["Доля", "Количество", "Корень"],
            Description = "Как масса переводится в множитель расхода.",
        },
        new()
        {
            Name = "cargo_penalty_permille",
            Title = "Надбавка за груз",
            Kind = MechanicParameterKind.Number,
            Unit = "‰",
            DefaultValue = "0",
            Description = "Дополнительный расход от груза: 500 = +50% при полном грузе.",
        },
    ];
}
