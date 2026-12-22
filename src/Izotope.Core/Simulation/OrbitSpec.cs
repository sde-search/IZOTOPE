namespace Izotope.Core.Simulation;

/// <summary>Параметры круговой орбиты объекта вокруг звезды (компонент state["orbit"]).</summary>
public sealed record OrbitSpec
{
    public const long MaxRadius = 10_000_000;

    public long StarId { get; init; }
    public long Radius { get; init; }
    public long PeriodTurns { get; init; }
    public int PhasePermille { get; init; }
    public long EpochTurn { get; init; }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (StarId <= 0)
            errors.Add("starId должен быть больше 0");
        if (Radius <= 0)
            errors.Add("radius должен быть больше 0");
        if (Radius > MaxRadius)
            errors.Add($"radius не должен превышать {MaxRadius}");
        if (PeriodTurns <= 0)
            errors.Add("periodTurns должен быть больше 0");
        if (PhasePermille < 0 || PhasePermille > 999)
            errors.Add("phasePermille должен быть в диапазоне 0..999");
        if (EpochTurn < 0)
            errors.Add("epochTurn не может быть отрицательным");
        return errors;
    }

    public bool IsValid => Validate().Count == 0;
}
