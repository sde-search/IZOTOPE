using System.Text.Json.Serialization;

namespace Izotope.Core.Mechanics.Ai;

/// <summary>Один шаг программы ИИ: полёт к глифу сектора, добыча свойством или ожидание.</summary>
public sealed record AiStep
{
    public string Type { get; init; } = "";
    public string Glyph { get; init; } = "";

    /// <summary>
    /// Координатный глиф зафиксированной точки для fly_to по объектному глифу.
    /// Заполняется один раз (на сохранении программы или первом тике), чтобы курс не следовал за целью.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResolvedGlyph { get; init; }

    public int Hours { get; init; }
    public string Property { get; init; } = "";

    // Issue #8: старые программы хранили fly_to x/y; читаем для миграции в глиф, обратно не пишем.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? X { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Y { get; init; }
}
