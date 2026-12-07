namespace Izotope.Core.Blueprints;

/// <summary>
/// Связь двух слотов за углы квадрата (tl, tr, bl, br).
/// </summary>
public sealed class BlueprintGraphLink
{
    public required int FromNode { get; init; }
    public required string FromCorner { get; init; }
    public required int ToNode { get; init; }
    public required string ToCorner { get; init; }
}
