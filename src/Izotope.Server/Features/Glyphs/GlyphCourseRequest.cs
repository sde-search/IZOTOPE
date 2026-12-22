namespace Izotope.Server.Features.Glyphs;

/// <summary>Глиф цели для прокладки курса; entityId — свой корабль (по умолчанию стартовый).</summary>
public sealed class GlyphCourseRequest
{
    public string Glyph { get; init; } = "";
    public string? EntityId { get; init; }
    public string? TargetEntityId { get; init; }
}
