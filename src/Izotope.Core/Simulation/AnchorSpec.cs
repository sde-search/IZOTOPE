namespace Izotope.Core.Simulation;

/// <summary>Привязка объекта к другому объекту со смещением (компонент state["anchor"]).</summary>
public sealed record AnchorSpec(long EntityId, long Dx, long Dy)
{
    public const long MaxOffset = 10_000_000;

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (EntityId <= 0)
            errors.Add("entityId должен быть больше 0");
        if (Dx < -MaxOffset || Dx > MaxOffset)
            errors.Add($"dx должен быть в диапазоне ±{MaxOffset}");
        if (Dy < -MaxOffset || Dy > MaxOffset)
            errors.Add($"dy должен быть в диапазоне ±{MaxOffset}");
        return errors;
    }

    public bool IsValid => Validate().Count == 0;
}
