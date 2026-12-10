namespace Izotope.Core.Blueprints;

/// <summary>Результат механики: флаг (1/0) или число с единицей измерения.</summary>
public readonly record struct MechanicResult(MechanicResultKind Kind, long Value, string Unit)
{
    public static MechanicResult Flag(bool value) =>
        new(MechanicResultKind.Flag, value ? 1 : 0, "");

    public static MechanicResult Number(long value, string unit) =>
        new(MechanicResultKind.Number, value, unit);
}
