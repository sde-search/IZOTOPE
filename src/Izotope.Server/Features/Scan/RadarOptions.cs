namespace Izotope.Server.Features.Scan;

/// <summary>
/// Масштаб радара. Меняется конфигом, без правки запросов.
/// </summary>
public sealed class RadarOptions
{
    /// <summary>Радиус пассивного слуха. Сейчас меньше зазора между звёздами (5000).</summary>
    public long PassiveRadius { get; init; } = 4_000;

    /// <summary>Сколько контактов отдать клиенту после точного фильтра.</summary>
    public int MaxContacts { get; init; } = 24;

    /// <summary>Потолок строк из квадрата индекса, чтобы плотный сектор не читал всю галактику.</summary>
    public int CandidateCap { get; init; } = 2_000;
}
