namespace Izotope.Server.Features.Glyphs;

/// <summary>Глиф цели для прокладки курса; entityId — свой корабль (по умолчанию стартовый).</summary>
public sealed class GlyphCourseRequest
{
    public string Glyph { get; init; } = "";
    /// <summary>Цель по id сущности (например, движущаяся планета); приоритетнее glyph.</summary>
    public string? TargetEntityId { get; init; }
    public string? EntityId { get; init; }
}
