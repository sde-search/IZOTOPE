namespace Izotope.Server.Features.Scan;

/// <summary>
/// Запрос на запуск направленного импульса сканера или физического сообщения чата.
/// AngleStart=0, AngleEnd=360 — круговой импульс; иначе сектор [AngleStart..AngleEnd].
/// </summary>
public sealed class PulseRequest
{
    public int AngleStart { get; init; } = 0;
    public int AngleEnd { get; init; } = 360;
    public string Message { get; init; } = string.Empty;
    public string? EntityId { get; init; }

    /// <summary>"system" (по умолчанию) или "interstellar" — межзвёздный режим свойства scan.</summary>
    public string? Mode { get; init; } = "system";
}
