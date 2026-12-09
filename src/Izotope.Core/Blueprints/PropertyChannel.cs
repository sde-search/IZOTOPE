namespace Izotope.Core.Blueprints;

/// <summary>
/// Итог канала свойства: полезная масса, масса кормящих ячеек и КПД в промилле.
/// </summary>
public readonly record struct PropertyChannel(UInt128 UsefulMass, UInt128 CellsMass, int EfficiencyPermille)
{
    public static readonly PropertyChannel Empty = new(UInt128.Zero, UInt128.Zero, 0);
}
