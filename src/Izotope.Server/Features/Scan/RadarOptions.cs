namespace Izotope.Server.Features.Scan;

/// <summary>
/// Масштаб радара. Меняется конфигом, без правки запросов.
/// </summary>
public sealed class RadarOptions
{
    /// <summary>
    /// [STUB] Временная заглушка фиксированной дальности сканирования.
    /// Позже будет заменена на направленный сканер 360° с 100% бюджетом мощности
    /// (см. Documents/plans/2026-12-04_17-51_directional_scanner_beam.md).
    /// </summary>
    public long PassiveRadius { get; init; } = 15_000;

    /// <summary>Сколько контактов отдать клиенту после точного фильтра.</summary>
    public int MaxContacts { get; init; } = 24;

    /// <summary>Потолок строк из квадрата индекса, чтобы плотный сектор не читал всю галактику.</summary>
    public int CandidateCap { get; init; } = 2_000;
}
