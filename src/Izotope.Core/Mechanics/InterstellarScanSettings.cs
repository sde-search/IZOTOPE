using System.Globalization;
using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Параметры межзвёздного сканера (ключ свойства scan): базовая круговая дальность,
/// потолок узкого луча, скорость волны и множитель цены трюмного Protium 101.
/// Дальность масштабируется от полезной массы S канала scan.
/// </summary>
public readonly record struct InterstellarScanSettings(
    long BaseRange360,
    long MaxBeamRange,
    long WaveSpeedUnitsPerSec,
    int PulseCostMultiplier)
{
    public const long DefaultBaseRange360 = 400_000;
    public const long DefaultMaxBeamRange = 2_500_000;
    public const long DefaultWaveSpeedUnitsPerSec = 30_000;
    public const int DefaultPulseCostMultiplier = 2;
    public const long MaxScaledBaseRange360 = 800_000;
    public const long MaxScaledMaxBeamRange = 4_000_000;
    public const long BaseRangeStepPerMass = 100_000;
    public const long MaxBeamStepPerMass = 250_000;

    public const string BaseRange360Parameter = "base_range_360";
    public const string MaxBeamRangeParameter = "max_beam_range";
    public const string WaveSpeedUnitsPerSecParameter = "wave_speed_per_sec";
    public const string PulseCostMultiplierParameter = "pulse_cost_multiplier";

    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new()
        {
            Name = BaseRange360Parameter,
            Title = "Базовая дальность 360°",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = "400000",
            Description = "Дальность кругового импульса при 100% мощности и S=1.",
        },
        new()
        {
            Name = MaxBeamRangeParameter,
            Title = "Максимальная дальность луча",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = "2500000",
            Description = "Потолок дальности узкого луча при S=1.",
        },
        new()
        {
            Name = WaveSpeedUnitsPerSecParameter,
            Title = "Скорость волны",
            Kind = MechanicParameterKind.Number,
            Unit = "ед./с",
            DefaultValue = "30000",
            Description = "Скорость межзвёздного импульса в реальном времени.",
        },
        new()
        {
            Name = PulseCostMultiplierParameter,
            Title = "Множитель цены импульса",
            Kind = MechanicParameterKind.Number,
            Unit = "×",
            DefaultValue = "2",
            Description = "Цена межзвёздного импульса относительно обычного (Protium 101 из трюма).",
        },
    ];

    public static InterstellarScanSettings Default => From(null, UInt128.One);

    public long WaveSpeedPerHour
    {
        get
        {
            if (WaveSpeedUnitsPerSec <= 0)
                return 0;
            if (WaveSpeedUnitsPerSec > long.MaxValue / 3600)
                return long.MaxValue;
            return WaveSpeedUnitsPerSec * 3600;
        }
    }

    public static InterstellarScanSettings From(IReadOnlyDictionary<string, string>? parameters) =>
        From(parameters, UInt128.One);

    public static InterstellarScanSettings From(
        IReadOnlyDictionary<string, string>? parameters,
        UInt128 usefulMass)
    {
        var rawBase = NonNegative(parameters, BaseRange360Parameter, DefaultBaseRange360);
        var rawMaxBeam = NonNegative(parameters, MaxBeamRangeParameter, DefaultMaxBeamRange);
        var waveSpeed = NonNegative(parameters, WaveSpeedUnitsPerSecParameter, DefaultWaveSpeedUnitsPerSec);
        var multiplierRaw = NonNegative(parameters, PulseCostMultiplierParameter, DefaultPulseCostMultiplier);
        var multiplier = multiplierRaw > int.MaxValue ? int.MaxValue : (int)multiplierRaw;

        if (usefulMass == UInt128.Zero)
            return new InterstellarScanSettings(0, 0, waveSpeed, multiplier);

        var extra = usefulMass > UInt128.One ? usefulMass - UInt128.One : UInt128.Zero;
        var baseRange = SaturateToCap(
            (UInt128)(ulong)rawBase + extra * (UInt128)BaseRangeStepPerMass,
            MaxScaledBaseRange360);
        var maxBeam = SaturateToCap(
            (UInt128)(ulong)rawMaxBeam + extra * (UInt128)MaxBeamStepPerMass,
            MaxScaledMaxBeamRange);
        return new InterstellarScanSettings(baseRange, maxBeam, waveSpeed, multiplier);
    }

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string>? parameters)
    {
        var errors = new List<string>();
        foreach (var (name, title) in new[]
                 {
                     (BaseRange360Parameter, "Базовая дальность 360°"),
                     (MaxBeamRangeParameter, "Максимальная дальность луча"),
                     (WaveSpeedUnitsPerSecParameter, "Скорость волны"),
                     (PulseCostMultiplierParameter, "Множитель цены импульса"),
                 })
        {
            if (parameters == null
                || !parameters.TryGetValue(name, out var raw)
                || string.IsNullOrWhiteSpace(raw))
                continue;
            if (!long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                || value < 0)
            {
                errors.Add($"Параметр «{title}»: нужно неотрицательное целое число.");
            }
        }

        return errors;
    }

    private static long NonNegative(
        IReadOnlyDictionary<string, string>? parameters,
        string name,
        long fallback)
    {
        if (parameters == null
            || !parameters.TryGetValue(name, out var raw)
            || string.IsNullOrWhiteSpace(raw))
            return fallback;

        return long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
               && value >= 0
            ? value
            : fallback;
    }

    private static long SaturateToCap(UInt128 value, long cap)
    {
        var limit = (UInt128)(ulong)cap;
        return value > limit ? cap : (long)value;
    }
}
