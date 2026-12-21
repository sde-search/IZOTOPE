namespace Izotope.Core.Icons;

/// <summary>
/// Детерминированное визуальное описание иконки сущности для карты (без сырых координат).
/// PrimaryHex/AccentHex — #rrggbb из той же палитры, что и EntityIconRecipe.Render.
/// </summary>
public sealed record EntityVisualDescriptor(
    string PrimaryHex,
    string AccentHex,
    bool HasRings,
    string ShapeKind);
