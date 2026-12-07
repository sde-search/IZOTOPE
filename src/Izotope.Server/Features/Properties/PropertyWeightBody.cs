namespace Izotope.Server.Features.Properties;

/// <summary>Доля одной оси в свойстве. Все доли в сумме дают 1000.</summary>
public sealed class PropertyWeightBody
{
    public string Axis { get; init; } = "";
    public int Weight { get; init; }
}
