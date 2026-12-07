namespace Izotope.Core.Blueprints;

/// <summary>
/// Слот чертежа на холсте лаборатории: одно вещество, без количества.
/// </summary>
public sealed class BlueprintGraphNode
{
    public required int Id { get; init; }
    public required string Label { get; init; }
    public required uint LedgerId { get; init; }
    public string Role { get; init; } = "";
    public int X { get; init; }
    public int Y { get; init; }
}
